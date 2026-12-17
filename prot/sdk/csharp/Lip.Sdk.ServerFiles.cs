// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.ServerFiles (prot/lip-sdk.3.scd, "serverfiles").
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: every item of
// prot/lip-sdk.3.scd is declared here, and no public item outside it is part of the API
// (prot/lip-protocol.7.scd). What each operation does is defined by the pages of prot/ named in
// the doc comments.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task is asynchronous). A class none of whose constructors is part of the API lists an internal
// one, so that it gets no default one.

namespace Lip.Sdk.ServerFiles;

/// <summary>
/// Pure text operations on server.properties, allowlist.json and permissions.json
/// (prot/lip-sdk.3.scd, "serverfiles"; prot/lip-tui.1.scd, "Configuration").
/// </summary>
public static class ServerFiles {
  /// <summary>
  /// The typed properties of server.properties that the interface edits.
  /// </summary>
  public static IReadOnlyList<PropertyType> Properties { get; }

  /// <summary>
  /// Parses server.properties; serializing preserves every character outside changed values.
  /// </summary>
  public static ServerProperties ParseProperties(string text) => throw null!;

  /// <summary>
  /// Adds player to list ("allowlist" or "permissions") in JSON text and returns the updated
  /// JSON text.
  /// </summary>
  public static string AddPlayer(string text, string list, Player player) => throw null!;

  /// <summary>
  /// Removes player named name from list ("allowlist" or "permissions") in JSON text and returns
  /// the updated JSON text.
  /// </summary>
  public static string RemovePlayer(string text, string list, string name) => throw null!;
}

/// <summary>
/// Parsed server.properties document (prot/lip-sdk.3.scd, "serverfiles").
/// </summary>
public sealed class ServerProperties {
  internal ServerProperties() => throw null!;

  public string? Get(string key) => throw null!;

  public void Set(string key, string value) => throw null!;

  public string Serialize() => throw null!;
}

/// <summary>
/// Metadata for one typed server.properties key: Type is "string", "bool", "int" or "enum".
/// </summary>
public sealed record PropertyType(string Key, string Type, IReadOnlyList<string> Values);

/// <summary>
/// A player entry for allowlist.json or permissions.json.
/// </summary>
public sealed record Player(string Name, string? Xuid, string? Permission);
