// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Modpack.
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

namespace Lip.Sdk.Modpack;

/// <summary>
/// What lip pkg export asks for (prot/lip-pkg.1.scd, "lip pkg export"): the package id, the
/// version and info.name of the modpack, null for their defaults, and whether to leave out the
/// worlds. As the meta of ModpackExport.Manifest and WriteAsync, null keeps those of the plan
/// and NoWorlds, GameBuildHint, Game and WorldsDirectory are not read.
///
/// GameBuildHint is the build of the game: "windows" or "linux" exports a server workspace, as
/// an entry of the side "server" that depends on github.com/LiteLDev/minecraft (#linux for linux),
/// with the worlds of its worlds/; "" exports a client instance, as an entry of the side
/// "client" that depends on github.com/LiteLDev/minecraft, with the worlds of WorldsDirectory
/// (the worlds directory of the game data of the instance; none when it is null). Null takes it
/// from the state file, which must then be that of a server with its game installed: "linux"
/// when the game is the Linux build and "windows" otherwise. Any other value fails planning
/// with FormatException. Game is the
/// version of the game, null for that of the game package of the state file. The installed
/// packages are read for the side of the export.
/// </summary>
public sealed record ModpackOptions(
    string? Id = null,
    string? Version = null,
    string? Name = null,
    bool NoWorlds = false,
    string? GameBuildHint = null,
    string? Game = null,
    string? WorldsDirectory = null);

/// <summary>
/// A pinned package: its identity and the version that the modpack depends on
/// (prot/lip-pkg.1.scd, "lip pkg export"). The game is pinned as
/// github.com/LiteLDev/minecraft[#linux] (prot/lip-package.7.scd, "Dependency kinds").
/// </summary>
public sealed record PinnedPackage(string Identity, string Version);

/// <summary>
/// A directory of the workspace written into the archive as a ZIP archive of its own: a pack or
/// a world. Path is workspace-relative without a trailing '/'; Files are relative to it.
/// </summary>
public sealed record ExportedDirectory(
    string Path,
    string ArchivePath,
    IReadOnlyList<string> Files);

/// <summary>
/// A file of the workspace, workspace-relative, and its path in the archive.
/// </summary>
public sealed record ExportedFile(string Path, string ArchivePath);

/// <summary>
/// An addon, an installed content package of the type mcaddon (prot/lip-pkg.1.scd, "What is
/// shared"), written into the archive as a ZIP archive of its own: its package id, the path of
/// that ZIP archive, and its packs, each with the directory it has in that ZIP archive as its
/// ArchivePath.
/// </summary>
public sealed record ExportedAddon(
    string Id,
    string ArchivePath,
    IReadOnlyList<ExportedDirectory> Packs);

/// <summary>
/// What an item of a modpack plan is (prot/lip-sdk.3.scd, "modpack").
/// </summary>
public enum ModpackItemKind {
  /// <summary>
  /// A mod folder that no remote package installed, written as an "mcmod" asset.
  /// </summary>
  Mod,
  /// <summary>
  /// A behavior pack that no remote package installed.
  /// </summary>
  BehaviorPack,
  /// <summary>
  /// A resource pack that no remote package installed.
  /// </summary>
  ResourcePack,
  /// <summary>
  /// A skin pack that no remote package installed.
  /// </summary>
  SkinPack,
  /// <summary>
  /// A world.
  /// </summary>
  World,
  /// <summary>
  /// A configuration file of a mod.
  /// </summary>
  Config,
  /// <summary>
  /// Another file, of a package installed from a local file or of a mod folder that holds no
  /// mod manifest.
  /// </summary>
  File
}

/// <summary>
/// One thing an export can share. Id identifies it in a selection, "&lt;kind&gt;:&lt;path&gt;"
/// with the kind in camel case (e.g. "world:worlds/Bedrock level"); Name is what to show (the
/// mod name, the pack or world folder, the file); Path is its workspace-relative path; Size the
/// bytes of its files; Owner, for the configuration of a mod that is an item, the id of that
/// item: leaving it out leaves the configuration out.
/// </summary>
public sealed record ModpackItem(
    string Id,
    ModpackItemKind Kind,
    string Name,
    string Path,
    long Size,
    string? Owner = null);

