using System.IO.Abstractions;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Lip.Sdk.Ids;
using Lip.Sdk.Json;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Install;
using Lip.Sdk.ModConfig;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Versions;
using Semver;

namespace Lip.Sdk.Modpack;

/// What lip pkg export asks for (prot/lip-pkg.1.scd, "lip pkg export"): the package id, the
/// version and info.name of the modpack, null for their defaults, and whether to leave out the
/// worlds.
///
/// GameBuildHint is the build of the game: "windows" or "linux" exports a server workspace, as
/// an entry of the side "server" that depends on github.com/LiteLDev/minecraft (#linux for linux),
/// with the worlds of its worlds/; "" exports a client instance, as an entry of the side
/// "client" that depends on github.com/LiteLDev/minecraft, with the worlds of WorldsDirectory
/// (the worlds directory of the game data of the instance; none when it is null). Null takes it
/// from the state file, which must then be that of a server with its game installed: "linux"
/// when the game is the Linux build and "windows" otherwise. Any other value is not valid. Game
/// is the version of the game, null for that of the game package of the state file. The
/// installed packages are read for the side of the export.
internal sealed record ModpackOptions(
    string? Id = null,
    string? Version = null,
    string? Name = null,
    bool NoWorlds = false,
    string? GameBuildHint = null,
    string? Game = null,
    string? WorldsDirectory = null,
    string? BehaviorPacksDirectory = null,
    string? ResourcePacksDirectory = null,
    string? SkinPacksDirectory = null);

/// A pinned package: its identity and the version that the modpack depends on.
internal sealed record PinnedPackage(string Identity, string Version);

/// A directory of the workspace written into the archive as a ZIP archive of its own: a pack or
/// a world. Path is workspace-relative without a trailing '/'; Files are relative to it.
internal sealed record ExportedDirectory(
    string Path, string ArchivePath, IReadOnlyList<string> Files);

/// A file of the workspace, workspace-relative, and its path in the archive.
internal sealed record ExportedFile(string Path, string ArchivePath);

/// An addon, an installed content package of the type mcaddon (prot/lip-pkg.1.scd, "What is
/// shared"), written into the archive as a ZIP archive of its own: its package id, the path of
/// that ZIP archive, and its packs, each with the directory it has in that ZIP archive as its
/// ArchivePath.
internal sealed record ExportedAddon(
    string Id, string ArchivePath, IReadOnlyList<ExportedDirectory> Packs);

/// The modpack archive of a workspace (prot/lip-pkg.1.scd, "lip pkg export"): what it shares,
/// and its package file.
internal sealed record InternalModpackPlan(
    string Id,
    string Version,
    IReadOnlyList<PinnedPackage> Pinned,
    IReadOnlyList<ExportedDirectory> Packs,
    IReadOnlyList<ExportedDirectory> Worlds,
    IReadOnlyList<string> BundledModDirectories,
    IReadOnlyList<ExportedFile> Files,
    IReadOnlyList<ExportedFile> Configs,
    string PackageFile) {
  /// The mods, each a bundled mod directory written as an "mcmod" asset; their configuration
  /// files are among Configs.
  public IReadOnlyList<ExportedDirectory> Mods { get; init; } = [];

  /// The addons that have packs.
  public IReadOnlyList<ExportedAddon> Addons { get; init; } = [];

  /// The info.name of the modpack.
  public string Name { get; init; } = "";

  /// The platform of the exported entry, that of the workspace.
  public string Platform { get; init; } = "";

  /// The side of the exported entry: "server" for a server workspace, "client" for a client
  /// instance (ModpackOptions.GameBuildHint).
  public string Side { get; init; } = "server";

  /// The build of the game (ModpackOptions.GameBuildHint): "windows", "linux" or "".
  public string GameBuildHint { get; init; } = "windows";

  /// The directory whose worlds the export shares when it is not the workspace's worlds/ (a
  /// client instance); each world keeps the path worlds/&lt;name&gt;.
  public string? WorldsDirectory { get; init; }

  /// Optional custom pack directories for client instances.
  public string? BehaviorPacksDirectory { get; init; }

  public string? ResourcePacksDirectory { get; init; }

  public string? SkinPacksDirectory { get; init; }

  /// The version of the game dependency (prot/lip-package.7.scd, "Resolution"), the game
  /// version of the workspace as the range of the dependency github.com/LiteLDev/minecraft (#linux
  /// for the Linux server): its patch, or its release (prot/lip-pkg.1.scd, "lip pkg export");
  /// null when it is unknown.
  public string? Game { get; init; }

  /// What the export can share, each with the id that a selection names it by: the mods, packs,
  /// worlds, configuration files and other files, in this order. The pinned packages are no
  /// items: they are always dependencies of the modpack.
  public IReadOnlyList<InternalModpackItem> Items { get; init; } = [];

  /// The default name of the archive: the last segment of the package id and the version.
  public string DefaultFileName =>
      $"{Id[(Id.LastIndexOf('/') + 1)..]}-{Version}{GameDependency.ModpackExtension}";

  /// How many files of a bundled mod directory the archive holds, its configuration files left
  /// out.
  public int FilesIn(string directory) =>
      Mods.FirstOrDefault(m => m.Path == directory)?.Files.Count
      ?? Files.Count(f => f.Path.StartsWith(directory + "/", StringComparison.Ordinal));
}

