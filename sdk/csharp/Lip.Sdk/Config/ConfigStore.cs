using System.IO.Abstractions;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Json;
using Lip.Sdk.Mcmod;


namespace Lip.Sdk.Config;

/// Reads and writes the configuration of the two scopes (prot/config.toml.5.scd): the user
/// configuration, &lt;Config&gt;/config.toml (config.schema.toml), whose keys are github_proxy
/// and language, both without a default, and run_hooks, a boolean, default true; and the workspace configuration, .lip/config.toml in the workspace root
/// (workspace-config.schema.toml), whose only key is restart, default "never". Each is a TOML file
/// (prot/lip-protocol.7.scd) with "format" 4 and a mapping of the keys of its scope to their values. A
/// missing, unreadable or invalid file means every key of its scope is absent: it takes its
/// default, or has no value.
///
/// lip v0.x kept the configuration in &lt;Config&gt;/liprc.json. When config.toml is missing and
/// liprc.json is a JSON object whose format_version, when present, is 3 (lip before February 2026
/// wrote none), its configuration is written atomically as config.toml before it is read, and
/// liprc.json is deleted (prot/lip-compatibility.7.scd, "liprc.json"); a dry run reads it the same
/// way but writes no config.toml and keeps it. Any other liprc.json is kept, and every key has its
/// default.
///
/// When github_proxy is not configured, the proxy that lip uses is the automatic proxy when the
/// user is in mainland China (prot/config.toml.5.scd, "Region"); inMainlandChina decides that,
/// for tests, and MainlandChina.Of(Host.HostEnvironment.Current) without it.
///
/// The changes (SetAsync, DeleteAsync) of the files by this process are made one at a time: each
/// reads the file and writes it whole, atomically.
public class ConfigStore(
    IFileSystem fileSystem, IUserInteraction userInteraction, Func<string>? workspaceRoot = null,
    string? configDirectory = null, Func<bool>? inMainlandChina = null) {
  /// The name of the configuration file of each scope.
  public const string FileName = "config.toml";

  public const string GithubProxyKey = "github_proxy";

  public const string LanguageKey = "language";

  public const string RunHooksKey = "run_hooks";

  /// The values of language (prot/config.toml.5.scd, "User configuration").
  public static readonly IReadOnlyList<string> Languages = ["en", "zh-Hans", "zh-Hant"];

  public const string RestartKey = "restart";

  public const string RestartNever = "never";

  public const string RestartOnFailure = "on-failure";

  /// The configuration file of lip v0.x in the config directory (prot/lip-compatibility.7.scd,
  /// "liprc.json").
  public const string LiprcFileName = "liprc.json";

  private const string _liprcFormatVersionKey = "format_version";

  // The config directory of the environment that the service is created for, unless one is given:
  // a test on the real file system gives its own, so that it does not read that of the user.
  private readonly string _configPath =
      Path.Join(configDirectory ?? Host.HostEnvironment.Current.ConfigDirectory, FileName);

  private readonly string _liprcPath =
      Path.Join(configDirectory ?? Host.HostEnvironment.Current.ConfigDirectory, LiprcFileName);

  private static readonly Key _githubProxy = new(
      GithubProxyKey, null, GithubProxy.IsValid,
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

  // The changes of a configuration file by this process, one at a time: each reads the file
  // and writes it whole, and the daemon carries out the commands of several clients at once.
  private static readonly SemaphoreSlim s_changes = new(1, 1);

  private readonly string? _configDirectory = configDirectory;
  private readonly Func<string>? _workspaceRootArgument = workspaceRoot;
  private readonly Func<bool>? _inMainlandChina = inMainlandChina;
  private readonly IFileSystem _fileSystem = fileSystem;
  private readonly IUserInteraction _userInteraction = userInteraction;
  private readonly Func<string> _workspaceRoot =
      workspaceRoot ?? fileSystem.Directory.GetCurrentDirectory;

  /// Whether the store reads a liprc.json without converting it: it writes no config.toml and
  /// keeps liprc.json (prot/lip.1.scd, "Dry run"). SetAsync and DeleteAsync of such a store
  /// throw InvalidOperationException.
  public bool DryRun { get; init; }

  private void ThrowIfDryRun() {
    if (DryRun) {
      throw new InvalidOperationException("A dry run changes no configuration file.");
    }
  }

  /// The same store as a dry run (DryRun).
  internal ConfigStore AsDryRun() =>
      new(_fileSystem, _userInteraction, _workspaceRootArgument, _configDirectory, _inMainlandChina) {
        DryRun = true,
      };

  /// Removes a key from the file of the scope, so that it takes its default or has no value,
  /// rewriting the file atomically. A name that is not a key of the scope throws
  /// ArgumentException.
  public async Task DeleteAsync(
      Scope scope, string name, CancellationToken cancellationToken = default) {
    ThrowIfDryRun();
    bool workspace = scope == Scope.Workspace;
    Key configKey = CheckKey(name, workspace);
    await s_changes.WaitAsync(cancellationToken);
    try {
      Dictionary<string, string> values = await Load(workspace);
      RunTrace.Write("config", $"deleting {name}");
      values.Remove(configKey.Name);
      await Save(workspace, values);
    }
    finally {
      s_changes.Release();
    }
  }

  /// The value of a key of the scope: what the file gives it, else its default; null when it has
  /// no value. A name that is not a key of the scope throws ArgumentException.
  public async Task<string?> GetAsync(
      Scope scope, string name, CancellationToken cancellationToken = default) {
    bool workspace = scope == Scope.Workspace;
    Key configKey = CheckKey(name, workspace);
    cancellationToken.ThrowIfCancellationRequested();
    return ValueOf(configKey, await Load(workspace, DryRun));
  }

  /// The value of github_proxy: a URI, "" (GitHub is reached directly), or null when it is not
  /// configured.
  public async Task<string?> GithubProxyAsync(CancellationToken cancellationToken = default) {
    cancellationToken.ThrowIfCancellationRequested();
    return ValueOf(_githubProxy, await Load(workspace: false, DryRun));
  }

  /// The proxy that the GitHub requests go through (GithubProxy.Effective of github_proxy): ""
  /// for none.
  public async Task<string> EffectiveGithubProxyAsync(
      CancellationToken cancellationToken = default) =>
      GithubProxy.Effective(await GithubProxyAsync(cancellationToken), InMainlandChina);

  /// The automatic proxy when the user is in mainland China, or null (prot/config.toml.5.scd,
  /// "Region"). It applies only when github_proxy is not configured.
  internal string? AutomaticGithubProxy() => InMainlandChina() ? GithubProxy.Automatic : null;

  internal bool InMainlandChina() => _inMainlandChina?.Invoke() ?? MainlandChina.Of(Host.HostEnvironment.Current);

  /// The value of run_hooks, true by default.
  public async Task<bool> RunHooksAsync(CancellationToken cancellationToken = default) {
    cancellationToken.ThrowIfCancellationRequested();
    return ValueOf(_runHooks, await Load(workspace: false, DryRun)) != "false";
  }

  /// A github_proxy value for the run trace (GithubProxy.Describe).
  internal static string DescribeProxy(string? githubProxy) => GithubProxy.Describe(githubProxy);

  /// Every key of the scope with its value, in the order of its keys.
  public async Task<IReadOnlyList<Setting>> ListAsync(
      Scope scope, CancellationToken cancellationToken = default) {
    bool workspace = scope == Scope.Workspace;
    cancellationToken.ThrowIfCancellationRequested();
    Dictionary<string, string> values = await Load(workspace, DryRun);
    return [.. KeysOf(workspace).Select(key => new Setting(key.Name, ValueOf(key, values)))];
  }

  /// Sets a key of the scope, which may be "", rewriting its file atomically, with format and
  /// without the keys at their default. An invalid key or value throws ArgumentException and
  /// changes nothing: a file with it would be invalid against the schema of the scope.
  public async Task SetAsync(
      Scope scope, string name, string value, CancellationToken cancellationToken = default) {
    ThrowIfDryRun();
    bool workspace = scope == Scope.Workspace;
    Key configKey = CheckKey(name, workspace);
    if (!configKey.IsValid(value)) {
      throw new ArgumentException(
          $"'{value}' is not a valid value of {name}: set {configKey.Expected}"
          + (configKey.Default is null
              ? $", or run 'lip config delete {name}{Flag(workspace)}' to remove it."
              : $", or run 'lip config delete {name}{Flag(workspace)}' to reset it to"
                  + $" {configKey.Default}."));
    }

    await s_changes.WaitAsync(cancellationToken);
    try {
      Dictionary<string, string> values = await Load(workspace);
      // The value is not traced: a proxy URL may carry a token.
      RunTrace.Write("config", $"setting {name}");
      values[configKey.Name] = value;
      await Save(workspace, values);
    }
    finally {
      s_changes.Release();
    }
  }

  /// A configuration key: its default, or null when it has none; whether a string is one of its
  /// values; and how to describe its values and give one in a TOML file.
  /// A Boolean key holds a TOML boolean, which lip reads and writes as "true" or "false".
  private sealed record Key(
      string Name, string? Default, Func<string, bool> IsValid, string Expected, string Example) {
    public bool Boolean { get; init; }
  }

  private static Key[] KeysOf(bool workspace) =>
      workspace ? [_restart] : [_githubProxy, _language, _runHooks];

  private static string ScopeName(bool workspace) =>
      workspace ? "the workspace configuration" : "the user configuration";

  private static string Flag(bool workspace) => workspace ? " --workspace" : "";

  private static string? ValueOf(Key key, Dictionary<string, string> values) =>
      values.TryGetValue(key.Name, out string? value) ? value : key.Default;

  // An unknown key is a mistake of the user, not of lip: ArgumentException, not
  // KeyNotFoundException, which the CLI reports as a bug.
  private static Key CheckKey(string key, bool workspace) {
    if (KeysOf(workspace).FirstOrDefault(k => k.Name == key) is { } configKey) {
      return configKey;
    }

    Key[] known = KeysOf(workspace);
    string keys = (known.Length == 1 ? "whose only key is " : "whose keys are ")
        + string.Join(" and ", known.Select(k => k.Name));
    string hint = KeysOf(!workspace).Any(k => k.Name == key)
        ? workspace
            ? $" {key} is a key of the user configuration: run the command without --workspace."
            : $" {key} is a key of the workspace configuration: add --workspace."
        : "";
    throw new ArgumentException(
        $"'{key}' is not a key of {ScopeName(workspace)}, {keys}.{hint}");
  }

  private string PathOf(bool workspace) =>
      workspace
          ? _fileSystem.Path.GetFullPath(
              _fileSystem.Path.Join(_workspaceRoot(), ".lip", "config.toml"))
          : _configPath;

  /// The keys that the file of the scope gives a value, with their values; none when the file is
  /// missing, unreadable or invalid. A missing user configuration is read from liprc.json.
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

      // Keys that are not configuration keys of the scope are ignored, whatever their value.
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
      string key = keys[0].Name;
      await _userInteraction.PrintError(
          $"Cannot read the configuration file {path}: {ex.Message}");
      await _userInteraction.PrintInfo(
          $"lip continues as if the file were empty. Fix the file so that it is TOML with the"
          + $" lines {example}, or run 'lip config set {key} <VALUE>{Flag(workspace)}' or"
          + $" 'lip config delete {key}{Flag(workspace)}' to rewrite it.");

      return [];
    }
  }

  /// Migrates liprc.json to config.toml (prot/lip-compatibility.7.scd, "liprc.json"). Returns the
  /// keys it gives a value; none when there is no liprc.json or it is not one that Section 4
  /// reads, which is kept. A dry run only reads it: it writes no config.toml and keeps liprc.json.
  private async Task<Dictionary<string, string>> MigrateLiprc(bool dryRun) {
    if (!_fileSystem.File.Exists(_liprcPath)) {
      RunTrace.Write("config", $"{_liprcPath} does not exist either; using the defaults");
      return [];
    }

    Dictionary<string, string> values = [];
    try {
      RunTrace.Write("config", $"reading the lip v0.x configuration file {_liprcPath}");
      using JsonDocument document = JsonDocument.Parse(
          await _fileSystem.File.ReadAllBytesAsync(_liprcPath));
      JsonElement root = document.RootElement;
      if (root.ValueKind != JsonValueKind.Object
          || (root.TryGetProperty(_liprcFormatVersionKey, out _)
              && PackageFileParser.IntegerMember(root, _liprcFormatVersionKey) != 3)) {
        throw new InvalidDataException(
            $"It is not a JSON object whose field {_liprcFormatVersionKey}, when present, is 3, "
            + "the only lip v0.x configuration that lip can convert.");
      }

      if (root.TryGetProperty(GithubProxyKey, out JsonElement value)
          && value.ValueKind == JsonValueKind.String) {
        values[GithubProxyKey] = value.GetString()!;
      }
    }
    catch (Exception ex) {
      RunTrace.Write("config", $"cannot read {_liprcPath}: {ex}");
      await _userInteraction.PrintError(
          $"Cannot read the lip v0.x configuration file {_liprcPath}: {ex.Message}");
      await _userInteraction.PrintInfo(
          $"lip continues with the default configuration (no {GithubProxyKey}) and keeps "
          + $"{_liprcPath} as it is. Run 'lip config set {GithubProxyKey} <URL>' to write "
          + $"{_configPath}, or delete {_liprcPath} if you no longer need it.");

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
        $"Converted the lip v0.x configuration file {_liprcPath} to {_configPath}.");

    return values;
  }

  /// Writes the file of the scope atomically (prot/config.toml.5.scd, prot/lip-protocol.7.scd): with
  /// "format", without the keys at their default; the whole content goes to a uniquely named .tmp
  /// file in the same directory, which is then renamed over the file. Writing the workspace
  /// configuration creates .lip, hidden on Windows (prot/lip-workspace.7.scd, "The .lip
  /// directory"), when it is missing.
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
      throw new IOException(
          $"Cannot write the configuration file {path}; it was not changed.", ex);
    }
    catch (UnauthorizedAccessException ex) {
      throw new UnauthorizedAccessException(
          $"lip is not allowed to write the configuration file {path}; it was not changed.", ex);
    }
    finally {
      if (_fileSystem.File.Exists(tempPath)) {
        _fileSystem.File.Delete(tempPath);
      }
    }
  }
}

/// The scope of a configuration key (prot/config.toml.5.scd).
public enum Scope {
  /// The user configuration: config.toml in the config directory.
  User,

  /// The workspace configuration: .lip/config.toml in a workspace.
  Workspace,
}

/// A configuration key with its value: what the file gives it, else its default; null for a key
/// without a default that the file gives no value.
public sealed record Setting(string Key, string? Value);
