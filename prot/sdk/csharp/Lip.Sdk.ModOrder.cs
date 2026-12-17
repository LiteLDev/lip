// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.ModOrder.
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

using Lip.Sdk.Mcmod;
using Lip.Sdk.PackageFile;
using System.IO.Abstractions;

namespace Lip.Sdk.ModOrder;

/// <summary>
/// The load order of the mods of an instance, kept in mods/.load_order.json
/// (prot/lip-modorder.5.scd).
///
/// A launcher writes the file before it starts the game (WriteAsync): a mod directory comes after
/// the mod directories of the packages that its package depends on, directly or through other
/// installed packages (as the state file records them); mod directories of packages that depend
/// on each other form one group; mod directories that do not depend on each other keep the
/// preferred order, the names the launcher keeps for the instance followed by the other
/// directories by name. A reader loads the mod directories in the order of the file (LoadAsync).
/// Earlier versions of LeviLauncher for Android kept a preferred order in other files of mods,
/// which LegacyPreferred reads.
/// </summary>
public static class ModLoadOrder {
  /// <summary>
  /// The load order file, relative to the directory mods.
  /// </summary>
  public const string FileName = ".load_order.json";

  /// <summary>
  /// The format_version written to the load order file.
  /// </summary>
  public const int FormatVersion = 1;

  /// <summary>
  /// The files in which earlier versions of LeviLauncher for Android kept the preferred order,
  /// in mods (prot/lip-modorder.5.scd, "Preferred order").
  /// </summary>
  public const string LegacyOrderFileName = "mods_load_order.json";

  public const string LegacyConfigFileName = "mods_config.json";

  public const string LegacyMigratedConfigFileName = "mods_config.json.migrated";

  /// <summary>
  /// The mod directories of an instance: the directories directly in modsDir whose names do not
  /// start with '.'; null when modsDir does not exist.
  /// </summary>
  public static IReadOnlyList<string>? Folders(IFileSystem fileSystem, string modsDir) => throw null!;

  /// <summary>
  /// The load order of the mod directories of instanceDir (prot/lip-modorder.5.scd, "Writing"),
  /// computed from them and its state file; preferred is the preferred order of names that the
  /// launcher keeps for the instance, null for none. Null when the instance has no directory
  /// mods.
  /// </summary>
  public static Task<IReadOnlyList<string>?> ComputeAsync(
      IFileSystem fileSystem,
      string instanceDir,
      IReadOnlyList<string>? preferred = null,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// The load order of the mod directories folders given the state file of the instance (null
  /// for none) and its preferred order (null for none), as prot/lip-modorder.5.scd, "Writing",
  /// computes it.
  /// </summary>
  public static IReadOnlyList<string> Order(
      IReadOnlyList<string> folders,
      LockFile? state,
      IReadOnlyList<string>? preferred) => throw null!;

  /// <summary>
  /// Computes the load order with the preferred order preferred (null for none) and writes it
  /// atomically to mods/.load_order.json of instanceDir, leaving the file alone when its content
  /// would not change. Writes nothing when the instance has no directory mods.
  /// </summary>
  public static Task WriteAsync(
      IFileSystem fileSystem,
      string instanceDir,
      IReadOnlyList<string>? preferred = null,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// The order in which a reader loads the mod directories of instanceDir (LoadOrder); null when
  /// it has no directory mods.
  /// </summary>
  public static Task<IReadOnlyList<string>?> LoadAsync(
      IFileSystem fileSystem,
      string instanceDir,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// The order in which a reader loads the mod directories folders given the text of the load
  /// order file, null when there is none (prot/lip-modorder.5.scd, "Reading").
  /// </summary>
  public static IReadOnlyList<string> LoadOrder(IReadOnlyList<string> folders, string? file) => throw null!;

  /// <summary>
  /// The preferred order that the earlier files of LeviLauncher for Android in modsDir give, by
  /// the first of them that exists (prot/lip-modorder.5.scd, "Preferred order"); empty when none
  /// gives one.
  /// </summary>
  public static IReadOnlyList<string> LegacyPreferred(IFileSystem fileSystem, string modsDir) => throw null!;

  /// <summary>
  /// LegacyPreferred over the texts of the files that exist, by name.
  /// </summary>
  public static IReadOnlyList<string> LegacyPreferred(
      IReadOnlyDictionary<string, string> files) => throw null!;
}
