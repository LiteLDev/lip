// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.ModConfig (prot/lip-sdk.3.scd, "modconfig").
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

using Lip.Sdk.Host;

namespace Lip.Sdk.ModConfig;

/// <summary>
/// Operations of the module modconfig (prot/lip-sdk.3.scd, "modconfig"; prot/lip-tui.1.scd,
/// "Configuration", "Schemas").
/// </summary>
public static class ModConfig {
  /// <summary>
  /// Lists the configuration files of modDirectory as '/'-separated relative paths.
  /// </summary>
  public static IReadOnlyList<string> Files(string modDirectory) => throw null!;

  /// <summary>
  /// Reads a mod configuration file and loads its schema.
  /// </summary>
  public static Task<ReadResult> ReadAsync(
      SchemaSource source,
      string file,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Validates a change to a mod configuration file from before to after at JSON Pointer
  /// location.
  /// </summary>
  public static Task<CheckResult> CheckAsync(
      SchemaSource source,
      string file,
      Node before,
      Node after,
      string location,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Saves value to file atomically, preserving TOML comments where unchanged.
  /// </summary>
  public static Task SaveAsync(
      SchemaSource source,
      string file,
      Node value,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Creates a ConfigEditor for interactive edits on a previously read configuration file.
  /// </summary>
  public static ConfigEditor Edit(SchemaSource source, string file, ReadResult read) =>
      throw null!;
}

/// <summary>
/// Mod directory and host interfaces used to load and cache configuration schemas.
/// </summary>
public sealed record SchemaSource(string ModDirectory, HostServices Host);

/// <summary>
/// An order-preserving JSON/TOML value tree node: Type is "object", "array", "string", "number",
/// "boolean" or "null".
/// </summary>
public sealed record Node(
    string Type,
    string Text,
    bool Bool,
    IReadOnlyList<string> Keys,
    IReadOnlyList<Node> Children);

/// <summary>
/// Result of ModConfig.ReadAsync: Format is "json" or "toml".
/// </summary>
public sealed record ReadResult(
    string Format,
    Node Value,
    string? SchemaRef,
    string? SchemaError,
    Report? Report);

/// <summary>
/// Result of ModConfig.CheckAsync: Reason is null when the change is accepted.
/// </summary>
public sealed record CheckResult(string? Reason, Report? Report);

/// <summary>
/// Schema evaluation report keyed by JSON Pointer.
/// </summary>
public sealed record Report(
    IReadOnlyDictionary<string, string> Titles,
    IReadOnlyDictionary<string, string> Descriptions,
    IReadOnlyDictionary<string, IReadOnlyList<Issue>> Errors);

/// <summary>
/// One schema validation issue at a location.
/// </summary>
public sealed record Issue(string Key, string Message);

/// <summary>
/// Interactive editor over a mod configuration value (prot/lip-sdk.3.scd, "modconfig"). Invalid
/// edits throw LipException (ERR_MODCFG_VALUE).
/// </summary>
public sealed class ConfigEditor {
  internal ConfigEditor() => throw null!;

  public Node Value { get; }

  public Report? Report { get; }

  public void Set(string location, Node value) => throw null!;

  public void AddMember(string location, string key) => throw null!;

  public void AddElement(string location) => throw null!;

  public void Remove(string location) => throw null!;

  public bool IsReadOnly(string location) => throw null!;
}