/// What an item of a modpack plan is (prot/lip-sdk.3.scd, "modpack").
internal enum ModpackItemKind {
  /// A mod folder that no remote package installed, written as an "mcmod" asset.
  Mod,

  /// A behavior pack that no remote package installed.
  BehaviorPack,

  /// A resource pack that no remote package installed.
  ResourcePack,

  /// A skin pack that no remote package installed.
  SkinPack,

  /// A world.
  World,

  /// A configuration file of a mod.
  Config,

  /// Another file, of a package installed from a local file or of a mod folder that holds no
  /// mod manifest.
  File,
}

/// One thing an export can share. Id identifies it in a selection, "&lt;kind&gt;:&lt;path&gt;"
/// (e.g. "world:worlds/Bedrock level"); Name is what to show (the mod name, the pack or world
/// folder, the file); Path is its workspace-relative path; Size the bytes of its files; Owner,
/// for the configuration of a mod that is an item, the id of that item: leaving it out leaves
/// the configuration out.
internal sealed record InternalModpackItem(
    string Id, ModpackItemKind Kind, string Name, string Path, long Size, string? Owner = null);

/// Exports a workspace as a modpack archive (prot/lip-pkg.1.scd, "lip pkg export").
internal static class ModpackExport {
  /// The prefix of the default package id.
  public const string DefaultIdPrefix = "modpack.local/";
  public const string DefaultVersion = "1.0.0";

  private const string _modsDirectory = "content/mcmod/";
  private const string _packsDirectory = "content/mcpack/";
  private const string _addonsDirectory = "content/mcaddon/";
  private const string _worldsDirectory = "content/mcworld/";
  private const string _filesDirectory = "files/";
  // The configuration files of the mods, at config/mcmod/<m>/<path> for mods/<m>/<path>, as
  // LeviLauncher and LeviLauncher for Android export them (prot/lip-pkg.1.scd).
  private const string _configDirectory = "config/mcmod/";
  private const string _levelDat = "level.dat";

