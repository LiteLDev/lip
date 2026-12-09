using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Lip.Core.Mcmod;

/// A local content file: a .mcpack, .mcaddon or .mcworld file, which names the package that lip
/// defines for it (protocol/lip-package.md, "Local paths").
public static partial class LocalContentFile {
  /// The extensions of the names of content files, each the type of the asset of the file.
  private static readonly string[] _extensions = [".mcpack", ".mcaddon", ".mcworld"];

  /// Whether a local file is a content file, by its name.
  public static bool IsContentFile(string path) =>
      _extensions.Any(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase));

  /// The package id of the content file of a name: content.local/ and the name without its
  /// extension, in lowercase, each run of other characters than a-z and 0-9 made one '-'.
  public static string PackageId(string fileName) {
    string stem = fileName[..fileName.LastIndexOf('.')].ToLowerInvariant();
    string segment = OtherCharactersRegex().Replace(stem, "-").Trim('-');
    return $"content.local/{(segment.Length == 0 ? "content" : segment)}";
  }

  /// The package file that lip defines for the content file of a name.
  public static string PackageFile(string fileName) {
    string path = fileName.Replace('\\', '_');
    string type = fileName[(fileName.LastIndexOf('.') + 1)..].ToLowerInvariant();
    return $$"""
        format = 4
        id = {{Toml(PackageId(fileName))}}
        version = "0.0.0"

        [[variants.""]]
        side = "server"
        platform = "win-x64"
        assets = [{ type = {{Toml(type)}}, src = {{Toml(path)}} }]

        """;
  }

  /// The ZIP archive that a content file of a name and content names: the file, and the package
  /// file.
  public static byte[] Archive(string fileName, byte[] content) {
    using MemoryStream stream = new();
    using (ZipArchive zip = new(stream, ZipArchiveMode.Create, leaveOpen: true)) {
      using (Stream entry = zip.CreateEntry(PackageFormat.FileName).Open()) {
        entry.Write(Encoding.UTF8.GetBytes(PackageFile(fileName)));
      }

      using (Stream entry = zip.CreateEntry(fileName.Replace('\\', '_')).Open()) {
        entry.Write(content);
      }
    }

    return stream.ToArray();
  }

  /// A TOML basic string of a string.
  private static string Toml(string value) {
    StringBuilder text = new("\"");
    foreach (char c in value) {
      _ = c switch {
        '"' => text.Append("\\\""),
        '\\' => text.Append("\\\\"),
        < ' ' or '\u007f' => text.Append($"\\u{(int)c:X4}"),
        _ => text.Append(c),
      };
    }

    return text.Append('"').ToString();
  }

  [GeneratedRegex("[^a-z0-9]+")]
  private static partial Regex OtherCharactersRegex();
}
