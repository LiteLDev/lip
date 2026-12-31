using System.IO.Abstractions;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Cli.Infrastructure;
using Lip.Cli.Internal;
using Lip.Cli.Tui.I18n;
using Lip.Sdk;
using Lip.Sdk.Config;
using Lip.Sdk.Host;

namespace Lip.Cli.Host;

/// The configuration of lip for the SDK: config.toml in configDirectory for the user and
/// .lip/config.toml for a workspace (protocol/config.toml.5.scd), and the conversion of liprc.json
/// (protocol/lip-compatibility.7.scd, "liprc.json"). The SDK validates what it sets, and gives
/// the default of a key without a value.
public sealed class TomlConfigProvider(
    IFileSystem fileSystem, IUserInteraction userInteraction, string configDirectory)
    : IConfigProvider {
  private const string _formatKey = "format";
  private const int _format = 4;
  private const string _liprcFormatVersionKey = "format_version";

  private static readonly Key[] s_userKeys = [
    new(Config.GithubProxy, null, Config.IsValidGithubProxy,
        "a URL prefix like https://example.com/, or empty to reach GitHub directly",
        "\"https://example.com/\""),
    new(Config.Language, null, value => Languages.Parse(value) is not null,
        "en, zh-Hans or zh-Hant", "\"zh-Hans\""),
    new(Config.RunHooks, "true", value => value is "true" or "false", "true or false", "false") {
      Boolean = true,
    },
  ];

  private static readonly Key[] s_workspaceKeys = [
    new(Config.Restart, "never", value => value is "never" or "on-failure",
        "never or on-failure", "\"on-failure\""),
  ];

  private static readonly SemaphoreSlim s_changes = new(1, 1);

  private readonly string _configPath = Path.Join(configDirectory, "config.toml");
  private readonly string _liprcPath = Path.Join(configDirectory, "liprc.json");

  /// Whether a dry run reads the configuration (protocol/lip.1.scd, "Dry run"): it converts no
  /// liprc.json, but takes its value.
  public bool DryRun { get; set; }

  public async Task<string?> GetAsync(
      string? workspace, string key, CancellationToken cancellationToken) =>
      (await Load(workspace)).GetValueOrDefault(key);

  public async Task<IReadOnlyDictionary<string, string>> ListAsync(
      string? workspace, CancellationToken cancellationToken) => await Load(workspace);

  public Task SetAsync(
      string? workspace, string key, string value, CancellationToken cancellationToken) =>
      Change(workspace, values => values[key] = value, cancellationToken);

  public Task DeleteAsync(string? workspace, string key, CancellationToken cancellationToken) =>
      Change(workspace, values => values.Remove(key), cancellationToken);

  private sealed record Key(
      string Name, string? Default, Func<string, bool> IsValid, string Expected, string Example) {
    public bool Boolean { get; init; }
  }

  private static Key[] KeysOf(string? workspace) => workspace is null ? s_userKeys : s_workspaceKeys;

  private string PathOf(string? workspace) =>
      workspace is null ? _configPath : fileSystem.Path.Join(workspace, ".lip", "config.toml");

  private async Task Change(
      string? workspace,
      Action<Dictionary<string, string>> change,
      CancellationToken cancellationToken) {
    await s_changes.WaitAsync(cancellationToken);
    try {
      Dictionary<string, string> values = await Load(workspace);
      change(values);
      await Save(workspace, values);
    }
    finally {
      s_changes.Release();
    }
  }

  private async Task<Dictionary<string, string>> Load(string? workspace) {
    string path = PathOf(workspace);
    if (!fileSystem.File.Exists(path)) {
      RunTrace.Write("config", $"{path} does not exist");
      return workspace is null ? await MigrateLiprc() : [];
    }

    Key[] keys = KeysOf(workspace);
    string example = string.Join(
        " and ",
        [$"'{_formatKey} = {_format}'", .. keys.Select(k => $"'{k.Name} = {k.Example}'")]);
    try {
      RunTrace.Write("config", $"reading {path}");
      using JsonDocument document = TomlJson.Parse(await fileSystem.File.ReadAllBytesAsync(path));
      JsonElement root = document.RootElement;
      if (!IsInteger(root, _formatKey, _format)) {
        throw new InvalidDataException(
            $"Its field {_formatKey} is missing or not {_format}; it "
            + $"must be '{_formatKey} = {_format}'.");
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

      if (workspace is null) {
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
      JsonElement root = document.RootElement;
      if (root.ValueKind != JsonValueKind.Object
          || (root.TryGetProperty(_liprcFormatVersionKey, out _)
              && !IsInteger(root, _liprcFormatVersionKey, 3))) {
        throw new InvalidDataException(
            $"It is not a JSON object whose field {_liprcFormatVersionKey}, when present, is 3.");
      }

      if (root.TryGetProperty(Config.GithubProxy, out JsonElement value)
          && value.ValueKind == JsonValueKind.String) {
        values[Config.GithubProxy] = value.GetString()!;
      }
    }
    catch (Exception ex) {
      RunTrace.Write("config", $"cannot read {_liprcPath}: {ex}");
      await userInteraction.PrintError(
          $"Cannot read the v0.x configuration file {_liprcPath}: {ex.Message}");
      await userInteraction.PrintInfo(
          $"Continuing with the default configuration (no {Config.GithubProxy}) and keeping "
          + $"{_liprcPath} as it is.");

      return [];
    }

    TraceProxy(values);
    if (DryRun) {
      RunTrace.Write("config", $"dry run: keeping {_liprcPath} and writing no {_configPath}");
      return values;
    }

    await Save(workspace: null, values);
    RunTrace.Write("config", $"deleting {_liprcPath}");
    fileSystem.File.Delete(_liprcPath);
    await userInteraction.PrintInfo(
        $"Converted the v0.x configuration file {_liprcPath} to {_configPath}.");

    return values;
  }

  private static bool IsInteger(JsonElement root, string key, int expected) =>
      root.TryGetProperty(key, out JsonElement value)
      && value.ValueKind == JsonValueKind.Number
      && value.TryGetDouble(out double number)
      && number == expected;

  private static void TraceProxy(Dictionary<string, string> values) {
    bool configured = values.TryGetValue(Config.GithubProxy, out string? proxy);
    RunTrace.Write(
        "config", $"{Config.GithubProxy} = {Config.DescribeGithubProxy(proxy, configured)}");
  }

  /// Replaces the file, without the keys that have their default.
  private async Task Save(string? workspace, Dictionary<string, string> values) {
    string path = PathOf(workspace);
    string directory = fileSystem.Path.GetDirectoryName(path)!;
    JsonObject document = new() { [_formatKey] = _format };
    foreach (Key key in KeysOf(workspace)) {
      if (values.TryGetValue(key.Name, out string? value) && value != key.Default) {
        document[key.Name] = key.Boolean ? JsonValue.Create(value == "true") : value;
      }
    }

    string tempPath = fileSystem.Path.Join(directory, $"{Guid.NewGuid():N}.tmp");
    try {
      bool created = !fileSystem.Directory.Exists(directory);
      fileSystem.Directory.CreateDirectory(directory);
      if (workspace is not null && created && OperatingSystem.IsWindows()) {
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
