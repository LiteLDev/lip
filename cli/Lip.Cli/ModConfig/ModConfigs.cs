using System.IO.Abstractions;

namespace Lip.Cli.Modules.ModConfig;

/// Finds the configuration files of installed mods (protocol/lip-tui.1.scd, "Configuration").
internal static class ModConfigs {
  private static readonly string[] _extensions = [".json", ".toml"];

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

  private static bool IsConfigName(string file) =>
      _extensions.Any(e => file.EndsWith(e, StringComparison.Ordinal));
}
