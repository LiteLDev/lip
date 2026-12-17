using System.IO.Abstractions;
using Lip.Sdk.Mcmod;
using Lip.Sdk.PackageFile;

namespace Lip.Sdk.ModConfig;

/// An installed mod and its configuration files, paths relative to the workspace and
/// '/'-separated.
internal sealed record ModConfigFiles(string ModName, string Identity, IReadOnlyList<string> Files);

/// Finds the configuration files of the installed mods (prot/lip-tui.1.scd, "Configuration").
internal static class ModConfigs {
  private static readonly string[] _extensions = [".json", ".toml"];

  /// The installed mods of the state file, in its order, with the configuration files in their
  /// mod directories.
  public static IReadOnlyList<ModConfigFiles> Find(IFileSystem fs, string root, LockFile? lockFile) {
    List<ModConfigFiles> mods = [];
    foreach (LockedPackage package in lockFile?.Packages ?? []) {
      if (!IsMod(package, lockFile!) || ModName(package) is not { } name) {
        continue;
      }

      mods.Add(new ModConfigFiles(name, package.Identity, Files(fs, root, name)));
    }

    return mods;
  }

  /// The configuration files of the mod directory mods/name/: the JSON and TOML files below
  /// config/, and config.json and config.toml.
  public static IReadOnlyList<string> Files(IFileSystem fs, string root, string name) {
    string directory = fs.Path.Join(root, WorkspaceLayout.ModsDirectory, name);
    string prefix = $"{WorkspaceLayout.ModsDirectory}/{name}/";
    return [.. Files(fs, directory).Select(file => prefix + file)];
  }

  /// The configuration files of a mod directory, '/'-separated relative to it, in ordinal order:
  /// the .json and .toml files below config/ at any depth, and config.json and config.toml.
  internal static List<string> Files(IFileSystem fs, string directory) {
    string config = fs.Path.Join(directory, "config");
    List<string> files = [];
    if (fs.Directory.Exists(config)) {
      files.AddRange(fs.Directory.EnumerateFiles(config, "*", SearchOption.AllDirectories)
          .Where(IsConfigName)
          .Select(file => fs.Path.GetRelativePath(directory, file).Replace('\\', '/')));
    }

    foreach (string file in (string[])["config.json", "config.toml"]) {
      if (fs.File.Exists(fs.Path.Join(directory, file))) {
        files.Add(file);
      }
    }

    files.Sort(StringComparer.Ordinal);
    return files;
  }

  /// Whether a file name ends in .json or .toml.
  private static bool IsConfigName(string file) =>
      _extensions.Any(e => file.EndsWith(e, StringComparison.Ordinal));

  /// Whether the entry of the package for the side and the platform of the workspace has an
  /// asset of type "mcmod" (prot/lip-package.7.scd, "Resolution").
  private static bool IsMod(LockedPackage package, LockFile lockFile) {
    if (!McmodSideExtensions.TryParse(lockFile.Side, out McmodSide side)) {
      return false;
    }

    try {
      return PackageFileParser.Parse(package.Manifest)
          .SelectEntry(package.Variant, new LipEnvironment(side, lockFile.Platform))
          ?.McmodAsset is not null;
    }
    catch (PackageFormatException) {
      return false;
    }
  }

  /// The mod name: the directory below mods/ of the manifest.json the package owns, or of its
  /// first file there.
  private static string? ModName(LockedPackage package) {
    string? fallback = null;
    foreach (string file in package.Files) {
      string[] segments = file.Split('/');
      if (segments.Length < 3 || segments[0] != WorkspaceLayout.ModsDirectory) {
        continue;
      }

      if (segments.Length == 3 && segments[2] == "manifest.json") {
        return segments[1];
      }

      fallback ??= segments[1];
    }

    return fallback;
  }
}
