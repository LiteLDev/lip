using System.IO.Abstractions;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Json;
using Lip.Sdk.Mcmod;

namespace Lip.Sdk.Config;

/// Reads and writes user and workspace configuration files (protocol/lip-config.1.scd;
/// protocol/config.toml.5.scd).
public sealed class ConfigStore {
  internal const string FileName = "config.toml";
  internal const string GithubProxyKey = "github_proxy";
  internal const string LanguageKey = "language";
  internal const string RunHooksKey = "run_hooks";
  internal static readonly IReadOnlyList<string> Languages = ["en", "zh-Hans", "zh-Hant"];
  internal const string RestartKey = "restart";
  internal const string RestartNever = "never";
  internal const string RestartOnFailure = "on-failure";
  internal const string LiprcFileName = "liprc.json";
  private const string _liprcFormatVersionKey = "format_version";

  private static readonly Key _githubProxy = new(
      GithubProxyKey, null, GithubProxyHelper.IsValid,
      "a URL prefix like https://example.com/, or empty to reach GitHub directly",
      "\"https://example.com/\"");

  private static readonly Key _language = new(
      LanguageKey, null, value => Languages.Contains(value),
      "en, zh-Hans or zh-Hant", "\"zh-Hans\"");

  private static readonly Key _runHooks = new(
      RunHooksKey, "true", value => value is "true" or "false", "true or false", "false") {
    Boolean = true,
  };

  private static readonly Key _restart = new(
      RestartKey, RestartNever, value => value is RestartNever or RestartOnFailure,
      $"{RestartNever} or {RestartOnFailure}", $"\"{RestartOnFailure}\"");

  private static readonly SemaphoreSlim s_changes = new(1, 1);

  private readonly string _configPath;
  private readonly string _liprcPath;
  private readonly string? _configDirectory;
  private readonly Func<string>? _workspaceRootArgument;
  private readonly Func<bool>? _inMainlandChina;
  private readonly IFileSystem _fileSystem;
  private readonly IUserInteraction _userInteraction;
  private readonly Func<string> _workspaceRoot;
  private readonly bool _hasWorkspace;

  internal ConfigStore(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      Func<string>? workspaceRoot = null,
      string? configDirectory = null,
      Func<bool>? inMainlandChina = null,
      bool hasWorkspace = true) {
    _fileSystem = fileSystem;
    _userInteraction = userInteraction;
    _workspaceRootArgument = workspaceRoot;
    _configDirectory = configDirectory;
    _inMainlandChina = inMainlandChina;
    _hasWorkspace = hasWorkspace;
    _workspaceRoot = workspaceRoot ?? fileSystem.Directory.GetCurrentDirectory;
    string dir = configDirectory ?? Host.HostEnvironment.Current.ConfigDir;
    _configPath = Path.Join(dir, FileName);
    _liprcPath = Path.Join(dir, LiprcFileName);
  }

  internal bool DryRun { get; init; }