  /// Plans the archive of the workspace root, whose state file is lockFile. Throws
  /// InvalidOperationException when the workspace cannot be exported, and FormatException when
  /// an option is not valid.
  public static InternalModpackPlan Plan(
      IFileSystem fs, string root, LockFile? lockFile, ModpackOptions options) {
    string directoryName = fs.Path.GetFileName(
        fs.Path.TrimEndingDirectorySeparator(fs.Path.GetFullPath(root)));
    string id = CheckId(options.Id ?? DefaultId(directoryName));
    string version = CheckVersion(options.Version ?? DefaultVersion);

    string name = options.Name ?? directoryName;
    if (fs.File.Exists(new LockStore(fs).GetJournalPath(root))) {
      throw new InvalidOperationException(
          "An operation on this workspace was interrupted, so its files may be half changed."
          + " Recover the workspace first, then export again.");
    }

    LockedPackage? gamePackage = lockFile?.Packages.FirstOrDefault(p => IsGame(p.Id));
    // Without a hint, as lip pkg export does, the workspace is that of a server
    // (prot/lip-pkg.1.scd, "lip pkg export").
    if (options.GameBuildHint is null && lockFile?.Side != McmodSide.Server.ToSpecString()) {
      gamePackage = null;
    }

    // The game recorded in the state file, when the workspace has one: its build hint and its
    // build, whose patch is its game version (prot/lip-package.7.scd, "Game versions").
    LockedGame? recorded = gamePackage is null ? null : lockFile?.Game;
    string hint = options.GameBuildHint
        ?? (recorded?.BuildHint == VirtualGame.LinuxBuild || gamePackage?.Variant == "linux"
            ? "linux"
            : "windows");
    if (hint is not ("" or "windows" or "linux")) {
      throw new FormatException(
          $"'{hint}' is not a build of the game: write \"windows\" or \"linux\" for a server,"
          + " or \"\" for a client.");
    }

    string? game = options.GameBuildHint is null && gamePackage is null
        ? null
        : options.Game
            ?? (recorded?.Build is { } build ? VirtualGame.VersionOf(build)?.ToString() : null)
            ?? gamePackage?.Version;
    if (lockFile is null || game is null) {
      throw new InvalidOperationException(
          "This workspace has no recorded game, so a modpack of it cannot name the game to set up.");
    }

    McmodSide side = hint == "" ? McmodSide.Client : McmodSide.Server;
    LipEnvironment environment = new(side, lockFile.Platform);
    List<LockedPackage> remote = [];
    List<LockedPackage> bundled = [];
    foreach (LockedPackage package in lockFile.Packages) {
      (IsRemote(package) ? remote : bundled).Add(package);
    }

    // The directories, two segments deep, below which a remote package owns a file.
    HashSet<string> remoteDirectories = new(StringComparer.OrdinalIgnoreCase);
    foreach (string file in remote.SelectMany(p => p.Files)) {
      string[] segments = file.Split('/');
      if (segments.Length > 2) {
        remoteDirectories.Add($"{segments[0]}/{segments[1]}");
      }
    }

    List<PinnedPackage> pinned = [
      // The game dependency: github.com/LiteLDev/minecraft, #linux for the Linux build, with the
      // patch of the game as the range, or its release (prot/lip-pkg.1.scd, "lip pkg export").
      new(DependencyKinds.GameKey(hint == "linux" ? "linux" : ""), GameRange(game)),
      .. Pinned(remote, bundled, environment),
    ];
    List<ExportedDirectory> taken = Packs(
        fs, root, remoteDirectories,
        options.BehaviorPacksDirectory, options.ResourcePacksDirectory, options.SkinPacksDirectory);
    List<ExportedAddon> addons = Addons(bundled, taken);
    List<ExportedDirectory> packs = [
      .. taken.Where(p => !addons.Any(a => a.Packs.Any(q => q.Path == p.Path))),
    ];
    string? worldsDirectory = options.WorldsDirectory;
    List<ExportedDirectory> worlds = options.NoWorlds || (hint == "" && worldsDirectory is null)
        ? []
        : Worlds(fs, worldsDirectory ?? Full(fs, root, BedrockContent.WorldsDirectory));

    // The mod directories and their configuration files: a mod is written as an "mcmod" asset,
    // any other bundled mod directory as bundled files.
    List<string> bundledMods = [];
    List<ExportedDirectory> mods = [];
    List<ExportedFile> files = [];
    SortedSet<string> configs = new(StringComparer.Ordinal);
    foreach (string mod in Subdirectories(fs, root, WorkspaceLayout.ModsDirectory)) {
      string directory = $"{WorkspaceLayout.ModsDirectory}/{mod}";
      IReadOnlyList<string> modConfigs = ModConfigs.Files(fs, root, mod);
      configs.UnionWith(modConfigs);
      if (remoteDirectories.Contains(directory)) {
        continue;
      }

      bundledMods.Add(directory);
      List<string> below = [
        .. FilesBelow(fs, root, directory).Where(f => !modConfigs.Contains($"{directory}/{f}")),
      ];
      if (ModName(fs, root, directory) is string modName) {
        if (mods.FirstOrDefault(m => PackageNames.AreEqual(
            m.ArchivePath, $"{_modsDirectory}{modName}.mcmod")) is { } other) {
          throw new InvalidOperationException(
              $"The mod folders {other.Path} and {directory} hold mods of the same mod name"
              + $" '{modName}', which a modpack holds once. Remove one of them, then export"
              + " again.");
        }

        mods.Add(new ExportedDirectory(directory, $"{_modsDirectory}{modName}.mcmod", below));
        continue;
      }

      files.AddRange(below
          .Select(f => $"{directory}/{f}")
          .Select(f => new ExportedFile(f, _filesDirectory + f)));
    }

    mods.Sort((a, b) => string.CompareOrdinal(a.ArchivePath, b.ArchivePath));

    // The files of the bundled packages but the content packages, whose content is written as
    // assets (prot/lip-pkg.1.scd, "What is shared").
    string[] exported = [
      .. taken.Concat(worldsDirectory is null ? worlds : []).Concat(mods)
          .Select(d => d.Path + "/"),
      ".lip/",
    ];
    HashSet<string> seen = new(files.Select(f => f.Path), StringComparer.Ordinal);
    foreach (string file in bundled.Where(p => !InternalPackages.IsContent(p.Id))
        .SelectMany(p => p.Files)) {
      if (configs.Contains(file)
          || exported.Any(d => file.StartsWith(d, StringComparison.OrdinalIgnoreCase))
          || !fs.File.Exists(Full(fs, root, file)) || !seen.Add(file)) {
        continue;
      }

      files.Add(new ExportedFile(file, _filesDirectory + file));
    }

    files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
    List<ExportedFile> configFiles = [
      .. configs.Select(f => new ExportedFile(
          f, _configDirectory + f[(WorkspaceLayout.ModsDirectory.Length + 1)..])),
    ];
    foreach (string path in files.Concat(configFiles).Select(f => f.Path)
        .Concat(taken.Concat(worlds).Concat(mods)
            .SelectMany(d => d.Files.Select(f => $"{d.Path}/{f}")))) {
      if (path.Contains('\\')) {
        throw new InvalidOperationException(
            $"The file '{path}' has '\\' in its name, which a ZIP archive cannot hold. Rename"
            + " it, then export again.");
      }
    }

    InternalModpackPlan plan = new(
        id, version, pinned, packs, worlds, bundledMods, files, configFiles, "") {
      Mods = mods,
      Addons = addons,
      Name = name,
      Platform = environment.Platform,
      Side = side.ToSpecString(),
      GameBuildHint = hint,
      WorldsDirectory = worldsDirectory,
      BehaviorPacksDirectory = options.BehaviorPacksDirectory,
      ResourcePacksDirectory = options.ResourcePacksDirectory,
      SkinPacksDirectory = options.SkinPacksDirectory,
      Game = GameRange(game),
    };
    plan = plan with { Items = Items(fs, root, plan) };
    return plan with { PackageFile = Render(plan) };
  }

