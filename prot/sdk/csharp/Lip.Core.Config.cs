// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Core): namespace
// Lip.Core.Config.
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: the public types and
// members that carry out what the clients of the SDK need (the lip command-line program, and the
// capabilities that the launchers LeviLauncher and LeviLauncher-Android need of all SDKs of lip),
// with every public type that their signatures reach. A public type or member of Lip.Core that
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

using Json.Pointer;
using Json.Schema;
using Lip.Core.Json;
using Lip.Core.Mcmod.Editing;
using Lip.Core.Mcmod;
using Lip.Core.Services;
using System.Globalization;
using System.IO.Abstractions;
using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text;

namespace Lip.Core.Config;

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
  public SchemaReport Evaluate(JsonNode value) => throw null!;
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
public sealed record ModConfig(string ModName, string Identity, IReadOnlyList<string> Files);

/// <summary>
/// allowlist.json and permissions.json of the server (prot/lip-tui.1.scd, "Configuration"):
/// arrays of objects, read as [] when the file does not exist.
/// </summary>
public static class PlayerLists {
  public const string AllowlistFileName = "allowlist.json";

  public const string PermissionsFileName = "permissions.json";

  /// <summary>
  /// The permissions a player of permissions.json may have.
  /// </summary>
  public static readonly IReadOnlyList<string> Permissions;

  /// <summary>
  /// Reads one of the lists; null text is a file that does not exist. Throws JsonException when
  /// it is not an array.
  /// </summary>
  public static JsonArray Parse(string? text) => throw null!;

  /// <summary>
  /// Adds a player to the allowlist, as the server writes one.
  /// </summary>
  public static void Allow(JsonArray allowlist, string name, string xuid) => throw null!;

  /// <summary>
  /// Gives a player a permission: changes the entry with the xuid, or adds one.
  /// </summary>
  public static void SetPermission(
      JsonArray permissions,
      string xuid,
      string permission) => throw null!;

  /// <summary>
  /// The string member of an entry, "" when it has none.
  /// </summary>
  public static string Text(JsonNode? entry, string member) => throw null!;
}

/// <summary>
/// What a value of server.properties may be, as the comment of its property says.
/// </summary>
public enum PropertyKind {
  /// <summary>
  /// "true" or "false".
  /// </summary>
  Boolean,
  /// <summary>
  /// One of the choices.
  /// </summary>
  Choice,
  /// <summary>
  /// An integer, between Min and Max when they are given.
  /// </summary>
  Integer,
  /// <summary>
  /// Any text.
  /// </summary>
  Text
}

/// <summary>
/// The type of a property: its kind, its choices and its bounds.
/// </summary>
public sealed record PropertyType(
    PropertyKind Kind,
    IReadOnlyList<string> Choices,
    long? Min = null,
    long? Max = null) {
  public static readonly PropertyType Text;

  /// <summary>
  /// Why value is not a value of this type, or null when it is one.
  /// </summary>
  public string? Check(string value) => throw null!;
}

/// <summary>
/// What the validation of a value against a schema gives at each location, a JSON Pointer.
/// </summary>
public sealed class SchemaReport {
  // No public constructor.
  internal SchemaReport() => throw null!;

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
  public string? NewErrorAtOrBelow(SchemaReport before, string location) => throw null!;

  /// <summary>
  /// The JSON Pointer of a member of the value at a location, or of an element.
  /// </summary>
  public static string Child(string location, string member) => throw null!;

  public static string Child(string location, int index) => throw null!;
}

/// <summary>
/// server.properties, the file of the server's properties, edited by replacing the values of the
/// properties the user changed and nothing else (prot/lip-tui.1.scd, "Configuration").
/// </summary>
public sealed partial class ServerProperties {
  // No public constructor.
  internal ServerProperties() => throw null!;

  public const string FileName = "server.properties";

  public IReadOnlyList<ServerProperty> Properties => throw null!;

  public bool Changed => throw null!;

  public static ServerProperties Parse(string text) => throw null!;

  public ServerProperty? Find(string key) => throw null!;

  /// <summary>
  /// Sets the value of a property of this file; throws ArgumentException when it is not of its
  /// type.
  /// </summary>
  public void Set(ServerProperty property, string value) => throw null!;

  /// <summary>
  /// Gives a property back the value read, whatever its type.
  /// </summary>
  public static void Reset(ServerProperty property) => throw null!;

  /// <summary>
  /// The file with the values of the changed properties replaced, every other character kept.
  /// </summary>
  public string Serialize() => throw null!;
}

/// <summary>
/// A property of server.properties (prot/lip-tui.1.scd, "Configuration"): a line that does not
/// start with '#' and contains '='.
/// </summary>
public sealed class ServerProperty {
  // No public constructor.
  internal ServerProperty() => throw null!;

  public string Key { get; }

  /// <summary>
  /// The value, as the user changed it.
  /// </summary>
  public string Value { get => throw null!; }

  /// <summary>
  /// The value read.
  /// </summary>
  public string Original { get; }

  /// <summary>
  /// The lines of the comment that follows the property in the file, without their '#'.
  /// </summary>
  public IReadOnlyList<string> Comment { get; }

  /// <summary>
  /// The type that the "Allowed values:" line of the comment gives, Text without one.
  /// </summary>
  public PropertyType Type { get; }

  public bool Changed => throw null!;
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
