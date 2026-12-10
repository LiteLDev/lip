using System.IO.Abstractions;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Lip.Core.Config;
using Lip.Core.Json;
using Lip.Core.Mcmod.Install;
using Lip.Core.Mcmod.Lock;
using Semver;

namespace Lip.Core.Mcmod;

/// What lip pkg export asks for (protocol/lip-pkg.md, "lip pkg export"): the package id, the
/// version and info.name of the modpack, null for their defaults, and whether to leave out the
/// worlds.
public sealed record ModpackOptions(
    string? Id = null, string? Version = null, string? Name = null, bool NoWorlds = false);

/// A pinned package: its identity and the version that the modpack depends on.
public sealed record PinnedPackage(string Identity, string Version);

/// A directory of the workspace written into the archive as a ZIP archive of its own: a pack or
/// a world. Path is workspace-relative without a trailing '/'; Files are relative to it.
public sealed record ExportedDirectory(
    string Path, string ArchivePath, IReadOnlyList<string> Files);

/// A file of the workspace, workspace-relative, and its path in the archive.
public sealed record ExportedFile(string Path, string ArchivePath);

/// An addon, an installed content package of the type mcaddon (protocol/lip-pkg.md, "What is
/// shared"), written into the archive as a ZIP archive of its own: its package id, the path of
/// that ZIP archive, and its packs, each with the directory it has in that ZIP archive as its
/// ArchivePath.
public sealed record ExportedAddon(
    string Id, string ArchivePath, IReadOnlyList<ExportedDirectory> Packs);

/// The modpack archive of a workspace (protocol/lip-pkg.md, "lip pkg export"): what it shares,
/// and its package file.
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
  /// The mods, each a bundled mod directory written as an "mcmod" asset; their configuration
  /// files are among Configs.
  public IReadOnlyList<ExportedDirectory> Mods { get; init; } = [];

  /// The addons that have packs.
  public IReadOnlyList<ExportedAddon> Addons { get; init; } = [];

  /// The default name of the archive: the last segment of the package id and the version.
  public string DefaultFileName =>
      $"{Id[(Id.LastIndexOf('/') + 1)..]}-{Version}{GameDependency.ModpackExtension}";

  /// How many files of a bundled mod directory the archive holds, its configuration files left
  /// out.
  public int FilesIn(string directory) =>
      Mods.FirstOrDefault(m => m.Path == directory)?.Files.Count
      ?? Files.Count(f => f.Path.StartsWith(directory + "/", StringComparison.Ordinal));
}

/// Exports a workspace as a modpack archive (protocol/lip-pkg.md, "lip pkg export").
public static class ModpackExport {
  /// The prefix of the default package id.
  public const string DefaultIdPrefix = "modpack.local/";
  public const string DefaultVersion = "1.0.0";

  private const string _modsDirectory = "content/mcmod/";
  private const string _packsDirectory = "content/mcpack/";
  private const string _addonsDirectory = "content/mcaddon/";
  private const string _worldsDirectory = "content/mcworld/";
  private const string _filesDirectory = "files/";
  // The configuration files of the mods, at config/mcmod/<m>/<path> for mods/<m>/<path>, as
  // LeviLauncher and LeviLauncher for Android export them (protocol/lip-pkg.md).
  private const string _configDirectory = "config/mcmod/";
  private const string _levelDat = "level.dat";

