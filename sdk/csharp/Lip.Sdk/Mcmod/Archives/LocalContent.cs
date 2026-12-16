using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Json;
using Lip.Sdk.Mcmod.Compat;
using Lip.Sdk.Mcmod.Install;
using Lip.Sdk.Modpack;
using Lip.Sdk.Sources;
using Semver;

namespace Lip.Sdk.Mcmod;

/// The content package of content read from a local path (prot/lip-package.7.scd, "Content
/// packages"): its type, package id and version, and the name of its content file.
public sealed record LocalContentPackage(
    AssetType Type, string Id, SemVersion Version, string ContentFile) {
  /// The package file that lip defines for it.
  public string PackageFile {
    get {
      JsonObject entry = new() {
        ["side"] = McmodSide.Server.ToSpecString(),
        ["platform"] = McmodService.Platform,
        ["assets"] = new JsonArray(new JsonObject {
          ["type"] = Type.ToToml(),
          ["src"] = ModpackExport.Template(ContentFile),
        }),
      };
      return TomlJson.Serialize(new JsonObject {
        [PackageFormat.FormatKey] = PackageFormat.Format,
        ["id"] = Id,
        ["version"] = Version.ToString(),
        ["variants"] = new JsonObject { [""] = new JsonArray(entry) },
      });
    }
  }
}

/// Reads content (a mod, a pack, an addon or a world) from a local path, and makes the archive of
/// its content package (prot/lip-package.7.scd, "Content packages" and "Local paths").
public static class LocalContent {
  /// A time for every entry of the archives lip makes, so that the same files make the same
  /// bytes, and so the same file below .lip/local (prot/lip-workspace.7.scd, "Content packages").
  private static readonly DateTimeOffset _entryTime = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

  /// The type of the content that a local file names by the extension of its name: .mcmod,
  /// .mcpack, .mcaddon or .mcworld; null for any other name.
  public static AssetType? TypeOfName(string path) {
    foreach (AssetType type in (AssetType[])[
        AssetType.Mcmod, AssetType.Mcpack, AssetType.Mcaddon, AssetType.Mcworld]) {
      if (path.EndsWith($".{type.ToToml()}", StringComparison.OrdinalIgnoreCase)) {
        return type;
      }
    }

    return null;
  }

  /// Whether an archive is a LeviMC package: it has lip.toml or tooth.json at its root.
  public static bool IsPackage(ISource source) =>
      source.Keys.Any(k => k is PackageFormat.FileName or ToothCompat.ToothFileName);

  /// The content package of the files of source, named name (the name of its file without its
  /// last extension, or of its directory): of the type given, or, without one, of the first type
  /// that the rules of prot/lip-package.7.scd, "Local paths" read of it. Null when it is no
  /// content, or not content of the type given.
  public static async Task<LocalContentPackage?> Read(
      ISource source, string name, AssetType? type = null) {
    BedrockContent.AssetFiles files = new(source, [.. source.Keys.Select(k => (k, k))]);
    LocalContentPackage? Of(AssetType found, string key, SemVersion version) {
      string id = InternalPackages.ContentId(found, key);
      if (Golang.Module.CheckPath(id) is Exception error) {
        RunTrace.Write("archive", $"{name}: {id} is not a valid package id: {error.Message}");
        return null;
      }

      return new LocalContentPackage(found, id, version, ContentFileName(name, found));
    }

    if (type is null or AssetType.Mcmod && await ReadMod(source) is { } mod) {
      if (Of(AssetType.Mcmod, mod.Name, mod.Version) is { } package) {
        return package;
      }
    }

    if (type == AssetType.Mcmod) {
      return null;
    }

    if (type is null or AssetType.Mcworld && BedrockContent.FindWorld(files) is string world) {
      string levelName = (await BedrockContent.ReadLevelNameOf(files, world))?.Trim() ?? "";
      return Of(
          AssetType.Mcworld, InternalPackages.Slug(levelName.Length > 0 ? levelName : name),
          new SemVersion(0, 0, 0));
    }

    if (type == AssetType.Mcworld) {
      return null;
    }

    if (type is null && await BedrockContent.ReadPack(files, "") is { } root) {
      return Of(AssetType.Mcpack, root.Id, VersionOf(root.Version));
    }

    if (type == AssetType.Mcpack) {
      return await BedrockContent.FindPack(files) is { } only
          ? Of(AssetType.Mcpack, only.Pack.Id, VersionOf(only.Pack.Version))
          : null;
    }

    IReadOnlyList<(BedrockPack Pack, bool InFile)> packs =
        await BedrockContent.ReadAddonPacks(files);
    LocalContentPackage? Addon() => packs.Count == 0
        ? null
        : Of(AssetType.Mcaddon, InternalPackages.Slug(name), packs
            .Select(p => VersionOf(p.Pack.Version))
            .Max(SemVersion.PrecedenceComparer)!);
    if (type == AssetType.Mcaddon || packs.Count >= 2 || packs.Any(p => p.InFile)) {
      return Addon();
    }

    if (await BedrockContent.FindPack(files) is { } pack) {
      return Of(AssetType.Mcpack, pack.Pack.Id, VersionOf(pack.Pack.Version));
    }

    return Addon();
  }

