using System.IO.Abstractions;
using System.Text;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod.Install;
using Lip.Sdk.Mcmod.Lock;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Sources;

namespace Lip.Sdk.Mcmod;

/// Adopting content (prot/lip-workspace.7.scd, "Adoption"): the mod directories, the packs and
/// the worlds of a workspace that no installed package owns become explicitly installed content
/// packages, whose archives are kept below .lip/local. It changes no file of the workspace.
internal static class ContentAdoption {
  /// The packages that adopting the content of the workspace at root adds to the state file, in
  /// order, each with its archive, which is to be kept below .lip/local (LocalContentStore) as its
  /// source says, and its package file with its entry for environment. The packs and the worlds
  /// are those of the directories of layout, none when it is unavailable. Content that cannot be
  /// read is left alone.
  public static async Task<IReadOnlyList<(LockedPackage Package, byte[] Archive)>> Find(
      IFileSystem fs, string root, LockFile lockFile, LocalContentStore store,
      LipEnvironment environment, Engine.BedrockLayout layout) {
    List<string> owned = [.. lockFile.Packages.SelectMany(p => p.Files)];
    HashSet<string> identities = [
      .. lockFile.Packages.Select(p => PackageNames.Fold(p.Identity)),
    ];
    List<(LockedPackage, byte[])> adopted = [];

    bool Owned(string directory) => owned.Any(
        f => f.StartsWith(directory + "/", StringComparison.OrdinalIgnoreCase));

    async Task Adopt(
        string directory, string name, AssetType type, IReadOnlyList<string> also, bool owns) {
      try {
        DirectorySource source = new(fs, Full(fs, root, directory));
        if (await LocalContent.Read(source, name, type) is not { } read
            || !identities.Add(PackageNames.Fold(read.Id))) {
          return;
        }

        LocalContentPackage package = read with { Environment = environment };

        byte[] archive = LocalContent.Archive(package, await LocalContent.Zip(source));
        List<string> files = owns
            ? [.. new[] { directory }.Concat(also).SelectMany(d => FilesBelow(fs, root, d))]
            : [];
        PackageDocument document = PackageDocument.ParsePackageFile(
            Encoding.UTF8.GetBytes(package.PackageFile));
        adopted.Add((new LockedPackage {
          Manifest = document.Json,
          Variant = "",
          Explicit = true,
          Ref = Ref.FromFile(store.PathOf(root, archive)).ToString(),
          Files = files,
        }, archive));
        RunTrace.Write("workspace", $"Adopting {directory}/ as {package.Id} {package.Version}");
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
          or ArchiveUnavailableException or InvalidDataException or PackageFormatException
          or ArgumentException) {
        RunTrace.Write("workspace", $"Not adopting {directory}/: {ex.Message}");
      }
    }

    foreach (string mod in Subdirectories(fs, root, WorkspaceLayout.ModsDirectory)) {
      string directory = $"{WorkspaceLayout.ModsDirectory}/{mod}";
      if (!Owned(directory)) {
        await Adopt(directory, mod, AssetType.Mcmod, [], owns: true);
      }
    }

    if (layout.UnavailableReason is not null) {
      return adopted;
    }

    // The unowned pack directories of each pack id, those of behavior_packs first.
    List<(string Directory, string Name, string Id)> packs = [];
    foreach (string kind in (string[])[layout.BehaviorPacks, layout.ResourcePacks]) {
      foreach (string name in Subdirectories(fs, root, kind)) {
        string directory = $"{kind}/{name}";
        if (!Owned(directory) && PackId(fs, root, directory) is string id) {
          packs.Add((directory, name, id));
        }
      }
    }

    foreach ((string directory, string name, string id) in packs) {
      if (packs.First(p => p.Id == id).Directory == directory) {
        await Adopt(directory, name, AssetType.Mcpack,
            [.. packs.Where(p => p.Id == id && p.Directory != directory).Select(p => p.Directory)],
            owns: true);
      }
    }

    foreach (string world in Subdirectories(fs, root, layout.Worlds)) {
      string directory = $"{layout.Worlds}/{world}";
      if (fs.File.Exists(Full(fs, root, $"{directory}/level.dat"))) {
        await Adopt(directory, world, AssetType.Mcworld, [], owns: false);
      }
    }

    return adopted;
  }

  /// The pack id of the manifest.json of a directory, or null when it is no pack.
  private static string? PackId(IFileSystem fs, string root, string directory) {
    try {
      string manifest = Full(fs, root, $"{directory}/{BedrockContent.ManifestFileName}");
      return fs.File.Exists(manifest)
          ? BedrockContent.ParsePack(fs.File.ReadAllText(manifest, Encoding.UTF8))?.Id
          : null;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
        or DecoderFallbackException) {
      return null;
    }
  }

  /// The names of the directories in a workspace directory, in ordinal order.
  private static List<string> Subdirectories(IFileSystem fs, string root, string directory) {
    string full = Full(fs, root, directory);
    try {
      return fs.Directory.Exists(full)
          ? [.. fs.Directory.EnumerateDirectories(full).Select(fs.Path.GetFileName).OfType<string>()
              .Order(StringComparer.Ordinal)]
          : [];
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      return [];
    }
  }

  /// The files below a workspace directory, workspace-relative, in ordinal order.
  private static IEnumerable<string> FilesBelow(IFileSystem fs, string root, string directory) =>
      new DirectorySource(fs, Full(fs, root, directory)).Keys
          .Order(StringComparer.Ordinal)
          .Select(k => $"{directory}/{k}");

  private static string Full(IFileSystem fs, string root, string relative) =>
      fs.Path.Combine([root, .. relative.Split('/')]);
}
