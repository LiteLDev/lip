// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.ModOrder (prot/lip-sdk.3.scd, "modorder").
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

namespace Lip.Sdk.ModOrder;

/// <summary>
/// Load order of mods of an instance (prot/lip-sdk.3.scd, "modorder"; prot/lip-modorder.5.scd).
/// </summary>
public static class ModOrder {
  /// <summary>
  /// Computes the mod load order for instance with optional preferred ordering
  /// (prot/lip-modorder.5.scd, "Writing").
  /// </summary>
  public static Task<IReadOnlyList<string>> ComputeAsync(
      string instance,
      IReadOnlyList<string>? preferred = null,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Computes and atomically writes mods/.load_order.json for instance
  /// (prot/lip-modorder.5.scd, "Writing").
  /// </summary>
  public static Task WriteAsync(
      string instance,
      IReadOnlyList<string>? preferred = null,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Reads the mod load order of instance (prot/lip-modorder.5.scd, "Reading").
  /// </summary>
  public static Task<IReadOnlyList<string>> LoadAsync(
      string instance,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Reads legacy preferred mod ordering from modsDirectory (prot/lip-modorder.5.scd,
  /// "Preferred order").
  /// </summary>
  public static IReadOnlyList<string> LegacyPreferred(string modsDirectory) => throw null!;
}