  /// The items of a plan (InternalModpackPlan.Items).
  private static List<InternalModpackItem> Items(IFileSystem fs, string root, InternalModpackPlan plan) {
    long Size(string directory, IEnumerable<string> files) =>
        files.Sum(f => SizeOf(fs, root, $"{directory}/{f}"));
    List<InternalModpackItem> items = [];
    foreach (ExportedDirectory mod in plan.Mods) {
      string name = mod.ArchivePath[_modsDirectory.Length..^".mcmod".Length];
      items.Add(new InternalModpackItem(
          ItemId(ModpackItemKind.Mod, mod.Path), ModpackItemKind.Mod, name, mod.Path,
          Size(mod.Path, mod.Files)));
    }

    foreach (ExportedDirectory pack in plan.Packs.Concat(plan.Addons.SelectMany(a => a.Packs))
        .OrderBy(p => p.Path, StringComparer.Ordinal)) {
      ModpackItemKind kind = PackKind(pack.Path);
      items.Add(new InternalModpackItem(
          ItemId(kind, pack.Path), kind, pack.Path[(pack.Path.IndexOf('/') + 1)..], pack.Path,
          pack.Files.Sum(f => SizeOfFile(fs, FileOf(fs, root, plan, pack, f)))));
    }

    foreach (ExportedDirectory world in plan.Worlds) {
      items.Add(new InternalModpackItem(
          ItemId(ModpackItemKind.World, world.Path), ModpackItemKind.World,
          world.Path[(world.Path.IndexOf('/') + 1)..], world.Path,
          world.Files.Sum(f => SizeOfFile(fs, FileOf(fs, root, plan, world, f)))));
    }

    foreach (ExportedFile config in plan.Configs) {
      string[] segments = config.Path.Split('/');
      string modItem = ItemId(ModpackItemKind.Mod, $"{segments[0]}/{segments[1]}");
      items.Add(new InternalModpackItem(
          ItemId(ModpackItemKind.Config, config.Path), ModpackItemKind.Config, config.Path,
          config.Path, SizeOf(fs, root, config.Path),
          items.Any(i => i.Id == modItem) ? modItem : null));
    }

    foreach (ExportedFile file in plan.Files) {
      items.Add(new InternalModpackItem(
          ItemId(ModpackItemKind.File, file.Path), ModpackItemKind.File, file.Path, file.Path,
          SizeOf(fs, root, file.Path)));
    }

    return items;
  }

  /// The id of an item: "&lt;kind&gt;:&lt;path&gt;", the kind in camel case.
  private static string ItemId(ModpackItemKind kind, string path) => kind switch {
    ModpackItemKind.Mod => "mod",
    ModpackItemKind.BehaviorPack => "behaviorPack",
    ModpackItemKind.ResourcePack => "resourcePack",
    ModpackItemKind.SkinPack => "skinPack",
    ModpackItemKind.World => "world",
    ModpackItemKind.Config => "config",
    _ => "file",
  } + ":" + path;

  private static ModpackItemKind PackKind(string path) =>
      path.StartsWith(BedrockContent.ResourcePacksDirectory + "/", StringComparison.Ordinal)
          ? ModpackItemKind.ResourcePack
          : path.StartsWith("skin_packs/", StringComparison.Ordinal)
              ? ModpackItemKind.SkinPack
              : ModpackItemKind.BehaviorPack;

  private static long SizeOf(IFileSystem fs, string root, string path) =>
      SizeOfFile(fs, Full(fs, root, path));

  /// The size of a file by its full path; 0 when it has none to tell.
  private static long SizeOfFile(IFileSystem fs, string full) {
    try {
      IFileInfo info = fs.FileInfo.New(full);
      return info.Exists ? info.Length : 0;
    }
    catch (Exception ex)
        when (ex is IOException or UnauthorizedAccessException or ArgumentException) {
      // A path that the file system cannot name (characters that Windows does not allow) has no
      // size to tell.
      return 0;
    }
  }

  /// The plan with only the items whose ids are not excluded: the configuration of a mod left
  /// out is left out too, and an addon none of whose packs is left is left out. The pinned
  /// packages and the game dependency always stay. Its package file is that of what is left.
  public static InternalModpackPlan Select(InternalModpackPlan plan, IReadOnlySet<string> excluded) {
    if (excluded.Count == 0) {
      return plan;
    }

    HashSet<string> left = new(
        plan.Items
            .Where(i => !excluded.Contains(i.Id)
                && (i.Owner is null || !excluded.Contains(i.Owner)))
            .Select(i => i.Path),
        StringComparer.Ordinal);
    bool Kept(string path) => left.Contains(path);
    List<ExportedDirectory> mods = [.. plan.Mods.Where(m => Kept(m.Path))];
    List<ExportedFile> files = [.. plan.Files.Where(f => Kept(f.Path))];
    List<PinnedPackage> pinned = [
      .. plan.Pinned.Where(p => {
        string id = p.Identity.Split('#')[0];
        if (IsGame(id) || GameSetup.IsLoaderRepository(id)) {
          return true;
        }

        return !excluded.Contains("dependency:" + p.Identity);
      }),
    ];
    InternalModpackPlan selected = plan with {
      Pinned = pinned,
      Packs = [.. plan.Packs.Where(p => Kept(p.Path))],
      Worlds = [.. plan.Worlds.Where(w => Kept(w.Path))],
      Files = files,
      Configs = [.. plan.Configs.Where(c => Kept(c.Path))],
      Mods = mods,
      BundledModDirectories = [
        .. plan.BundledModDirectories.Where(d => mods.Any(m => m.Path == d)
            || files.Any(f => f.Path.StartsWith(d + "/", StringComparison.Ordinal))),
      ],
      Addons = [
        .. plan.Addons
            .Select(a => a with { Packs = [.. a.Packs.Where(p => Kept(p.Path))] })
            .Where(a => a.Packs.Count > 0),
      ],
      Items = [.. plan.Items.Where(i => Kept(i.Path))],
    };
    return selected with { PackageFile = Render(selected) };
  }