  /// The mod of an archive: the mod name and the version of the mod manifest at its root; null
  /// when it has none.
  private static async Task<(string Name, SemVersion Version)?> ReadMod(ISource source) {
    if (!source.Keys.Contains(PackageFormat.ModManifestFileName)) {
      return null;
    }

    try {
      await using Stream stream = await source.OpenRead(PackageFormat.ModManifestFileName);
      using MemoryStream memory = new();
      await stream.CopyToAsync(memory);
      using JsonDocument json = PackageFileParser.ParseJson(
          memory.ToArray(), PackageFormat.ModManifestFileName);
      if (ModManifest.ReadName(json.RootElement, out _) is not string name) {
        return null;
      }

      SemVersion version = json.RootElement.TryGetProperty("version", out JsonElement value)
          ? VersionOf(JsonNode.Parse(value.GetRawText()))
          : new SemVersion(0, 0, 0);
      return (name, version);
    }
    catch (PackageFormatException) {
      return null;
    }
  }

  /// The version of a member (prot/lip-package.7.scd, "Content packages"): a.b.c of an array of
  /// three non-negative integers, a version of a string, otherwise 0.0.0.
  public static SemVersion VersionOf(JsonNode? value) {
    if (value is JsonArray { Count: 3 } array) {
      ulong[] numbers = new ulong[3];
      for (int i = 0; i < 3; i++) {
        if (array[i] is not JsonValue number || !number.TryGetValue(out ulong n)) {
          return new SemVersion(0, 0, 0);
        }

        numbers[i] = n;
      }

      if (numbers.All(n => n <= int.MaxValue)) {
        return new SemVersion((int)numbers[0], (int)numbers[1], (int)numbers[2]);
      }
    }

    return value is JsonValue text && text.TryGetValue(out string? s)
        && SemVersion.TryParse(s, SemVersionStyles.Strict, out SemVersion? parsed)
            ? parsed
            : new SemVersion(0, 0, 0);
  }

  /// The name of the content file of content named name: name.type, with each '\', '*', '?' and
  /// '[' replaced by '_', and "content" for an empty name.
  public static string ContentFileName(string name, AssetType type) {
    StringBuilder file = new();
    foreach (char c in name) {
      file.Append(c is '\\' or '*' or '?' or '[' ? '_' : c);
    }

    return $"{(file.Length == 0 ? "content" : file.ToString())}.{type.ToToml()}";
  }

  /// The archive of a content package: its package file and its content file, whose bytes are
  /// content.
  public static byte[] Archive(LocalContentPackage package, byte[] content) {
    using MemoryStream stream = new();
    using (ZipArchive zip = new(stream, ZipArchiveMode.Create, leaveOpen: true)) {
      Write(zip, PackageFormat.FileName, Encoding.UTF8.GetBytes(package.PackageFile),
          CompressionLevel.Optimal);
      Write(zip, package.ContentFile, content, CompressionLevel.NoCompression);
    }

    return stream.ToArray();
  }

  /// A ZIP archive of the files of a source, each at its key, in ordinal order.
  public static async Task<byte[]> Zip(ISource source) {
    using MemoryStream stream = new();
    using (ZipArchive zip = new(stream, ZipArchiveMode.Create, leaveOpen: true)) {
      foreach (string key in source.Keys.Order(StringComparer.Ordinal)) {
        await using Stream file = await source.OpenRead(key);
        using MemoryStream content = new();
        await file.CopyToAsync(content);
        Write(zip, key, content.ToArray(), CompressionLevel.Optimal);
      }
    }

    return stream.ToArray();
  }

  private static void Write(ZipArchive zip, string path, byte[] content, CompressionLevel level) {
    ZipArchiveEntry entry = zip.CreateEntry(path, level);
    entry.LastWriteTime = _entryTime;
    // A regular file of mode 0644, as ZipValidator requires of the archives of packages.
    entry.ExternalAttributes = 0x81A4 << 16;
    using Stream stream = entry.Open();
    stream.Write(content);
  }
}
