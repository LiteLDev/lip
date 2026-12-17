using System.IO.Abstractions;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Json;
using Lip.Sdk.Services;

namespace Lip.Sdk.ModConfig;

/// A failure of ModConfigService, with a stable code (Code) that an application maps to its own
/// texts.
internal sealed class ModConfigException(string code, string message, Exception? inner = null)
    : Exception(message, inner) {
  /// The path of the file is not a path of a configuration file in the mod directory.
  public const string CodePath = "ERR_MODCFG_PATH";

  /// The file cannot be read.
  public const string CodeRead = "ERR_MODCFG_READ";

  /// The file is not a JSON or TOML file.
  public const string CodeParse = "ERR_MODCFG_PARSE";

  /// The value cannot be held by the file, such as a null by a TOML file.
  public const string CodeValue = "ERR_MODCFG_VALUE";

  /// The file cannot be written.
  public const string CodeWrite = "ERR_MODCFG_WRITE";

  /// One of the codes above.
  public string Code { get; } = code;
}

/// A configuration file as an editor shows it: its format ("json" or "toml"), its value, its
/// schema reference (null without a schema) and whether that is the member or the key $schema
/// (SchemaMember), why its schema is not used (SchemaError, null when it is or there is none),
/// and the validation of its value (Report).
internal sealed record ModConfigReadResult(
    string Format,
    JsonNode Value,
    string? SchemaRef,
    bool SchemaMember,
    string? SchemaError,
    ConfigReport Report) {
  /// The text of the file read, which a TOML file is saved by changing.
  internal string Text { get; init; } = "";

  /// The schema of the file, null without one.
  internal ConfigSchema? Schema { get; init; }
}

/// The result of a change of the value of a file: why it is not taken, in English (Reason, null
/// when it is), whether that is because TOML holds no null (Null), and the validation of the
/// changed value (Report).
internal sealed record ModConfigCheckResult(string? Reason, bool Null, ConfigReport Report);