  /// The lip.toml of the export of the plan with the items whose ids are excluded left out
  /// (Select), with the package id, the version and info.name of meta, those that are null
  /// those of the plan. Throws FormatException when meta is not valid, and
  /// InvalidOperationException when the plan has no game version (InternalModpackPlan.Game).
  public static string Manifest(
      InternalModpackPlan plan, IReadOnlySet<string> excluded, ModpackOptions meta) =>
      Render(WithMeta(Select(plan, excluded), meta));

  /// The plan with the package id, the version and info.name of meta, those that are null those
  /// of the plan. Throws as Manifest.
  private static InternalModpackPlan WithMeta(InternalModpackPlan plan, ModpackOptions meta) {
    if (plan.Game is null) {
      throw new InvalidOperationException(
          "The game version of this workspace is unknown, so a modpack of it cannot name the game"
          + " to set up.");
    }

    InternalModpackPlan named = plan with {
      Id = meta.Id is null ? plan.Id : CheckId(meta.Id),
      Version = meta.Version is null ? plan.Version : CheckVersion(meta.Version),
      Name = meta.Name ?? plan.Name,
    };
    return named with { PackageFile = Render(named) };
  }

  private static string CheckId(string id) =>
      Golang.Module.CheckPath(id) is Exception idError
          ? throw new FormatException($"'{id}' is not a valid package id: {idError.Message}")
          : id;

  private static string CheckVersion(string version) =>
      SemVersion.TryParse(version, SemVersionStyles.Strict, out _)
          ? version
          : throw new FormatException(
              $"'{version}' is not a version: write a SemVer version such as 1.0.0.");

  private static string Render(InternalModpackPlan plan) =>
      PackageFile(
          plan.Id, plan.Version, plan.Name, plan.Side, plan.Platform, plan.Pinned, plan.Mods,
          plan.Packs, plan.Addons, plan.Worlds, plan.Files, plan.Configs);

  /// The mod name of the mod manifest of a mod directory (prot/lip-package.7.scd, "Content
  /// packages"), or null when it has none.
  private static string? ModName(IFileSystem fs, string root, string directory) {
    string manifest = Full(fs, root, $"{directory}/{PackageFormat.ModManifestFileName}");
    try {
      if (!fs.File.Exists(manifest)) {
        return null;
      }

      using System.Text.Json.JsonDocument json = PackageFileParser.ParseJson(
          fs.File.ReadAllBytes(manifest), PackageFormat.ModManifestFileName);
      return ModManifest.ReadName(json.RootElement, out _);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
        or PackageFormatException) {
      return null;
    }
  }

  /// The addons (prot/lip-pkg.1.scd, "What is shared"): the installed content packages of the
  /// type mcaddon that own a file below one of the pack directories taken, in ordinal order of
  /// their keys, each with those pack directories, in the order taken.
  private static List<ExportedAddon> Addons(
      List<LockedPackage> bundled, List<ExportedDirectory> taken) {
    List<ExportedAddon> addons = [];
    foreach (LockedPackage package in bundled
        .Where(p => InternalPackages.ContentType(p.Id) == AssetType.Mcaddon)) {
      List<ExportedDirectory> packs = [
        .. taken
            .Where(d => !addons.Any(a => a.Packs.Any(p => p.Path == d.Path))
                && package.Files.Any(
                    f => f.StartsWith(d.Path + "/", StringComparison.OrdinalIgnoreCase)))
            .Select(d => d with {
              ArchivePath = d.ArchivePath[_packsDirectory.Length..^".mcpack".Length] + "/",
            }),
      ];
      if (packs.Count > 0) {
        string key = package.Id[(package.Id.LastIndexOf('/') + 1)..];
        addons.Add(new ExportedAddon(package.Id, $"{_addonsDirectory}{key}.mcaddon", packs));
      }
    }

    addons.Sort((a, b) => string.CompareOrdinal(a.ArchivePath, b.ArchivePath));
    return addons;
  }

  /// Writes the archive of a plan to file, which must not exist, through a file named file
  /// followed by ".tmp", which is then renamed to it.
  public static async Task WriteAsync(
      IFileSystem fs, string root, InternalModpackPlan plan, string file,
      CancellationToken cancellationToken = default,
      Host.IReporter? reporter = null) {
    if (fs.File.Exists(file) || fs.Directory.Exists(file)) {
      throw new InvalidOperationException(
          $"{file} exists. Choose another file to write the modpack to, or move it away.");
    }

    string temporary = file + ".tmp";
    try {
      await using (Stream stream = fs.File.Create(temporary)) {
        await WriteArchive(fs, root, plan, stream, cancellationToken, reporter);
      }

      fs.File.Move(temporary, file);
    }
    catch {
      try {
        fs.File.Delete(temporary);
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
        // What failed first is what the user hears of.
      }

      throw;
    }
  }

  /// Writes the export of the plan as a ZIP archive to output: the items whose ids are excluded
  /// left out (Select), with the package id, the version and info.name of meta, those that are
  /// null those of the plan (Manifest). Throws as Manifest.
  public static Task WriteAsync(
      IFileSystem fs, string root, InternalModpackPlan plan, IReadOnlySet<string> excluded,
      ModpackOptions meta, Stream output, CancellationToken cancellationToken = default) =>
      WriteArchive(fs, root, WithMeta(Select(plan, excluded), meta), output, cancellationToken, null);

