// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.ModConfig.
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: the public types and
// members that carry out what the clients of the SDK need (the lip command-line program, and the
// capabilities that the launchers LeviLauncher and LeviLauncher-Android need of all SDKs of lip),
// with every public type that their signatures reach. A public type or member of Lip.Sdk that
// these files do not declare is not part of the API (prot/lip-protocol.7.scd). What the SDK does
// is defined by the other pages of prot/; the doc comments name them.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task or ValueTask is asynchronous). Of the attributes, only those that change how the API is
// called (nullability, [Flags], [Obsolete]) are kept. A type lists its public properties and
// fields, but of its methods and constructors only those that are part of the API; a class
// none of whose constructors is part of the API lists an internal one, so that it gets no
// default one.

using Lip.Sdk.Services;
using System.IO.Abstractions;
using System.Text.Json.Nodes;

namespace Lip.Sdk.ModConfig;

/// <summary>
/// The schema of a configuration file of a mod (prot/lip-tui.1.scd, "Schemas"): a JSON Schema
/// that the value of the file is validated against, and that gives its values titles and
/// descriptions.
/// </summary>
public sealed class ConfigSchema {
  // No public constructor.
  internal ConfigSchema() => throw null!;

  /// <summary>
  /// The schema reference, as the file writes it or as it is found next to it.
  /// </summary>
  public string Reference { get; }

  /// <summary>
  /// The schema reference that the file writes: for a JSON file, the string member $schema of
  /// its object; for a TOML file, the first "#:schema" line of the comments that start it, or
  /// else the string key $schema. Null when it writes none. FromMember says whether it is the
  /// member or key $schema.
  /// </summary>
  public static string? WrittenReference(
      string fileName,
      string text,
      JsonNode value,
      out bool fromMember) => throw null!;

  /// <summary>
  /// Validates a value: the titles, the descriptions and the errors at each location.
  /// </summary>
  public ConfigReport Evaluate(JsonNode value) => throw null!;
}

/// <summary>
/// A JSON configuration file (prot/lip-tui.1.scd, "Configuration"): read with comments and
/// trailing commas, written as a JSON file whose objects keep the order of their members.
/// </summary>
public static class JsonConfigFile {
  /// <summary>
  /// Reads the text of a JSON configuration file. Throws JsonException.
  /// </summary>
  public static JsonNode Parse(string text) => throw null!;

  /// <summary>
  /// A value that the user writes as JSON: null, a scalar, an object or an array; text that is
  /// not JSON is a string.
  /// </summary>
  public static JsonNode? ParseValue(string text) => throw null!;

  /// <summary>
  /// The text of the file that holds the value, indented by 4 spaces, ending with a line break.
  /// </summary>
  public static string Serialize(JsonNode node) => throw null!;

  /// <summary>
  /// Whether the member of an object is the top-level integer "version" that a mod keeps to
  /// itself, which the user does not edit.
  /// </summary>
  public static bool IsReadOnly(JsonNode? container, string? member) => throw null!;

  /// <summary>
  /// The text in which the user edits a scalar: a string as it is, anything else as JSON.
  /// </summary>
  public static string EditText(JsonNode? value) => throw null!;

  /// <summary>
  /// The value that text gives to a scalar that was current: a boolean, a number or null stays
  /// one and must be written as JSON; a string takes the text as it is. Null when the text is not
  /// such a value, with why in error.
  /// </summary>
  public static bool TryEdit(
      JsonNode? current,
      string text,
      out JsonNode? value,
      out string? error) => throw null!;
}

/// <summary>
/// An installed mod and its configuration files, paths relative to the workspace and
/// '/'-separated.
/// </summary>
public sealed record ModConfigFiles(string ModName, string Identity, IReadOnlyList<string> Files);

/// <summary>
/// One error of the validation of a value: Key is the keyword and the place in the schema that
/// gave it.
/// </summary>
public sealed record ConfigIssue(string Key, string Message);

/// <summary>
/// What the validation of a value against a schema gives at each location, a JSON Pointer (""
/// is the whole value).
/// </summary>
public sealed class ConfigReport {
  // No public constructor.
  internal ConfigReport() => throw null!;

  /// <summary>
  /// The report of a value that has no schema: no titles, descriptions or errors.
  /// </summary>
  public static ConfigReport Empty { get; }

  /// <summary>
  /// The title that the schema gives to the value at each location.
  /// </summary>
  public IReadOnlyDictionary<string, string> Titles => throw null!;

  /// <summary>
  /// The description that the schema gives to the value at each location.
  /// </summary>
  public IReadOnlyDictionary<string, string> Descriptions => throw null!;

  /// <summary>
  /// The errors at each location.
  /// </summary>
  public IReadOnlyDictionary<string, IReadOnlyList<ConfigIssue>> Errors => throw null!;

  /// <summary>
  /// The title that the schema gives to the value at a location, or null.
  /// </summary>
  public string? Title(string location) => throw null!;