/// <summary>
/// The modpack archive of a workspace (prot/lip-pkg.1.scd, "lip pkg export"): what it shares,
/// and its package file.
/// </summary>
public sealed record ModpackPlan(
    string Id,
    string Version,
    IReadOnlyList<PinnedPackage> Pinned,
    IReadOnlyList<ExportedDirectory> Packs,
    IReadOnlyList<ExportedDirectory> Worlds,
    IReadOnlyList<string> BundledModDirectories,
    IReadOnlyList<ExportedFile> Files,
    IReadOnlyList<ExportedFile> Configs,
    string PackageFile) {
  /// <summary>
  /// The mods, each a bundled mod directory written as an "mcmod" asset; their configuration
  /// files are among Configs.
  /// </summary>
  public IReadOnlyList<ExportedDirectory> Mods { get; init; }

  /// <summary>
  /// The addons that have packs.
  /// </summary>
  public IReadOnlyList<ExportedAddon> Addons { get; init; }

  /// <summary>
  /// The info.name of the modpack.
  /// </summary>
  public string Name { get; init; }

  /// <summary>
  /// The platform of the exported entry, that of the workspace.
  /// </summary>
  public string Platform { get; init; }

  /// <summary>
  /// The side of the exported entry: "server" for a server workspace, "client" for a client
  /// instance (ModpackOptions.GameBuildHint).
  /// </summary>
  public string Side { get; init; }

  /// <summary>
  /// The build of the game (ModpackOptions.GameBuildHint): "windows", "linux" or "".
  /// </summary>
  public string GameBuildHint { get; init; }

  /// <summary>
  /// The directory whose worlds the export shares when it is not the workspace's worlds/ (a
  /// client instance); each world keeps the path worlds/&lt;name&gt;.
  /// </summary>
  public string? WorldsDirectory { get; init; }

  /// <summary>
  /// The version of the game dependency (prot/lip-package.7.scd, "Resolution"), the game
  /// version of the workspace as the range of the dependency github.com/LiteLDev/minecraft (#linux
  /// for the Linux server): its patch, or its release (prot/lip-pkg.1.scd, "lip pkg export");
  /// null when it is unknown.
  /// </summary>
  public string? Game { get; init; }

  /// <summary>
  /// What the export can share, each with the id that a selection names it by: the mods, packs,
  /// worlds, configuration files and other files, in this order. The pinned packages are no
  /// items: they are always dependencies of the modpack.
  /// </summary>
  public IReadOnlyList<ModpackItem> Items { get; init; }

  /// <summary>
  /// The default name of the archive: the last segment of the package id and the version.
  /// </summary>
  public string DefaultFileName => throw null!;

  /// <summary>
  /// How many files of a bundled mod directory the archive holds, its configuration files left
  /// out.
  /// </summary>
  public int FilesIn(string directory) => throw null!;
}

/// <summary>
/// Exports a workspace as a modpack archive (prot/lip-pkg.1.scd, "lip pkg export"). Every export
/// is a modpack ("@modpack") whose game dependency is github.com/LiteLDev/minecraft[#linux] at the
/// game version of the workspace (prot/lip-package.7.scd, "Dependency kinds").
/// </summary>
public static class ModpackExport {
  /// <summary>
  /// The prefix of the default package id.
  /// </summary>
  public const string DefaultIdPrefix = "modpack.local/";

  public const string DefaultVersion = "1.0.0";

  /// <summary>
  /// Plans the archive of the workspace root, whose state file is lockFile. Throws
  /// InvalidOperationException when the workspace cannot be exported, and FormatException when
  /// an option is not valid.
  /// </summary>
  public static ModpackPlan Plan(
      IFileSystem fs,
      string root,
      LockFile? lockFile,
      ModpackOptions options) => throw null!;

  /// <summary>
  /// The plan with only the items whose ids are not excluded: the configuration of a mod left
  /// out is left out too, and an addon none of whose packs is left is left out. The pinned
  /// packages and the game dependency always stay. Its package file is that of what is left.
  /// </summary>
  public static ModpackPlan Select(ModpackPlan plan, IReadOnlySet<string> excluded) => throw null!;

  /// <summary>
  /// The lip.toml of the export of the plan with the items whose ids are excluded left out
  /// (Select), with the package id, the version and info.name of meta, those that are null
  /// those of the plan. Throws FormatException when meta is not valid, and
  /// InvalidOperationException when the plan has no game version (ModpackPlan.Game).
  /// </summary>
  public static string Manifest(
      ModpackPlan plan,
      IReadOnlySet<string> excluded,
      ModpackOptions meta) => throw null!;

  /// <summary>
  /// Writes the archive of a plan to file, which must not exist, through a file named file
  /// followed by ".tmp", which is then renamed to it.
  /// </summary>
  public static Task WriteAsync(
      IFileSystem fs,
      string root,
      ModpackPlan plan,
      string file,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Writes the export of the plan as a ZIP archive to output: the items whose ids are excluded
  /// left out (Select), with the package id, the version and info.name of meta, those that are
  /// null those of the plan (Manifest). Throws as Manifest.
  /// </summary>
  public static Task WriteAsync(
      IFileSystem fs,
      string root,
      ModpackPlan plan,
      IReadOnlySet<string> excluded,
      ModpackOptions meta,
      Stream output,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// The default package id: modpack.local/ and the name of the workspace directory.
  /// </summary>
  public static string DefaultId(string directoryName) => throw null!;
}