  /// Plans the archive of the workspace root, whose state file is lockFile. Throws
  /// InvalidOperationException when the workspace cannot be exported, and FormatException when
  /// an option is not valid.
  public static ModpackPlan Plan(
      IFileSystem fs, string root, LockFile? lockFile, ModpackOptions options) {
    string directoryName = fs.Path.GetFileName(
        fs.Path.TrimEndingDirectorySeparator(fs.Path.GetFullPath(root)));
    string id = options.Id ?? DefaultId(directoryName);
    if (Golang.Org.X.Mod.Module.CheckPath(id) is Exception idError) {
      throw new FormatException($"'{id}' is not a valid package id: {idError.Message}");
    }

    string version = options.Version ?? DefaultVersion;
    if (!SemVersion.TryParse(version, SemVersionStyles.Strict, out _)) {
      throw new FormatException(
          $"'{version}' is not a version: write a SemVer version such as 1.0.0.");
    }

    string name = options.Name ?? directoryName;
    if (fs.File.Exists(new LockStore(fs).GetJournalPath(root))) {
      throw new InvalidOperationException(
          "An operation on this workspace was interrupted, so its files may be half changed."
          + " Run 'lip install', 'lip uninstall' or 'lip update' first, which recovers it, then"
          + " export again.");
    }

    if (lockFile is null || lockFile.Side != "server"
        || !lockFile.Packages.Any(p => BedrockServer.IsRepository(p.Id))) {
      throw new InvalidOperationException(
          "This workspace has no game installed by lip, so a modpack of it could not name the"
          + " game to set up. Run 'lip setup' first, then export again.");
    }

    LipEnvironment environment = new(McmodSide.Server, lockFile.Platform);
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

    List<PinnedPackage> pinned = Pinned(remote, bundled, environment);
    List<ExportedDirectory> taken = Packs(fs, root, remoteDirectories);
    List<ExportedAddon> addons = Addons(bundled, taken);
    List<ExportedDirectory> packs = [
      .. taken.Where(p => !addons.Any(a => a.Packs.Any(q => q.Path == p.Path))),
    ];
    List<ExportedDirectory> worlds = options.NoWorlds ? [] : Worlds(fs, root);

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
    // assets (protocol/lip-pkg.md, "What is shared").
    string[] exported = [
      .. taken.Concat(worlds).Concat(mods).Select(d => d.Path + "/"), ".lip/",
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

    string packageFile = PackageFile(
        id, version, name, environment.Platform, pinned, mods, packs, addons, worlds, files,
        configFiles);
    return new ModpackPlan(
        id, version, pinned, packs, worlds, bundledMods, files, configFiles, packageFile) {
      Mods = mods,
      Addons = addons,
    };
  }

  /// The mod name of the mod manifest of a mod directory (protocol/lip-package.md, "Content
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

  /// The addons (protocol/lip-pkg.md, "What is shared"): the installed content packages of the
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

  /// Writes the archive of a plan to file, which must not exist.
  public static async Task Write(IFileSystem fs, string root, ModpackPlan plan, string file) {
    if (fs.File.Exists(file) || fs.Directory.Exists(file)) {
      throw new InvalidOperationException(
          $"{file} exists. Choose another file to write the modpack to, or move it away.");
    }

    string temporary = file + ".tmp";
    try {
      await using (Stream stream = fs.File.Create(temporary)) {
        using ZipArchive zip = new(stream, ZipArchiveMode.Create, leaveOpen: true);
        await WriteEntry(zip, PackageFormat.FileName, Encoding.UTF8.GetBytes(plan.PackageFile));
        foreach (ExportedDirectory directory in plan.Mods.Concat(plan.Packs).Concat(plan.Worlds)) {
          ZipArchiveEntry entry = CreateEntry(zip, directory.ArchivePath, CompressionLevel.NoCompression);
          await using Stream entryStream = entry.Open();
          using ZipArchive inner = new(entryStream, ZipArchiveMode.Create, leaveOpen: true);
          foreach (string path in directory.Files) {
            await WriteEntry(inner, path, fs, Full(fs, root, $"{directory.Path}/{path}"));
          }
        }

        // An addon holds each of its packs in a directory of its own.
        foreach (ExportedAddon addon in plan.Addons) {
          ZipArchiveEntry entry = CreateEntry(zip, addon.ArchivePath, CompressionLevel.NoCompression);
          await using Stream entryStream = entry.Open();
          using ZipArchive inner = new(entryStream, ZipArchiveMode.Create, leaveOpen: true);
          foreach (ExportedDirectory pack in addon.Packs) {
            foreach (string path in pack.Files) {
              await WriteEntry(
                  inner, pack.ArchivePath + path, fs, Full(fs, root, $"{pack.Path}/{path}"));
            }
          }
        }

        foreach (ExportedFile exportedFile in plan.Files.Concat(plan.Configs)) {
          await WriteEntry(zip, exportedFile.ArchivePath, fs, Full(fs, root, exportedFile.Path));
        }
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
  public static string Literal(string path) {
    StringBuilder glob = new();
    foreach (char c in path) {
      glob.Append(c is '*' or '?' or '[' ? $"[{c}]" : c.ToString());
    }

    return glob.ToString();
  }

  /// A template that renders as the text (protocol/lip.toml.md, "Templates"): text with "{{" or
  /// "{%{" has each '{' written as code that renders it.
  public static string Template(string text) =>
      text.Contains("{{", StringComparison.Ordinal) || text.Contains("{%{", StringComparison.Ordinal)
          ? text.Replace("{", "{{\"{\"}}", StringComparison.Ordinal)
          : text;

  private static bool IsRemote(LockedPackage package) =>
      Ref.TryParse(package.Source, out Ref? source, out _) && source.Kind == RefKind.Spec;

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

    return [
      .. remote
          .Where(p => p.Explicit || BedrockServer.IsRepository(p.Id)
              || GameSetup.IsLoaderRepository(p.Id) || needed.Contains(p.Identity))
          .Select(p => new PinnedPackage(
              p.Identity,
              SemVersion.TryParse(p.Version, SemVersionStyles.Strict, out SemVersion? version)
                  ? version.WithoutMetadata().ToString()
                  : p.Version)),
    ];
  }

  private static List<ExportedDirectory> Packs(
      IFileSystem fs, string root, HashSet<string> remoteDirectories) {
    List<ExportedDirectory> packs = [];
    HashSet<string> ids = new(StringComparer.Ordinal);
    foreach (string kind in (string[])[
        BedrockContent.BehaviorPacksDirectory, BedrockContent.ResourcePacksDirectory]) {
      foreach (string name in Subdirectories(fs, root, kind)) {
        string directory = $"{kind}/{name}";
        string manifest = Full(fs, root, $"{directory}/{BedrockContent.ManifestFileName}");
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
              directory, $"{_packsDirectory}{pack.Id}.mcpack", FilesBelow(fs, root, directory)));
        }
      }
    }

    packs.Sort((a, b) => string.CompareOrdinal(a.ArchivePath, b.ArchivePath));
    return packs;
  }

