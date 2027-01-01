using System.IO.Abstractions;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Cli.Infrastructure;
using Lip.Cli.Internal;
using Lip.Cli.Tui.I18n;

namespace Lip.Cli.Host;

/// The configuration keys of lip (protocol/config.toml.5.scd).
public static class ConfigKeys {
  public const string GithubProxy = "github_proxy";

  public const string Language = "language";

  public const string RunHooks = "run_hooks";

  public const string Restart = "restart";
}

/// Configuration scope (protocol/config.toml.5.scd).
public enum Scope {
  User,
  Workspace,
}

/// A configuration key and its value: its default when it is not set, null without one.
public sealed record Setting(string Key, string? Value);

/// The configuration of lip (protocol/lip-config.1.scd): config.toml in configDirectory for the
/// user and .lip/config.toml for workspace (protocol/config.toml.5.scd), and the conversion of
/// liprc.json (protocol/lip-compatibility.7.scd, "liprc.json").
public sealed class ConfigStore(
    IFileSystem fileSystem,
    IUserInteraction userInteraction,
    string configDirectory,
    string? workspace = null) {
  public const string RestartNever = "never";
  public const string RestartOnFailure = "on-failure";

  private const string _formatKey = "format";
  private const int _format = 4;
  private const string _liprcFormatVersionKey = "format_version";

  private static readonly Key[] s_userKeys = [
    new(ConfigKeys.GithubProxy, null, LipClient.IsValidGithubProxy,
        "a URL prefix like https://example.com/, or empty to reach GitHub directly",
        "\"https://example.com/\""),
    new(ConfigKeys.Language, null, value => Languages.Parse(value) is not null,
        "en, zh-Hans or zh-Hant", "\"zh-Hans\""),
    new(ConfigKeys.RunHooks, "true", value => value is "true" or "false", "true or false", "false") {
      Boolean = true,
    },
  ];

  private static readonly Key[] s_workspaceKeys = [
    new(ConfigKeys.Restart, RestartNever, value => value is RestartNever or RestartOnFailure,
        $"{RestartNever} or {RestartOnFailure}", "\"on-failure\""),
  ];

  private static readonly SemaphoreSlim s_changes = new(1, 1);

  private readonly string _configPath = Path.Join(configDirectory, "config.toml");
  private readonly string _liprcPath = Path.Join(configDirectory, "liprc.json");

  /// Whether a dry run reads the configuration (protocol/lip.1.scd, "Dry run"): it converts no
  /// liprc.json, but takes its value.
  public bool DryRun { get; set; }

  public async Task<string?> GetAsync(
      Scope scope, string key, CancellationToken cancellationToken = default) {
    ThrowIfCancelled(cancellationToken);
    Key known = CheckKey(key, scope);
    return await ValueOf(known, await Load(WorkspaceOf(scope)));
  }

  public async Task<IReadOnlyList<Setting>> ListAsync(
      Scope scope, CancellationToken cancellationToken = default) {
    ThrowIfCancelled(cancellationToken);
    string? root = WorkspaceOf(scope);
    Dictionary<string, string> values = await Load(root);
    List<Setting> settings = [];
    foreach (Key key in KeysOf(root)) {
      settings.Add(new Setting(key.Name, await ValueOf(key, values)));
    }

    return settings;
  }

  public async Task SetAsync(
      Scope scope, string key, string value, CancellationToken cancellationToken = default) {
    ThrowIfCancelled(cancellationToken);
    Key known = CheckKey(key, scope);
    if (!known.IsValid(value)) {
      throw new LipException(
          key == ConfigKeys.GithubProxy
              ? ErrorCodes.PkgInvalidGithubProxy
              : ErrorCodes.PkgInvalidArgument,
          $"'{value}' is not a valid value of {key}: expected {known.Expected}.");
    }

    RunTrace.Write("config", $"setting {key}");
    await Change(WorkspaceOf(scope), values => values[key] = value, cancellationToken);
  }

  public async Task DeleteAsync(
      Scope scope, string key, CancellationToken cancellationToken = default) {
    ThrowIfCancelled(cancellationToken);
    _ = CheckKey(key, scope);
    RunTrace.Write("config", $"deleting {key}");
    await Change(WorkspaceOf(scope), values => values.Remove(key), cancellationToken);
  }

  private static void ThrowIfCancelled(CancellationToken cancellationToken) {
    if (cancellationToken.IsCancellationRequested) {
      throw Cancelled();
    }
  }

  private static LipException Cancelled(Exception? inner = null) =>
      new(ErrorCodes.PkgTaskCancelled, "The use of the configuration was cancelled.", inner);

  private static Key CheckKey(string key, Scope scope) {
    (Key[] known, Key[] other, string name, string otherName) = scope == Scope.Workspace
        ? (s_workspaceKeys, s_userKeys, "workspace", "user")
        : (s_userKeys, s_workspaceKeys, "user", "workspace");
    if (known.FirstOrDefault(k => k.Name == key) is { } found) {
      return found;
    }

    string keys = (known.Length == 1 ? "whose only key is " : "whose keys are ")
        + string.Join(" and ", known.Select(k => k.Name));
    string hint = other.Any(k => k.Name == key)
        ? $" '{key}' belongs to the {otherName} configuration scope."
        : "";
    throw new LipException(
        ErrorCodes.PkgInvalidArgument,
        $"'{key}' is not a key of the {name} configuration, {keys}.{hint}");
  }

  /// The workspace whose configuration a scope names, null for that of the user.
  private string? WorkspaceOf(Scope scope) =>
      scope == Scope.User
          ? null
          : workspace ?? throw new LipException(
              ErrorCodes.PkgInvalidArgument,
              "Workspace configuration requires a workspace path.");

  /// The value of a key, its default when it has none or one that is not valid, such as that of a
  /// liprc.json; the warning leaves out the value, which may hold credentials.
  private async Task<string?> ValueOf(Key key, Dictionary<string, string> values) {
    if (!values.TryGetValue(key.Name, out string? value)) {
      return key.Default;
    }

    if (key.IsValid(value)) {
      return value;
    }

    await userInteraction.PrintWarning(
        $"The configured value of {key.Name} is not valid and is ignored.");
    return key.Default;
  }

  private sealed record Key(
      string Name, string? Default, Func<string, bool> IsValid, string Expected, string Example) {
    public bool Boolean { get; init; }
  }

  private static Key[] KeysOf(string? root) => root is null ? s_userKeys : s_workspaceKeys;

  private string PathOf(string? root) =>
      root is null ? _configPath : fileSystem.Path.Join(root, ".lip", "config.toml");

  private async Task Change(
      string? root,
      Action<Dictionary<string, string>> change,
      CancellationToken cancellationToken) {
    try {
      await s_changes.WaitAsync(cancellationToken);
    }
    catch (OperationCanceledException ex) {
      throw Cancelled(ex);
    }

    try {
      Dictionary<string, string> values = await Load(root);
      change(values);
      await Save(root, values);
    }
    finally {
      s_changes.Release();
    }
  }

  private async Task<Dictionary<string, string>> Load(string? root) {
    string path = PathOf(root);
    if (!fileSystem.File.Exists(path)) {
      RunTrace.Write("config", $"{path} does not exist");
      return root is null ? await MigrateLiprc() : [];
    }

    Key[] keys = KeysOf(root);
    string example = string.Join(
        " and ",
        [$"'{_formatKey} = {_format}'", .. keys.Select(k => $"'{k.Name} = {k.Example}'")]);
    try {
      RunTrace.Write("config", $"reading {path}");
      using JsonDocument document = TomlJson.Parse(await fileSystem.File.ReadAllBytesAsync(path));
      JsonElement file = document.RootElement;
      if (!IsInteger(file, _formatKey, _format)) {
        throw new InvalidDataException(
            $"Its field {_formatKey} is missing or not {_format}; it "
            + $"must be '{_formatKey} = {_format}'.");
      }

      Dictionary<string, string> values = [];
      foreach (Key key in keys) {
        if (!file.TryGetProperty(key.Name, out JsonElement value)) {
          continue;
        }

        if (key.Boolean && value.ValueKind is JsonValueKind.True or JsonValueKind.False) {
          values[key.Name] = value.ValueKind == JsonValueKind.True ? "true" : "false";
          continue;
        }

        if (key.Boolean || value.ValueKind != JsonValueKind.String
            || !key.IsValid(value.GetString()!)) {
          throw new InvalidDataException(
              $"Its field {key.Name} is not valid; it must be {key.Expected}.");
        }

        values[key.Name] = value.GetString()!;
      }

      if (root is null) {
        TraceProxy(values);
      }

      return values;
    }
    catch (Exception ex) {
      RunTrace.Write("config", $"cannot read {path}: {ex}");
      await userInteraction.PrintError(
          $"Cannot read the configuration file {path}: {ex.Message}");
      await userInteraction.PrintInfo(
          $"Continuing as if the file were empty. Fix the file so that it is TOML with the"
          + $" lines {example}, or rewrite it through configuration settings.");

      return [];
    }
  }

  private async Task<Dictionary<string, string>> MigrateLiprc() {
    if (!fileSystem.File.Exists(_liprcPath)) {
      RunTrace.Write("config", $"{_liprcPath} does not exist either; using the defaults");
      return [];
    }

    Dictionary<string, string> values = [];
    try {
      RunTrace.Write("config", $"reading the v0.x configuration file {_liprcPath}");
      using JsonDocument document =
          JsonDocument.Parse(await fileSystem.File.ReadAllBytesAsync(_liprcPath));
      JsonElement file = document.RootElement;
      if (file.ValueKind != JsonValueKind.Object
          || (file.TryGetProperty(_liprcFormatVersionKey, out _)
              && !IsInteger(file, _liprcFormatVersionKey, 3))) {
        throw new InvalidDataException(
            $"It is not a JSON object whose field {_liprcFormatVersionKey}, when present, is 3.");
      }

      if (file.TryGetProperty(ConfigKeys.GithubProxy, out JsonElement value)
          && value.ValueKind == JsonValueKind.String) {
        values[ConfigKeys.GithubProxy] = value.GetString()!;
      }
    }
    catch (Exception ex) {
      RunTrace.Write("config", $"cannot read {_liprcPath}: {ex}");
      await userInteraction.PrintError(
          $"Cannot read the v0.x configuration file {_liprcPath}: {ex.Message}");
      await userInteraction.PrintInfo(
          $"Continuing with the default configuration (no {ConfigKeys.GithubProxy}) and keeping "
          + $"{_liprcPath} as it is.");

      return [];
    }

    TraceProxy(values);
    if (DryRun) {
      RunTrace.Write("config", $"dry run: keeping {_liprcPath} and writing no {_configPath}");
      return values;
    }

    await Save(root: null, values);
    RunTrace.Write("config", $"deleting {_liprcPath}");
    fileSystem.File.Delete(_liprcPath);
    await userInteraction.PrintInfo(
        $"Converted the v0.x configuration file {_liprcPath} to {_configPath}.");

    return values;
  }

  private static bool IsInteger(JsonElement file, string key, int expected) =>
      file.TryGetProperty(key, out JsonElement value)
      && value.ValueKind == JsonValueKind.Number
      && value.TryGetDouble(out double number)
      && number == expected;

  private static void TraceProxy(Dictionary<string, string> values) {
    bool configured = values.TryGetValue(ConfigKeys.GithubProxy, out string? proxy);
    RunTrace.Write(
        "config", $"{ConfigKeys.GithubProxy} = {DescribeProxy(configured ? proxy : null)}");
  }

  /// A github_proxy value for the trace: only its scheme and host, since its user info, path or
  /// query may carry a token. Null is one that is not configured.
  internal static string DescribeProxy(string? value) =>
      value switch {
        null => "(not configured)",
        "" => "(empty: GitHub is reached directly)",
        _ when Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) && uri.Host != "" =>
            $"{uri.Scheme}://{uri.Host}/...",
        _ => "(a value that is not an absolute URL)",
      };

  /// Replaces the file, without the keys that have their default.
  private async Task Save(string? root, Dictionary<string, string> values) {
    string path = PathOf(root);
    string directory = fileSystem.Path.GetDirectoryName(path)!;
    JsonObject document = new() { [_formatKey] = _format };
    foreach (Key key in KeysOf(root)) {
      if (values.TryGetValue(key.Name, out string? value) && value != key.Default) {
        document[key.Name] = key.Boolean ? JsonValue.Create(value == "true") : value;
      }
    }

    string tempPath = fileSystem.Path.Join(directory, $"{Guid.NewGuid():N}.tmp");
    try {
      bool created = !fileSystem.Directory.Exists(directory);
      fileSystem.Directory.CreateDirectory(directory);
      if (root is not null && created && OperatingSystem.IsWindows()) {
        fileSystem.File.SetAttributes(
            directory, fileSystem.File.GetAttributes(directory) | FileAttributes.Hidden);
      }

      RunTrace.Write("config", $"writing {tempPath}");
      using (Stream writeStream = fileSystem.File.Create(tempPath))
      using (StreamWriter writer = new(writeStream)) {
        await writer.WriteAsync(TomlJson.Serialize(document));
      }

      RunTrace.Write("config", $"renaming {tempPath} to {path}");
      fileSystem.File.Move(tempPath, path, overwrite: true);
    }
    catch (IOException ex) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          $"Cannot write the configuration file {path}; it was not changed.", ex);
    }
    catch (UnauthorizedAccessException ex) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          $"Not allowed to write the configuration file {path}; it was not changed.", ex);
    }
    finally {
      if (fileSystem.File.Exists(tempPath)) {
        fileSystem.File.Delete(tempPath);
      }
    }
  }
}