  private static async Task WriteArchive(
      IFileSystem fs, string root, InternalModpackPlan plan, Stream output,
      CancellationToken cancellationToken, Host.IReporter? reporter = null) {
    byte[] manifestBytes = Encoding.UTF8.GetBytes(plan.PackageFile);
    long total = manifestBytes.Length + plan.Items.Sum(i => i.Size);
    long done = 0;
    void Report(bool finished = false) {
      reporter?.Progress(new Host.Progress(
          "modpack_export", Host.ProgressStage.Task, null, Host.ProgressUnit.Bytes,
          done, Math.Max(total, done), finished));
    }

    Report();
    try {
      using ZipArchive zip = new(output, ZipArchiveMode.Create, leaveOpen: true);
      await WriteEntry(zip, PackageFormat.FileName, manifestBytes);
      done += manifestBytes.Length;
      Report();
      foreach (ExportedDirectory directory in plan.Mods.Concat(plan.Packs).Concat(plan.Worlds)) {
        ZipArchiveEntry entry = CreateEntry(zip, directory.ArchivePath, CompressionLevel.NoCompression);
        await using Stream entryStream = entry.Open();
        using ZipArchive inner = new(entryStream, ZipArchiveMode.Create, leaveOpen: true);
        foreach (string path in directory.Files) {
          cancellationToken.ThrowIfCancellationRequested();
          string full = FileOf(fs, root, plan, directory, path);
          await WriteEntry(inner, path, fs, full, cancellationToken);
          done += SizeOfFile(fs, full);
          Report();
        }
      }

      // An addon holds each of its packs in a directory of its own.
      foreach (ExportedAddon addon in plan.Addons) {
        ZipArchiveEntry entry = CreateEntry(zip, addon.ArchivePath, CompressionLevel.NoCompression);
        await using Stream entryStream = entry.Open();
        using ZipArchive inner = new(entryStream, ZipArchiveMode.Create, leaveOpen: true);
        foreach (ExportedDirectory pack in addon.Packs) {
          foreach (string path in pack.Files) {
            cancellationToken.ThrowIfCancellationRequested();
            string full = FileOf(fs, root, plan, pack, path);
            await WriteEntry(inner, pack.ArchivePath + path, fs, full, cancellationToken);
            done += SizeOfFile(fs, full);
            Report();
          }
        }
      }

      foreach (ExportedFile exportedFile in plan.Files.Concat(plan.Configs)) {
        cancellationToken.ThrowIfCancellationRequested();
        string full = Full(fs, root, exportedFile.Path);
        await WriteEntry(zip, exportedFile.ArchivePath, fs, full, cancellationToken);
        done += SizeOfFile(fs, full);
        Report();
      }
    }
    finally {
      Report(finished: true);
    }
  }

  /// The default package id: modpack.local/ and the name of the workspace directory.
  public static string DefaultId(string directoryName) {
    StringBuilder slug = new();
    foreach (char c in directoryName.ToLowerInvariant()) {
      bool plain = c is (>= 'a' and <= 'z') or (>= '0' and <= '9');
      if (plain) {
        slug.Append(c);
      } else if (slug.Length > 0 && slug[^1] != '-') {
        slug.Append('-');
      }
    }

    string name = slug.ToString().Trim('-');
    return DefaultIdPrefix + (name == "" ? "modpack" : name);
  }

  /// A glob that matches the path alone: each '*', '?' and '[' as a bracket expression.
  internal static string Literal(string path) {
    StringBuilder glob = new();
    foreach (char c in path) {
      glob.Append(c is '*' or '?' or '[' ? $"[{c}]" : c.ToString());
    }

    return glob.ToString();
  }

  /// A template that renders as the text (prot/lip.toml.5.scd, "Templates"): text with "{{" or
  /// "{%{" has each '{' written as code that renders it.
  internal static string Template(string text) =>
      text.Contains("{{", StringComparison.Ordinal) || text.Contains("{%{", StringComparison.Ordinal)
          ? text.Replace("{", "{{\"{\"}}", StringComparison.Ordinal)
          : text;

  private static bool IsRemote(LockedPackage package) =>
      Ref.TryParse(package.Ref, out Ref? source, out _) && source.Kind == RefKind.Spec;

  /// Whether a package id names the game: github.com/LiteLDev/minecraft, or its legacy alias
  /// github.com/LiteLDev/bds; compared ASCII case-insensitively.
  private static bool IsGame(string id) => VirtualGame.Is(id);

  private static List<PinnedPackage> Pinned(
      List<LockedPackage> remote, List<LockedPackage> bundled, LipEnvironment environment) {
    HashSet<string> needed = new(StringComparer.OrdinalIgnoreCase);
    foreach (LockedPackage package in bundled) {
      PackageEntry? entry;
      try {
        entry = PackageFileParser.Parse(package.Manifest).SelectEntry(package.Variant, environment);
      }
      catch (PackageFormatException) {
        continue;
      }

      // A content package is never a dependency of the modpack: its content is in it.
      foreach (PackageDependency dependency in (entry?.Dependencies ?? [])
          .Where(d => !InternalPackages.IsContent(d.Source))) {
        needed.Add(Package.GetIdentity(dependency.Source.Target, dependency.Source.Variant));
      }
    }

    // The game is pinned by Plan as github.com/LiteLDev/minecraft[#linux], whatever the
    // package that installed it (prot/lip-package.7.scd, "Dependency kinds"):
    // github.com/LiteLDev/bds is only read.
    return [
      .. remote
          .Where(p => !IsGame(p.Id) && (p.Explicit
              || GameSetup.IsLoaderRepository(p.Id) || needed.Contains(p.Identity)))
          .Select(p => new PinnedPackage(p.Identity, WithoutMetadata(p.Version))),
    ];
  }

