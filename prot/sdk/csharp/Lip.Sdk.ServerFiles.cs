// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.ServerFiles.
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

using System.Text.Json.Nodes;

namespace Lip.Sdk.ServerFiles;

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