  private static List<ExportedDirectory> Worlds(IFileSystem fs, string root) {
    List<ExportedDirectory> worlds = [];
    HashSet<string> names = new(StringComparer.Ordinal);
    foreach (string name in Subdirectories(fs, root, BedrockContent.WorldsDirectory)) {
      string directory = $"{BedrockContent.WorldsDirectory}/{name}";
      if (!fs.File.Exists(Full(fs, root, $"{directory}/{_levelDat}"))) {
        continue;
      }

      string fileName = name.Replace('*', '_').Replace('?', '_').Replace('[', '_');
      if (!names.Add(fileName)) {
        throw new InvalidOperationException(
            $"Two worlds would be written to the modpack as {fileName}.mcworld. Rename one of"
            + " them, then export again.");
      }

      worlds.Add(new ExportedDirectory(
          directory, $"{_worldsDirectory}{fileName}.mcworld", FilesBelow(fs, root, directory)));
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
  private static List<string> FilesBelow(IFileSystem fs, string root, string directory) {
    string full = Full(fs, root, directory);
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

  private static string PackageFile(
      string id,
      string version,
      string name,
      string platform,
      IReadOnlyList<PinnedPackage> pinned,
      IReadOnlyList<ExportedDirectory> mods,
      IReadOnlyList<ExportedDirectory> packs,
      IReadOnlyList<ExportedAddon> addons,
      IReadOnlyList<ExportedDirectory> worlds,
      IReadOnlyList<ExportedFile> files,
      IReadOnlyList<ExportedFile> configs) {
    JsonObject deps = new() { [VirtualDependency.Modpack] = VirtualDependency.ModpackRange };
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
      ["side"] = "server",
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

  private static async Task WriteEntry(ZipArchive zip, string path, IFileSystem fs, string file) {
    await using Stream source = fs.File.OpenRead(file);
    await using Stream stream = CreateEntry(zip, path, CompressionLevel.Optimal).Open();
    await source.CopyToAsync(stream);
  }
}