  private static List<ExportedDirectory> Packs(
      IFileSystem fs, string root, HashSet<string> remoteDirectories,
      string? behaviorPacksDir = null, string? resourcePacksDir = null, string? skinPacksDir = null) {
    List<ExportedDirectory> packs = [];
    HashSet<string> ids = new(StringComparer.Ordinal);
    (string Kind, string FullDir)[] roots = [
      (BedrockContent.BehaviorPacksDirectory,
          string.IsNullOrEmpty(behaviorPacksDir) ? Full(fs, root, BedrockContent.BehaviorPacksDirectory) : behaviorPacksDir),
      (BedrockContent.ResourcePacksDirectory,
          string.IsNullOrEmpty(resourcePacksDir) ? Full(fs, root, BedrockContent.ResourcePacksDirectory) : resourcePacksDir),
      ("skin_packs",
          string.IsNullOrEmpty(skinPacksDir) ? Full(fs, root, "skin_packs") : skinPacksDir),
    ];
    foreach ((string kind, string fullRoot) in roots) {
      if (!fs.Directory.Exists(fullRoot)) {
        continue;
      }

      List<string> names = [.. fs.Directory.EnumerateDirectories(fullRoot)
          .Select(fs.Path.GetFileName).OfType<string>()];
      names.Sort(StringComparer.Ordinal);
      foreach (string name in names) {
        string directory = $"{kind}/{name}";
        string packFull = fs.Path.Join(fullRoot, name);
        string manifest = fs.Path.Join(packFull, BedrockContent.ManifestFileName);
        if (remoteDirectories.Contains(directory) || !fs.File.Exists(manifest)) {
          continue;
        }

        string text;
        try {
          text = fs.File.ReadAllText(manifest, Encoding.UTF8);
        }
        catch (Exception ex) when (ex is IOException or DecoderFallbackException) {
          continue;
        }

        if (BedrockContent.ParsePack(text) is { } pack && ids.Add(pack.Id)) {
          packs.Add(new ExportedDirectory(
              directory, $"{_packsDirectory}{pack.Id}.mcpack", FilesBelowFull(fs, packFull)));
        }
      }
    }

    packs.Sort((a, b) => string.CompareOrdinal(a.ArchivePath, b.ArchivePath));
    return packs;
  }

  /// The worlds of the worlds directory directory (a full path), each as worlds/&lt;name&gt;.
  private static List<ExportedDirectory> Worlds(IFileSystem fs, string directory) {
    List<ExportedDirectory> worlds = [];
    HashSet<string> names = new(StringComparer.Ordinal);
    List<string> folders = fs.Directory.Exists(directory)
        ? [.. fs.Directory.EnumerateDirectories(directory).Select(fs.Path.GetFileName)
            .OfType<string>().Order(StringComparer.Ordinal)]
        : [];
    foreach (string name in folders) {
      string full = fs.Path.Join(directory, name);
      if (!fs.File.Exists(fs.Path.Join(full, _levelDat))) {
        continue;
      }

      string fileName = name.Replace('*', '_').Replace('?', '_').Replace('[', '_');
      if (!names.Add(fileName)) {
        throw new InvalidOperationException(
            $"Two worlds would be written to the modpack as {fileName}.mcworld. Rename one of"
            + " them, then export again.");
      }

      worlds.Add(new ExportedDirectory(
          $"{BedrockContent.WorldsDirectory}/{name}", $"{_worldsDirectory}{fileName}.mcworld",
          FilesBelowFull(fs, full)));
    }

    worlds.Sort((a, b) => string.CompareOrdinal(a.ArchivePath, b.ArchivePath));
    return worlds;
  }

  /// The names of the directories in the workspace directory, in ordinal order.
  private static List<string> Subdirectories(IFileSystem fs, string root, string directory) {
    string full = Full(fs, root, directory);
    if (!fs.Directory.Exists(full)) {
      return [];
    }

    List<string> names = [.. fs.Directory.EnumerateDirectories(full).Select(fs.Path.GetFileName)
        .OfType<string>()];
    names.Sort(StringComparer.Ordinal);
    return names;
  }

  /// The files below the workspace directory, '/'-separated relative to it, in ordinal order.
  private static List<string> FilesBelow(IFileSystem fs, string root, string directory) =>
      FilesBelowFull(fs, Full(fs, root, directory));