/// Reads, checks and writes the configuration files of an installed mod, as the interface of lip
/// does (prot/lip-tui.1.scd, "Configuration" and "Schemas"): the .json and .toml files below the
/// mod's config/ directory and its config.json and config.toml, with an optional JSON Schema that
/// describes and checks them. A JSON file may hold comments and trailing commas and is written
/// back without them; a TOML file is changed only where its value changed, keeping its comments.
///
/// modDirectory is the mod directory; a schema that is a file is inside it. fetch gets the body
/// of an https URL that a schema reference names, null forbidding them; cache keeps what it got
/// (the http-&lt;H&gt; entries of prot/lip-userspace.7.scd, "Cache") and is used when a request
/// fails, null for no cache.
internal sealed class ModConfigService(
    IFileSystem fileSystem,
    string modDirectory,
    Func<string, CancellationToken, Task<byte[]>>? fetch = null,
    ICacheService? cache = null) {
  private static readonly UTF8Encoding _strictUtf8 =
      new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

  private readonly IFileSystem _fs = fileSystem;
  private readonly Func<string, CancellationToken, Task<byte[]>> _fetch = fetch ?? NoFetch;
  private readonly ICacheService _cache = cache ?? new NoCache();

  /// The mod directory.
  public string ModDirectory { get; } = modDirectory;

  /// The configuration files of a mod directory, '/'-separated relative to it, in ordinal order:
  /// the .json and .toml files below config/ at any depth, and config.json and config.toml
  /// directly in it.
  public static IReadOnlyList<string> Files(IFileSystem fileSystem, string modDirectory) =>
      ModConfigs.Files(fileSystem, modDirectory);

  /// Reads a configuration file of the mod, at a '/'-separated path relative to the mod
  /// directory, and loads its schema. A schema that cannot be used does not fail it: the file is
  /// edited as without one, and SchemaError says why. Throws ModConfigException.
  public async Task<ModConfigReadResult> ReadAsync(
      string rel, CancellationToken cancellationToken = default) {
    string path = PathOf(rel);
    string text;
    try {
      text = _strictUtf8.GetString(await _fs.File.ReadAllBytesAsync(path, cancellationToken));
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
        or DecoderFallbackException) {
      throw new ModConfigException(
          ModConfigException.CodeRead, $"Cannot read {rel}: {ex.Message}", ex);
    }

    bool toml = IsToml(rel);
    JsonNode value;
    try {
      value = toml ? TomlConfigFile.Parse(text).Value : JsonConfigFile.Parse(text);
    }
    catch (Exception ex) when (ex is JsonException or TomlFormatException) {
      throw new ModConfigException(
          ModConfigException.CodeParse,
          $"{rel} is not a {(toml ? "TOML" : "JSON")} file: {ex.Message}", ex);
    }

    string? reference = ConfigSchema.WrittenReference(rel, text, value, out bool member);
    ConfigSchema? schema = null;
    string? schemaError = null;
    try {
      schema = await ConfigSchema.Load(
          _fs, path, ModDirectory, text, value, _fetch, _cache, cancellationToken);
    }
    catch (ConfigSchemaException ex) {
      schemaError = ex.Message;
    }

    return new ModConfigReadResult(
        toml ? "toml" : "json",
        value,
        schema?.Reference ?? reference,
        member,
        schemaError,
        schema?.Evaluate(value) ?? ConfigReport.Empty) {
      Text = text,
      Schema = schema,
    };
  }

  /// Checks a change of the value of a file, from before to after, whose location is the JSON
  /// Pointer of the value that changed (of the array or the object, for a value added to it or
  /// removed from it). The change is not taken when, with it, the validation gives an error at
  /// the location or below it that it does not give without it. Throws ModConfigException.
  public async Task<ModConfigCheckResult> CheckAsync(
      string rel, JsonNode before, JsonNode after, string location,
      CancellationToken cancellationToken = default) =>
      Check(await ReadAsync(rel, cancellationToken), before, after, location);

  internal static ModConfigCheckResult Check(
      ModConfigReadResult read, JsonNode before, JsonNode after, string location) {
    if (read.Format == "toml" && !TomlConfigFile.CanHold(after)) {
      return new ModConfigCheckResult("TOML has no null.", true, read.Report);
    }

    if (read.Schema is not { } schema) {
      return new ModConfigCheckResult(null, false, ConfigReport.Empty);
    }

    ConfigReport report = schema.Evaluate(after);
    return new ModConfigCheckResult(
        report.NewErrorAtOrBelow(schema.Evaluate(before), location), false, report);
  }

  /// Writes the value of a configuration file atomically (prot/lip-protocol.7.scd, "Files"). A
  /// JSON file is written as a JSON file, which holds no comments. A TOML file keeps its
  /// comments, and changes only where the value differs. Throws ModConfigException.
  public async Task SaveAsync(
      string rel, JsonNode value, CancellationToken cancellationToken = default) {
    string path = PathOf(rel);
    string text;
    if (IsToml(rel)) {
      if (value is not JsonObject table || !TomlConfigFile.CanHold(value)) {
        throw new ModConfigException(
            ModConfigException.CodeValue,
            $"{rel} is a TOML file, which holds a table without null.");
      }

      string current = _fs.File.Exists(path)
          ? await ReadText(rel, path, cancellationToken)
          : "";
      TomlConfigFile file;
      try {
        file = TomlConfigFile.Parse(current);
      }
      catch (TomlFormatException) {
        file = TomlConfigFile.Parse("");
      }

      file.Value.Clear();
      foreach ((string key, JsonNode? member) in table) {
        file.Value[key] = member?.DeepClone();
      }

      text = file.Serialize();
    } else {
      text = JsonConfigFile.Serialize(value);
    }

    await Save(rel, path, text, cancellationToken);
  }

  internal async Task Save(
      string rel, string path, string text, CancellationToken cancellationToken) {
    string temporary = path + ".tmp";
    try {
      await _fs.File.WriteAllBytesAsync(temporary, Encoding.UTF8.GetBytes(text), cancellationToken);
      _fs.File.Move(temporary, path, overwrite: true);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      try {
        _fs.File.Delete(temporary);
      }
      catch (Exception other) when (other is IOException or UnauthorizedAccessException) {
        // What failed first is what the caller hears of.
      }

      throw new ModConfigException(
          ModConfigException.CodeWrite, $"Cannot write {rel}: {ex.Message}", ex);
    }
  }

  internal string PathOf(string rel) {
    if (rel.Length == 0 || rel.StartsWith('/') || rel.Contains('\\') || rel.Contains(':')
        || rel.Split('/').Any(segment => segment is "" or "." or "..")
        || !(rel is "config.json" or "config.toml"
            || rel.StartsWith("config/", StringComparison.Ordinal))
        || !(rel.EndsWith(".json", StringComparison.Ordinal)
            || rel.EndsWith(".toml", StringComparison.Ordinal))) {
      throw new ModConfigException(
          ModConfigException.CodePath,
          $"'{rel}' is not the path of a configuration file in the mod directory.");
    }

    return _fs.Path.Join(ModDirectory, rel);
  }

  private async Task<string> ReadText(
      string rel, string path, CancellationToken cancellationToken) {
    try {
      return _strictUtf8.GetString(await _fs.File.ReadAllBytesAsync(path, cancellationToken));
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
        or DecoderFallbackException) {
      throw new ModConfigException(
          ModConfigException.CodeRead, $"Cannot read {rel}: {ex.Message}", ex);
    }
  }

  internal static bool IsToml(string rel) => rel.EndsWith(".toml", StringComparison.Ordinal);

  private static Task<byte[]> NoFetch(string url, CancellationToken cancellationToken) =>
      throw new InvalidOperationException("Schemas at https URLs are not fetched.");

  /// A cache that keeps nothing.
  private sealed class NoCache : ICacheService {
    public Task Clean() => Task.CompletedTask;

    public Task<IFileInfo> GetOrCreateFile(string key, Func<IFileInfo, Task> factory) =>
        throw new NotSupportedException();

    public Task<IFileInfo?> TryGetFile(string key) => Task.FromResult<IFileInfo?>(null);

    public Task PutFile(string key, byte[] content) => Task.CompletedTask;
  }
}
