using System.IO.Abstractions;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Lip.Cli.Infrastructure;
using Lip.Cli.Internal;
using Lip.Sdk.PackageFile;

namespace Lip.Cli.Host;

/// The files of the server of a workspace (protocol/lip-package.7.scd, "The server"), recorded
/// in .lip/server-files.json as { "files": [path, ...] } when lip installs the server.
internal static partial class ServerFileRecord {
  public const string FileName = ".lip/server-files.json";

  private const string BuildsUrl = "https://www.minecraft.net/bedrockdedicatedserver/";

  /// The URL of the archive of a build of the server.
  public static string ArchiveUrl(GameBuild gameBuild, string build) =>
      $"{BuildsUrl}{(gameBuild == GameBuild.Linux ? "bin-linux" : "bin-win")}/bedrock-server-"
      + $"{build.TrimStart('v', 'V')}.zip";

  /// The path in the workspace of an entry of the archive of the server; null when it names
  /// none below the workspace.
  public static string? EntryPath(string entry) {
    string name = entry.Replace('\\', '/');
    return name.Length == 0 || name.StartsWith('/') || name.Contains(':')
        || name.Split('/').Any(s => s is "." or "..")
        ? null
        : name;
  }

  /// The directories "&lt;top&gt;/&lt;name&gt;" that hold any of the files.
  public static HashSet<string> DirectoriesOf(IEnumerable<string> files) {
    HashSet<string> directories = new(StringComparer.OrdinalIgnoreCase);
    HashSet<string>.AlternateLookup<ReadOnlySpan<char>> lookup =
        directories.GetAlternateLookup<ReadOnlySpan<char>>();
    foreach (string file in files) {
      int first = file.IndexOf('/');
      int second = first < 0 ? -1 : file.IndexOf('/', first + 1);
      if (second >= 0) {
        lookup.Add(file.AsSpan(0, second));
      }
    }

    return directories;
  }

  /// Records the files that installing the server wrote, replacing the record before it.
  public static async Task WriteAsync(IFileSystem fs, string workspace, IEnumerable<string> files) {
    string path = fs.Path.Join(workspace, FileName);
    string temporary = path + ".tmp";
    using MemoryStream json = new();
    using (Utf8JsonWriter writer = new(json)) {
      writer.WriteStartObject();
      writer.WriteStartArray("files");
      foreach (string file in files) {
        writer.WriteStringValue(file);
      }

      writer.WriteEndArray();
      writer.WriteEndObject();
    }

    try {
      fs.Directory.CreateDirectory(fs.Path.GetDirectoryName(path)!);
      await fs.File.WriteAllBytesAsync(temporary, json.ToArray());
      fs.File.Move(temporary, path, overwrite: true);
    }
    catch (Exception ex) when (FileSystemHelpers.IsFileError(ex)) {
      try {
        fs.File.Delete(temporary);
      }
      catch (Exception other) when (FileSystemHelpers.IsFileError(other)) {
        // What failed first is what the caller hears of.
      }

      throw FileSystemHelpers.WrapFileError(
          $"Cannot record the files of the server in '{path}': {ex.Message}", ex);
    }
  }

  /// Tells whether a directory "&lt;top&gt;/&lt;name&gt;" of the workspace holds a file of the
  /// server that no package owns. Without a record, the files are those of the package of the
  /// server that an earlier lip recorded (protocol/lip-compatibility.7.scd, "Packages of the
  /// server"), or those of the cached archive of the server; without either, the packs that
  /// servers are known to ship, when the workspace has a game. Writes nothing.
  public static Func<string, bool> HoldsServerFiles(
      IFileSystem fs, string workspace, string cacheDir, IReadOnlyCollection<string> owned) {
    List<string>? files = ReadRecord(fs, workspace);
    if (files is null) {
      (string? build, GameBuild gameBuild, List<string>? legacy) = ReadGame(fs, workspace);
      if (build is null) {
        return _ => false;
      }

      files = legacy is { Count: > 0 }
          ? legacy
          : ReadCachedArchive(fs, cacheDir, ArchiveUrl(gameBuild, build));
      if (files is null) {
        return IsKnownServerPack;
      }
    }

    // A file of the server that a package wrote since is no longer one.
    HashSet<string> directories = DirectoriesOf(
        owned.Count == 0 ? files : files.Except(owned, StringComparer.OrdinalIgnoreCase));
    return directories.Contains;
  }