  /// <summary>
  /// The description that the schema gives to the value at a location, or null.
  /// </summary>
  public string? Description(string location) => throw null!;

  /// <summary>
  /// The errors at a location, and below it.
  /// </summary>
  public IEnumerable<string> ErrorsAtOrBelow(string location) => throw null!;

  /// <summary>
  /// Whether the validation gives an error at a location or below it.
  /// </summary>
  public bool HasErrorAtOrBelow(string location) => throw null!;

  /// <summary>
  /// An error that this report gives at a location or below it, and before did not: why a
  /// change there is not taken. Null when there is none.
  /// </summary>
  public string? NewErrorAtOrBelow(ConfigReport before, string location) => throw null!;

  /// <summary>
  /// The JSON Pointer of a member of the value at a location, or of an element.
  /// </summary>
  public static string Child(string location, string member) => throw null!;

  public static string Child(string location, int index) => throw null!;
}

/// <summary>
/// A TOML configuration file of a mod (prot/lip-tui.1.scd, "Configuration"): read as a TOML
/// file, and saved by changing its text only where its value changed (TomlPatcher), or written
/// whole when that cannot be done.
/// </summary>
public sealed class TomlConfigFile {
  // No public constructor.
  internal TomlConfigFile() => throw null!;

  /// <summary>
  /// The value that the file holds, which the user changes.
  /// </summary>
  public JsonObject Value { get; }

  /// <summary>
  /// Reads the text of a TOML configuration file. Throws TomlFormatException.
  /// </summary>
  public static TomlConfigFile Parse(string text) => throw null!;

  /// <summary>
  /// The text of the file holding the changed value: the text read with only what changed
  /// changed, or, when that cannot be done, the value written whole. Throws ArgumentException
  /// when the value holds null, which TOML cannot hold.
  /// </summary>
  public string Serialize() => throw null!;

  /// <summary>
  /// The file now holds text, written by Serialize: what is saved next changes it.
  /// </summary>
  public void MarkSaved(string text) => throw null!;

  /// <summary>
  /// Whether a value can be held by a TOML file: it holds no null.
  /// </summary>
  public static bool CanHold(JsonNode? value) => throw null!;
}

/// <summary>
/// A failure of ModConfigService, with a stable code (Code) that an application maps to its own
/// texts.
/// </summary>
public sealed class ModConfigException : Exception {
  // No public constructor.
  internal ModConfigException() => throw null!;

  /// <summary>
  /// The path of the file is not a path of a configuration file in the mod directory.
  /// </summary>
  public const string CodePath = "ERR_MODCFG_PATH";

  /// <summary>
  /// The file cannot be read.
  /// </summary>
  public const string CodeRead = "ERR_MODCFG_READ";

  /// <summary>
  /// The file is not a JSON or TOML file.
  /// </summary>
  public const string CodeParse = "ERR_MODCFG_PARSE";

  /// <summary>
  /// The value cannot be held by the file, such as a null by a TOML file.
  /// </summary>
  public const string CodeValue = "ERR_MODCFG_VALUE";

  /// <summary>
  /// The file cannot be written.
  /// </summary>
  public const string CodeWrite = "ERR_MODCFG_WRITE";

  /// <summary>
  /// One of the codes above.
  /// </summary>
  public string Code { get; }
}

/// <summary>
/// A configuration file as an editor shows it: its format ("json" or "toml"), its value, its
/// schema reference (null without a schema) and whether that is the member or the key $schema
/// (SchemaMember), why its schema is not used (SchemaError, null when it is or there is none),
/// and the validation of its value (Report).
/// </summary>
public sealed record ModConfigReadResult(
    string Format,
    JsonNode Value,
    string? SchemaRef,
    bool SchemaMember,
    string? SchemaError,
    ConfigReport Report);

/// <summary>
/// The result of a change of the value of a file: why it is not taken, in English (Reason, null
/// when it is), whether that is because TOML holds no null (Null), and the validation of the
/// changed value (Report).
/// </summary>
public sealed record ModConfigCheckResult(string? Reason, bool Null, ConfigReport Report);