  private void ThrowIfDryRun() {
    if (DryRun) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed, "A dry run changes no configuration file.");
    }
  }

  internal ConfigStore AsDryRun() =>
      new(_fileSystem, _userInteraction, _workspaceRootArgument, _configDirectory, _inMainlandChina,
          _hasWorkspace) {
        DryRun = true,
      };

  public async Task DeleteAsync(
      Scope scope, string key, CancellationToken cancellationToken = default) {
    ThrowIfDryRun();
    bool workspace = scope == Scope.Workspace;
    RequireWorkspace(workspace);
    Key configKey = CheckKey(key, workspace);
    try {
      await s_changes.WaitAsync(cancellationToken);
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Configuration delete was cancelled.", ex);
    }

    try {
      Dictionary<string, string> values = await Load(workspace);
      RunTrace.Write("config", $"deleting {key}");
      values.Remove(configKey.Name);
      await Save(workspace, values);
    }
    finally {
      s_changes.Release();
    }
  }

  public async Task<string?> GetAsync(
      Scope scope, string key, CancellationToken cancellationToken = default) {
    bool workspace = scope == Scope.Workspace;
    RequireWorkspace(workspace);
    Key configKey = CheckKey(key, workspace);
    if (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Configuration read was cancelled.");
    }

    return ValueOf(configKey, await Load(workspace, DryRun));
  }

  internal async Task<string?> GithubProxyAsync(CancellationToken cancellationToken = default) {
    if (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Configuration read was cancelled.");
    }

    return ValueOf(_githubProxy, await Load(workspace: false, DryRun));
  }

  internal async Task<string> EffectiveGithubProxyAsync(
      CancellationToken cancellationToken = default) =>
      GithubProxyHelper.Effective(await GithubProxyAsync(cancellationToken), InMainlandChina);

  internal string? AutomaticGithubProxy() => InMainlandChina() ? GithubProxyHelper.Automatic : null;

  internal bool InMainlandChina() =>
      _inMainlandChina?.Invoke() ?? MainlandChina.Of(Host.HostEnvironment.Current);

  internal async Task<bool> RunHooksAsync(CancellationToken cancellationToken = default) {
    if (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Configuration read was cancelled.");
    }

    return ValueOf(_runHooks, await Load(workspace: false, DryRun)) != "false";
  }

  internal static string DescribeProxy(string? githubProxy) =>
      GithubProxyHelper.Describe(githubProxy);

  public async Task<IReadOnlyList<Setting>> ListAsync(
      Scope scope, CancellationToken cancellationToken = default) {
    bool workspace = scope == Scope.Workspace;
    RequireWorkspace(workspace);
    if (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Configuration list was cancelled.");
    }

    Dictionary<string, string> values = await Load(workspace, DryRun);
    return [.. KeysOf(workspace).Select(key => new Setting(key.Name, ValueOf(key, values)))];
  }

  public async Task SetAsync(
      Scope scope, string key, string value, CancellationToken cancellationToken = default) {
    ThrowIfDryRun();
    bool workspace = scope == Scope.Workspace;
    RequireWorkspace(workspace);
    Key configKey = CheckKey(key, workspace);
    if (!configKey.IsValid(value)) {
      string code = configKey.Name == GithubProxyKey
          ? ErrorCodes.PkgInvalidGithubProxy
          : ErrorCodes.PkgInvalidArgument;
      throw new LipException(
          code,
          $"'{value}' is not a valid value of {key}: expected {configKey.Expected}.");
    }

    try {
      await s_changes.WaitAsync(cancellationToken);
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Configuration write was cancelled.", ex);
    }

    try {
      Dictionary<string, string> values = await Load(workspace);
      RunTrace.Write("config", $"setting {key}");
      values[configKey.Name] = value;
      await Save(workspace, values);
    }
    finally {
      s_changes.Release();
    }
  }

  private void RequireWorkspace(bool workspace) {
    if (workspace && !_hasWorkspace) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          "Workspace configuration requires a workspace path.");
    }
  }

  private sealed record Key(
      string Name, string? Default, Func<string, bool> IsValid, string Expected, string Example) {
    public bool Boolean { get; init; }
  }

  private static Key[] KeysOf(bool workspace) =>
      workspace ? [_restart] : [_githubProxy, _language, _runHooks];

  private static string ScopeName(bool workspace) =>
      workspace ? "the workspace configuration" : "the user configuration";

  private static string? ValueOf(Key key, Dictionary<string, string> values) =>
      values.TryGetValue(key.Name, out string? value) ? value : key.Default;

  private static Key CheckKey(string key, bool workspace) {
    if (KeysOf(workspace).FirstOrDefault(k => k.Name == key) is { } configKey) {
      return configKey;
    }

    Key[] known = KeysOf(workspace);
    string keys = (known.Length == 1 ? "whose only key is " : "whose keys are ")
        + string.Join(" and ", known.Select(k => k.Name));
    string hint = KeysOf(!workspace).Any(k => k.Name == key)
        ? workspace
            ? $" '{key}' belongs to the user configuration scope."
            : $" '{key}' belongs to the workspace configuration scope."
        : "";
    throw new LipException(
        ErrorCodes.PkgInvalidArgument,
        $"'{key}' is not a key of {ScopeName(workspace)}, {keys}.{hint}");
  }

  private string PathOf(bool workspace) =>
      workspace
          ? _fileSystem.Path.GetFullPath(
              _fileSystem.Path.Join(_workspaceRoot(), ".lip", "config.toml"))
          : _configPath;

  private async Task<Dictionary<string, string>> Load(bool workspace, bool dryRun = false) {
    string path = PathOf(workspace);
    if (!_fileSystem.File.Exists(path)) {
      RunTrace.Write("config", $"{path} does not exist");
      return workspace ? [] : await MigrateLiprc(dryRun);
    }

    Key[] keys = KeysOf(workspace);
    string example = string.Join(
        " and ",
        [$"'{PackageFormat.FormatKey} = {PackageFormat.Format}'",
          .. keys.Select(k => $"'{k.Name} = {k.Example}'")]);
    try {
      RunTrace.Write("config", $"reading {path}");
      using JsonDocument document =
          TomlJson.Parse(await _fileSystem.File.ReadAllBytesAsync(path));
      JsonElement root = document.RootElement;
      if (root.ValueKind != JsonValueKind.Object) {
        throw new InvalidDataException(
            $"It is not a TOML table of configuration keys to their values, like {example} on"
            + " separate lines.");
      }

      if (PackageFileParser.Format(root) != PackageFormat.Format) {
        throw new InvalidDataException(
            $"Its field {PackageFormat.FormatKey} is missing or not {PackageFormat.Format}; it "
            + $"must be '{PackageFormat.FormatKey} = {PackageFormat.Format}'.");
      }

      Dictionary<string, string> values = [];
      foreach (Key key in keys) {
        if (!root.TryGetProperty(key.Name, out JsonElement value)) {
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

      if (!workspace) {
        RunTrace.Write(
            "config",
            $"{GithubProxyKey} = {DescribeProxy(values.GetValueOrDefault(GithubProxyKey))}");
      }

      return values;
    }
    catch (Exception ex) {
      RunTrace.Write("config", $"cannot read {path}: {ex}");
      await _userInteraction.PrintError(
          $"Cannot read the configuration file {path}: {ex.Message}");
      await _userInteraction.PrintInfo(
          $"Continuing as if the file were empty. Fix the file so that it is TOML with the"
          + $" lines {example}, or rewrite it through configuration settings.");

      return [];
    }
  }

  private async Task<Dictionary<string, string>> MigrateLiprc(bool dryRun) {
    if (!_fileSystem.File.Exists(_liprcPath)) {
      RunTrace.Write("config", $"{_liprcPath} does not exist either; using the defaults");
      return [];
    }

    Dictionary<string, string> values = [];
    try {
      RunTrace.Write("config", $"reading the v0.x configuration file {_liprcPath}");
      using JsonDocument document = JsonDocument.Parse(
          await _fileSystem.File.ReadAllBytesAsync(_liprcPath));
      JsonElement root = document.RootElement;
      if (root.ValueKind != JsonValueKind.Object
          || (root.TryGetProperty(_liprcFormatVersionKey, out _)
              && PackageFileParser.IntegerMember(root, _liprcFormatVersionKey) != 3)) {
        throw new InvalidDataException(
            $"It is not a JSON object whose field {_liprcFormatVersionKey}, when present, is 3.");
      }

      if (root.TryGetProperty(GithubProxyKey, out JsonElement value)
          && value.ValueKind == JsonValueKind.String) {
        values[GithubProxyKey] = value.GetString()!;
      }
    }
    catch (Exception ex) {
      RunTrace.Write("config", $"cannot read {_liprcPath}: {ex}");
      await _userInteraction.PrintError(
          $"Cannot read the v0.x configuration file {_liprcPath}: {ex.Message}");
      await _userInteraction.PrintInfo(
          $"Continuing with the default configuration (no {GithubProxyKey}) and keeping "
          + $"{_liprcPath} as it is.");

      return [];
    }

    RunTrace.Write(
        "config",
        $"{GithubProxyKey} = {DescribeProxy(values.GetValueOrDefault(GithubProxyKey))}");
    if (dryRun) {
      RunTrace.Write("config", $"dry run: keeping {_liprcPath} and writing no {_configPath}");
      return values;
    }

    await Save(workspace: false, values);
    RunTrace.Write("config", $"deleting {_liprcPath}");
    _fileSystem.File.Delete(_liprcPath);
    await _userInteraction.PrintInfo(
        $"Converted the v0.x configuration file {_liprcPath} to {_configPath}.");

    return values;
  }

  private async Task Save(bool workspace, Dictionary<string, string> values) {
    string path = PathOf(workspace);
    string directory = _fileSystem.Path.GetDirectoryName(path)!;
    JsonObject document = new() { [PackageFormat.FormatKey] = PackageFormat.Format };
    foreach (Key key in KeysOf(workspace)) {
      if (values.TryGetValue(key.Name, out string? value) && value != key.Default) {
        document[key.Name] = key.Boolean ? JsonValue.Create(value == "true") : value;
      }
    }

    string tempPath = _fileSystem.Path.Join(directory, $"{Guid.NewGuid():N}.tmp");
    try {
      bool created = !_fileSystem.Directory.Exists(directory);
      _fileSystem.Directory.CreateDirectory(directory);
      if (workspace && created) {
        _fileSystem.SetHidden(directory, true);
      }

      RunTrace.Write("config", $"writing {tempPath}");
      using (Stream writeStream = _fileSystem.File.Create(tempPath))
      using (StreamWriter writer = new(writeStream)) {
        await writer.WriteAsync(TomlJson.Serialize(document));
      }

      RunTrace.Write("config", $"renaming {tempPath} to {path}");
      _fileSystem.File.Move(tempPath, path, overwrite: true);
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
      if (_fileSystem.File.Exists(tempPath)) {
        _fileSystem.File.Delete(tempPath);
      }
    }
  }
}

/// Configuration scope: "user" or "workspace" (protocol/config.toml.5.scd).
public enum Scope {
  User,
  Workspace,
}

/// A configuration key and its effective value (null when unset without a default).
public sealed record Setting(string Key, string? Value);