  /// The files below a directory by its full path, '/'-separated relative to it, in ordinal
  /// order.
  private static List<string> FilesBelowFull(IFileSystem fs, string full) {
    if (!fs.Directory.Exists(full)) {
      return [];
    }

    List<string> files = [
      .. fs.Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories)
          .Select(f => fs.Path.GetRelativePath(full, f).Replace(fs.Path.DirectorySeparatorChar, '/')),
    ];
    files.Sort(StringComparer.Ordinal);
    return files;
  }

  private static string Full(IFileSystem fs, string root, string relative) =>
      fs.Path.Combine([root, .. relative.Split('/')]);

  /// The full path of the file path ('/'-separated) of a directory of the plan: below the
  /// workspace, or, for a world of a client instance, below InternalModpackPlan.WorldsDirectory.
  private static string FileOf(
      IFileSystem fs, string root, InternalModpackPlan plan, ExportedDirectory directory, string path) {
    int slash = directory.Path.IndexOf('/');
    string prefix = slash >= 0 ? directory.Path[..slash] : "";
    string rest = slash >= 0 ? directory.Path[(slash + 1)..] : directory.Path;
    if (plan.WorldsDirectory is string worlds && plan.Worlds.Contains(directory)) {
      return fs.Path.Combine([worlds, rest, .. path.Split('/')]);
    }

    string? packRoot = prefix switch {
      BedrockContent.BehaviorPacksDirectory => plan.BehaviorPacksDirectory,
      BedrockContent.ResourcePacksDirectory => plan.ResourcePacksDirectory,
      "skin_packs" => plan.SkinPacksDirectory,
      _ => null,
    };
    if (!string.IsNullOrEmpty(packRoot)) {
      return fs.Path.Combine([packRoot, rest, .. path.Split('/')]);
    }

    return Full(fs, root, $"{directory.Path}/{path}");
  }

  /// The range of the game dependency of a build: its patch, or its release when it has none
  /// (prot/lip-package.7.scd, "Game versions"); a version that is not a build without its build
  /// metadata.
  private static string GameRange(string build) =>
      GameVersions.ParseGame(build) is { } names ? names.Patch ?? names.Release : WithoutMetadata(build);

  /// A version without its build metadata, when it is a SemVer version.
  private static string WithoutMetadata(string version) =>
      SemVersion.TryParse(version, SemVersionStyles.Strict, out SemVersion? semVersion)
          ? semVersion.WithoutMetadata().ToString()
          : version;

  private static string PackageFile(
      string id,
      string version,
      string name,
      string side,
      string platform,
      IReadOnlyList<PinnedPackage> pinned,
      IReadOnlyList<ExportedDirectory> mods,
      IReadOnlyList<ExportedDirectory> packs,
      IReadOnlyList<ExportedAddon> addons,
      IReadOnlyList<ExportedDirectory> worlds,
      IReadOnlyList<ExportedFile> files,
      IReadOnlyList<ExportedFile> configs) {
    JsonObject deps = new() { [DependencyKinds.Modpack] = DependencyKinds.ModpackRange };
    foreach (PinnedPackage package in pinned) {
      deps[package.Identity] = Template(package.Version);
    }

    JsonArray assets = [];
    foreach (ExportedDirectory mod in mods) {
      assets.Add((JsonNode)new JsonObject { ["type"] = "mcmod", ["src"] = Template(mod.ArchivePath) });
    }

    foreach (ExportedDirectory pack in packs) {
      assets.Add((JsonNode)new JsonObject { ["type"] = "mcpack", ["src"] = Template(pack.ArchivePath) });
    }

    foreach (ExportedAddon addon in addons) {
      assets.Add((JsonNode)new JsonObject { ["type"] = "mcaddon", ["src"] = Template(addon.ArchivePath) });
    }

    foreach (ExportedDirectory world in worlds) {
      assets.Add((JsonNode)new JsonObject { ["type"] = "mcworld", ["src"] = Template(world.ArchivePath) });
    }

    JsonArray place = [];
    if (files.Count > 0) {
      place.Add((JsonNode)new JsonObject { ["src"] = _filesDirectory, ["dest"] = "" });
    }

    if (configs.Count > 0) {
      place.Add((JsonNode)new JsonObject {
        ["src"] = _configDirectory,
        ["dest"] = WorkspaceLayout.ModsDirectory + "/",
      });
    }

    if (place.Count > 0) {
      assets.Add((JsonNode)new JsonObject { ["type"] = "self", ["place"] = place });
    }

    JsonObject entry = new() {
      ["side"] = side,
      ["platform"] = Template(platform),
      ["deps"] = deps,
    };
    if (assets.Count > 0) {
      entry["assets"] = assets;
    }

    if (configs.Count > 0) {
      entry["preserve"] = new JsonArray(
          [.. configs.Select(c => (JsonNode)Template(Literal(c.Path)))]);
    }

    JsonObject document = new() {
      [PackageFormat.FormatKey] = PackageFormat.Format,
      ["id"] = Template(id),
      ["version"] = Template(version),
      ["info"] = new JsonObject { ["name"] = Template(name) },
      ["variants"] = new JsonObject { [""] = new JsonArray((JsonNode)entry) },
    };
    return TomlJson.Serialize(document);
  }

  private static ZipArchiveEntry CreateEntry(ZipArchive zip, string path, CompressionLevel level) {
    ZipArchiveEntry entry = zip.CreateEntry(path, level);
    // A regular file of mode 0644, as ZipValidator requires of the archives of packages.
    entry.ExternalAttributes = 0x81A4 << 16;
    return entry;
  }

  private static async Task WriteEntry(ZipArchive zip, string path, byte[] content) {
    await using Stream stream = CreateEntry(zip, path, CompressionLevel.Optimal).Open();
    await stream.WriteAsync(content);
  }

  private static async Task WriteEntry(
      ZipArchive zip, string path, IFileSystem fs, string file,
      CancellationToken cancellationToken) {
    await using Stream source = fs.File.OpenRead(file);
    await using Stream stream = CreateEntry(zip, path, CompressionLevel.Optimal).Open();
    await source.CopyToAsync(stream, cancellationToken);
  }
}