  /// Whether the directory has the name of a pack that the Bedrock Dedicated Server ships.
  private static bool IsKnownServerPack(string directory) {
    int slash = directory.IndexOf('/');
    string top = directory[..slash];
    return (top is CliAssetHandler.BehaviorPacksDirectory or CliAssetHandler.ResourcePacksDirectory)
        && KnownServerPack().IsMatch(directory[(slash + 1)..]);
  }

  // The names of the packs in the archives of the server from 1.16 to 1.27; each experiment
  // has a pack experimental_<name> of its own.
  [GeneratedRegex(
      @"^(?:(?:vanilla|chemistry)(?:_[0-9]+(?:\.[0-9]+)+)?|test_vanilla_[0-9]+(?:\.[0-9]+)+"
      + @"|vanilla_(?:base|gametest|experimental)|agent_gametest|editor|editor-annotations"
      + @"|experimental_[a-z0-9_]+|offhand_parity|server_(?:editor_|ui_)?library)\z",
      RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
  private static partial Regex KnownServerPack();

  private static List<string>? ReadRecord(IFileSystem fs, string workspace) {
    using JsonDocument? json = ReadJson(fs, fs.Path.Join(workspace, FileName));
    return json is null ? null : Files(json.RootElement);
  }

  /// The game of the state file, read as it is written: the SDK leaves out the package of the
  /// server of an earlier lip, and its files.
  private static (string? Build, GameBuild GameBuild, List<string>? Legacy) ReadGame(
      IFileSystem fs, string workspace) {
    using JsonDocument? json = ReadJson(fs, fs.Path.Join(workspace, PackageFile.StateFileName));
    if (json is null) {
      return (null, GameBuild.Windows, null);
    }

    JsonElement root = json.RootElement;
    JsonElement game = Member(root, "game");
    string? build = Text(Member(game, "build"));
    GameBuild gameBuild = Text(Member(game, "build_hint")) == GameSetup.LinuxBuild
        ? GameBuild.Linux
        : GameBuild.Windows;

    JsonElement packages = Member(root, "packages");
    if (packages.ValueKind == JsonValueKind.Array) {
      foreach (JsonElement package in packages.EnumerateArray()) {
        string source = Text(Member(package, "ref"))?.Split('@')[0] ?? "";
        if (source.Length == 0 || !GameSetup.IsGameId(source)) {
          continue;
        }

        if (build is null) {
          build = Text(Member(Member(package, "manifest"), "version")) ?? "";
          gameBuild = source.EndsWith("#linux", StringComparison.Ordinal)
              || Text(Member(package, "variant")) == GameSetup.LinuxBuild
              || Text(Member(root, "platform")) == "linux-x64"
              ? GameBuild.Linux
              : GameBuild.Windows;
        }

        return (build, gameBuild, Files(package));
      }
    }

    return (build, gameBuild, null);
  }

  private static List<string>? ReadCachedArchive(IFileSystem fs, string cacheDir, string url) {
    string path = fs.Path.Join(cacheDir, CliCache.HttpKey(url));
    if (!fs.File.Exists(path)) {
      return null;
    }

    try {
      using Stream stream = fs.File.OpenRead(path);
      using ZipArchive zip = new(stream, ZipArchiveMode.Read);
      return [
        .. zip.Entries.Select(e => EntryPath(e.FullName)).OfType<string>()
            .Where(f => !f.EndsWith('/')),
      ];
    }
    catch (Exception ex) when (ex is InvalidDataException || FileSystemHelpers.IsFileError(ex)) {
      RunTrace.Write("game", $"Cannot read the cached archive of the server '{path}': {ex.Message}");
      return null;
    }
  }

  private static JsonDocument? ReadJson(IFileSystem fs, string path) {
    if (!fs.File.Exists(path)) {
      return null;
    }

    try {
      ReadOnlyMemory<byte> bytes = fs.File.ReadAllBytes(path);
      if (bytes.Span.StartsWith(Encoding.UTF8.Preamble)) {
        bytes = bytes[Encoding.UTF8.Preamble.Length..];
      }

      return JsonDocument.Parse(bytes);
    }
    catch (Exception ex) when (ex is JsonException || FileSystemHelpers.IsFileError(ex)) {
      RunTrace.Write("game", $"Cannot read '{path}': {ex.Message}");
      return null;
    }
  }

  private static List<string>? Files(JsonElement owner) {
    JsonElement files = Member(owner, "files");
    return files.ValueKind == JsonValueKind.Array
        ? [.. files.EnumerateArray().Select(Text).OfType<string>().Select(f => f.Replace('\\', '/'))]
        : null;
  }

  private static JsonElement Member(JsonElement owner, string name) =>
      owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(name, out JsonElement value)
          ? value
          : default;

  private static string? Text(JsonElement value) =>
      value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