/// <summary>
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
/// </summary>
public sealed class ModConfigService(
    IFileSystem fileSystem,
    string modDirectory,
    Func<string, CancellationToken, Task<byte[]>>? fetch = null,
    ICacheService? cache = null) {
  /// <summary>
  /// The mod directory.
  /// </summary>
  public string ModDirectory { get; }

  /// <summary>
  /// The configuration files of a mod directory, '/'-separated relative to it, in ordinal order:
  /// the .json and .toml files below config/ at any depth, and config.json and config.toml
  /// directly in it.
  /// </summary>
  public static IReadOnlyList<string> Files(IFileSystem fileSystem, string modDirectory) => throw null!;

  /// <summary>
  /// Reads a configuration file of the mod, at a '/'-separated path relative to the mod
  /// directory, and loads its schema. A schema that cannot be used does not fail it: the file is
  /// edited as without one, and SchemaError says why. Throws ModConfigException.
  /// </summary>
  public Task<ModConfigReadResult> ReadAsync(
      string rel,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Checks a change of the value of a file, from before to after, whose location is the JSON
  /// Pointer of the value that changed (of the array or the object, for a value added to it or
  /// removed from it). The change is not taken when, with it, the validation gives an error at
  /// the location or below it that it does not give without it. Throws ModConfigException.
  /// </summary>
  public Task<ModConfigCheckResult> CheckAsync(
      string rel,
      JsonNode before,
      JsonNode after,
      string location,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Writes the value of a configuration file atomically (prot/lip-protocol.7.scd, "Files"). A
  /// JSON file is written as a JSON file, which holds no comments. A TOML file keeps its
  /// comments, and changes only where the value differs. Throws ModConfigException.
  /// </summary>
  public Task SaveAsync(
      string rel,
      JsonNode value,
      CancellationToken cancellationToken = default) => throw null!;
}

/// <summary>
/// Why an edit of ConfigEditor is not taken.
/// </summary>
public enum ConfigEditProblem {
  /// <summary>
  /// The place is not to be edited (ConfigEditor.IsReadOnly).
  /// </summary>
  ReadOnly,
  /// <summary>
  /// A TOML file holds no null.
  /// </summary>
  TomlNull,
  /// <summary>
  /// The object has a member of the name already.
  /// </summary>
  Exists,
  /// <summary>
  /// A member needs a name.
  /// </summary>
  EmptyName,
  /// <summary>
  /// With the edit, the validation against the schema gives a new error (Reason).
  /// </summary>
  Schema,
  /// <summary>
  /// There is no value at the place, or it is not an object or an array as the edit needs.
  /// </summary>
  Failed
}

/// <summary>
/// What became of an edit: whether it was taken, and if not, why: Problem, with Reason the
/// error of the schema in English for Schema, and Name the member that exists for Exists.
/// </summary>
public sealed record ConfigEditOutcome(
    bool Taken,
    ConfigEditProblem? Problem = null,
    string? Reason = null,
    string? Name = null);

/// <summary>
/// Edits the value of a configuration file that ModConfigService read: each edit is checked as
/// ModConfigService.CheckAsync checks a change, and taken only when it passes. A place is the
/// list of the members and the element indices from the value of the file down to a value; the
/// empty place is the value of the file.
/// </summary>
public sealed class ConfigEditor {
  /// <summary>
  /// For a file that service read at rel.
  /// </summary>
  public ConfigEditor(
      ModConfigService service,
      string rel,
      ModConfigReadResult read) => throw null!;

  /// <summary>
  /// The value of the file, as edited.
  /// </summary>
  public JsonNode Root { get; }

  /// <summary>
  /// The validation of the value as edited.
  /// </summary>
  public ConfigReport Report { get; }

  /// <summary>
  /// Whether the value was edited since it was read or saved.
  /// </summary>
  public bool IsDirty { get; }

  /// <summary>
  /// Whether the file is a TOML file.
  /// </summary>
  public bool IsToml => throw null!;

  /// <summary>
  /// The JSON Pointer of a place.
  /// </summary>
  public static string Pointer(IReadOnlyList<string> path) => throw null!;

  /// <summary>
  /// The value at a place, or null when there is none (or it is a JSON null).
  /// </summary>
  public JsonNode? Get(IReadOnlyList<string> path) => throw null!;

  /// <summary>
  /// Whether the value at a place is not to be edited: the member or key $schema of the file
  /// when it says where its schema is, or the top-level integer "version" of a JSON file that a
  /// mod keeps to itself.
  /// </summary>
  public bool IsReadOnly(IReadOnlyList<string> path) => throw null!;

  /// <summary>
  /// Changes the value at a place; the root is the empty place.
  /// </summary>
  public ConfigEditOutcome Set(IReadOnlyList<string> path, JsonNode? value) => throw null!;

  /// <summary>
  /// Adds a member to the object at a place.
  /// </summary>
  public ConfigEditOutcome AddMember(
      IReadOnlyList<string> objectPath,
      string name,
      JsonNode? value) => throw null!;

  /// <summary>
  /// Adds an element at the end of the array at a place.
  /// </summary>
  public ConfigEditOutcome AddElement(IReadOnlyList<string> arrayPath, JsonNode? value) => throw null!;

  /// <summary>
  /// Removes the member or the element at a place.
  /// </summary>
  public ConfigEditOutcome Remove(IReadOnlyList<string> path) => throw null!;

  /// <summary>
  /// Writes the file (ModConfigService.SaveAsync). Throws ModConfigException.
  /// </summary>
  public Task SaveAsync(CancellationToken cancellationToken = default) => throw null!;
}
