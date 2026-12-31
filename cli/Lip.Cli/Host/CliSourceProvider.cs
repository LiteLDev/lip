using System.IO.Abstractions;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Cli.Internal;
using Lip.Cli.Modules.CurseForge;
using Lip.Sdk;
using Lip.Sdk.Host;
using Lip.Sdk.Ids;
using Semver;

namespace Lip.Cli.Host;

/// Host ISourceProvider for the lip CLI: resolves CurseForge projects (curseforge.com/&lt;id&gt;)
/// and local content packages (.mcmod, .mcpack, .mcaddon, .mcworld, or directories/ZIPs holding
/// LeviMC/Bedrock content) per protocol/lip-package.7.scd and protocol/lip-sdk.3.scd.
internal sealed class CliSourceProvider(
    IFileSystem fileSystem,
    IEnvironment environment,
    string apiKey) : ISourceProvider {
  private readonly IFileSystem _fs = fileSystem;
  private readonly IEnvironment _environment = environment;
  private readonly string _apiKey = apiKey ?? "";

  public bool HandlesLocation(string location) => CurseForgeApi.IsRepository(location);

  public async Task<IReadOnlyList<ProvidedVersion>> ListVersionsAsync(
      SourceQuery query, CancellationToken cancellationToken) {
    cancellationToken.ThrowIfCancellationRequested();
    CurseForgeApi project = await LoadProjectAsync(query.Location, cancellationToken);
    return [.. project.Versions.Select(v => new ProvidedVersion(v.ToString()))];
  }

  public async Task<ProvidedPackage> ReadPackageAsync(
      SourceQuery query, string version, CancellationToken cancellationToken) {
    cancellationToken.ThrowIfCancellationRequested();
    CurseForgeApi project = await LoadProjectAsync(query.Location, cancellationToken);
    if (!SemVersion.TryParse(version, SemVersionStyles.Strict, out SemVersion? sv)
        || project.PackageFile(sv) is not { } json) {
      throw new LipException(
          ErrorCodes.PkgVersionNotFound,
          $"CurseForge project '{query.Location}' has no version '{version}'.");
    }

    byte[] toml = TomlJson.SerializeToUtf8Bytes(json);
    return new ProvidedPackage(toml, Archive: null, LocalStore: false);
  }

  public async Task<ProvidedPackage?> ReadLocalAsync(
      string path, string side, string platform, CancellationToken cancellationToken) {
    cancellationToken.ThrowIfCancellationRequested();
    string full = _fs.Path.TrimEndingDirectorySeparator(_fs.Path.GetFullPath(path));

    SpoolDirectory spool = new(_fs, _environment.CacheDir);

    if (_fs.Directory.Exists(full)) {
      string name = _fs.Path.GetFileName(full);
      // A mod, a world or a pack at the root decides what the directory is.
      ContentSniffer.DetectedContent? detected = await ContentSniffer.ReadAsync(
          new DirectoryArchiveReader(_fs, full, topLevelOnly: true), name, forcedType: null,
          cancellationToken);
      DirectoryArchiveReader? reader = null;
      if (detected is null) {
        reader = new DirectoryArchiveReader(_fs, full);
        detected = await ContentSniffer.ReadAsync(
            reader, name, forcedType: null, cancellationToken, spool);
        if (detected is null) {
          return null;
        }
      }

      byte[] manifest = ContentSniffer.BuildManifest(
          detected.Id, detected.Version, detected.Type, detected.ContentFileName, side, platform);
      return new ProvidedPackage(
          manifest,
          new SingleFileArchiveReader(detected.ContentFileName, async ct => {
            SpoolStream content = new(spool);
            try {
              await ContentSniffer.ZipReaderAsync(
                  reader ?? new DirectoryArchiveReader(_fs, full), content, ct);
              content.Position = 0;
              return new SharedContent(content);
            }
            catch {
              await content.DisposeAsync();
              throw;
            }
          }),
          LocalStore: true,
          ContentType: detected.Type,
          Name: name);
    }

    if (!_fs.File.Exists(full)) {
      return null;
    }

    string? forcedType = ContentSniffer.TypeOfExtension(full);
    Stream source = _fs.File.OpenRead(full);
    ZipArchiveReader zipReader;
    try {
      zipReader = ZipArchiveReader.Open(source, path);
    }
    catch (LipException) {
      return null;
    }

    // The file stays open until the archive returned is disposed, so that what is installed
    // is what was read here.
    using (zipReader) {
      string fileName = _fs.Path.GetFileName(full);
      int dot = fileName.LastIndexOf('.');
      string name = dot > 0 ? fileName[..dot] : fileName;
      ContentSniffer.DetectedContent? detected;
      try {
        detected = await ContentSniffer.ReadAsync(
            zipReader, name, forcedType, cancellationToken, spool);
      }
      catch (LipException) {
        return null;
      }

      if (detected is null) {
        return null;
      }

      byte[] manifest = ContentSniffer.BuildManifest(
          detected.Id, detected.Version, detected.Type, detected.ContentFileName, side, platform);
      return new ProvidedPackage(
          manifest,
          new SingleFileArchiveReader(detected.ContentFileName, zipReader.ShareWhole()),
          LocalStore: true,
          ContentType: detected.Type,
          Name: name);
    }
  }

  private async Task<CurseForgeApi> LoadProjectAsync(string location, CancellationToken ct) {
    string projectId = CurseForgeApi.ProjectId(location);
    if (_apiKey.Length == 0) {
      throw new LipException(
          ErrorCodes.PkgDownloadFailed,
          "This build has no CurseForge API key, so it cannot read"
          + $" {CurseForgeApi.ApiUrl}/mods/{projectId}.");
    }

    return await CurseForgeApi.LoadShared(
        location, _apiKey, _environment, TimeSpan.FromSeconds(30),
        (url, ex) => new LipException(
            ErrorCodes.PkgDownloadFailed, $"Could not read {url} of CurseForge.", ex),
        ct);
  }
}

/// Content sniffing and synthetic package manifest generation for LeviMC content packages
/// (protocol/lip-package.7.scd, "Content packages", "Local paths").
internal static class ContentSniffer {
  private static readonly DateTimeOffset s_entryTime = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
  private static readonly string[] s_reservedNames = [
    "con", "prn", "aux", "nul",
    "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
    "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9",
  ];

  public sealed record DetectedContent(string Type, string Id, string Version, string ContentFileName);

  public static string? TypeOfExtension(string path) {
    foreach (string ext in (string[])["mcmod", "mcpack", "mcaddon", "mcworld"]) {
      if (path.EndsWith("." + ext, StringComparison.OrdinalIgnoreCase)) {
        return ext;
      }
    }

    return null;
  }

  public static async Task<DetectedContent?> ReadAsync(
      IArchiveReader reader, string name, string? forcedType, CancellationToken ct,
      SpoolDirectory? spool = null) {
    DetectedContent? Make(string foundType, string key, SemVersion version) {
      string id = $"levimc.internal/{foundType}/{key}";
      return Ids.IsValidId(id)
          ? new DetectedContent(foundType, id, version.ToString(), ContentFileName(name, foundType))
          : null;
    }

    if (forcedType is null or "mcmod" && await ReadModAsync(reader, ct) is { } mod) {
      if (Make("mcmod", mod.Name, mod.Version) is { } pkg) {
        return pkg;
      }
    }

    if (forcedType == "mcmod") {
      return null;
    }

    IReadOnlyList<string> files = reader.Files();
    if (forcedType is null or "mcworld" && CliAssetHandler.FindWorld(files) is { } world) {
      string prefix = world == "" ? "" : world + "/";
      string levelName = (await CliAssetHandler.ReadLevelNameFromArchiveAsync(
          reader, prefix + "levelname.txt", ct))?.Trim() ?? "";
      return Make("mcworld", Slug(levelName.Length > 0 ? levelName : name), new SemVersion(0, 0, 0));
    }

    if (forcedType == "mcworld") {
      return null;
    }

    if (forcedType is null && await CliAssetHandler.ReadPackAsync(reader, "", ct) is { } rootPack) {
      return Make("mcpack", rootPack.Id, VersionOf(rootPack.Version));
    }

    if (forcedType == "mcpack") {
      return await CliAssetHandler.FindPackAsync(reader, ct) is { } only
          ? Make("mcpack", only.Pack.Id, VersionOf(only.Pack.Version))
          : null;
    }

    List<(CliAssetHandler.BedrockPack Pack, bool InFile)> addonPacks =
        await ReadAddonPacksAsync(reader, spool, ct);
    DetectedContent? Addon() => addonPacks.Count == 0
        ? null
        : Make("mcaddon", Slug(name), addonPacks
            .Select(p => VersionOf(p.Pack.Version))
            .Max(SemVersion.PrecedenceComparer)!);
    if (forcedType == "mcaddon" || addonPacks.Count >= 2 || addonPacks.Any(p => p.InFile)) {
      return Addon();
    }

    if (await CliAssetHandler.FindPackAsync(reader, ct) is { } singlePack) {
      return Make("mcpack", singlePack.Pack.Id, VersionOf(singlePack.Pack.Version));
    }

    return Addon();
  }

  public static byte[] BuildManifest(
      string id, string version, string assetType, string contentFileName,
      string side, string platform) {
    JsonObject entry = new() {
      ["side"] = side,
      ["platform"] = platform,
      ["assets"] = new JsonArray(new JsonObject {
        ["type"] = assetType,
        ["src"] = EscapeScriban(contentFileName),
      }),
    };
    JsonObject doc = new() {
      ["format"] = 4,
      ["id"] = id,
      ["version"] = version,
      ["variants"] = new JsonObject { [""] = new JsonArray(entry) },
    };
    return Encoding.UTF8.GetBytes(TomlJson.Serialize(doc));
  }

  /// Writes a ZIP archive of the files of reader to destination, which must be seekable: the
  /// same files give the same bytes.
  public static async Task ZipReaderAsync(
      IArchiveReader reader, Stream destination, CancellationToken ct) {
    using ZipArchive zip = new(destination, ZipArchiveMode.Create, leaveOpen: true);
    byte[] buffer = new byte[ArchiveStreams.BufferSize];
    foreach (string key in reader.Files().Order(StringComparer.Ordinal)) {
      ct.ThrowIfCancellationRequested();
      await using Stream content = await reader.OpenContentAsync(key, ct);
      ZipArchiveEntry entry = zip.CreateEntry(key, CompressionLevel.Optimal);
      entry.LastWriteTime = s_entryTime;
      entry.ExternalAttributes = 0x81A4 << 16;
      using Stream s = entry.Open();
      // Compressed bytes may depend on how writes are split, so every chunk but the last is full.
      int read;
      do {
        read = await content.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct);
        if (read > 0) {
          s.Write(buffer, 0, read);
        }
      }
      while (read == buffer.Length);
    }
  }

  private static async Task<(string Name, SemVersion Version)?> ReadModAsync(
      IArchiveReader reader, CancellationToken ct) {
    if (!reader.Files().Contains(CliAssetHandler.ManifestFileName, StringComparer.Ordinal)) {
      return null;
    }

    try {
      byte[] bytes = await reader.ReadAllAsync(CliAssetHandler.ManifestFileName, ct);
      ReadOnlyMemory<byte> mem = bytes;
      if (mem.Span.StartsWith(Encoding.UTF8.Preamble)) {
        mem = mem[Encoding.UTF8.Preamble.Length..];
      }

      using JsonDocument json = JsonDocument.Parse(mem, new JsonDocumentOptions {
        AllowDuplicateProperties = false,
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
      });
      if (CliAssetHandler.ReadModNameOrNull(json.RootElement) is not { } modName) {
        return null;
      }

      SemVersion version = json.RootElement.TryGetProperty("version", out JsonElement value)
          ? VersionOf(JsonNode.Parse(value.GetRawText()))
          : new SemVersion(0, 0, 0);
      return (modName, version);
    }
    catch (JsonException) {
      return null;
    }
  }

  private static async Task<List<(CliAssetHandler.BedrockPack Pack, bool InFile)>> ReadAddonPacksAsync(
      IArchiveReader reader, SpoolDirectory? spool, CancellationToken ct) {
    List<(CliAssetHandler.BedrockPack, bool)> found = [];
    IReadOnlyList<string> files = reader.Files();
    foreach (string path in files
        .Where(f => f.EndsWith(".mcpack", StringComparison.OrdinalIgnoreCase))
        .OrderBy(f => f, StringComparer.Ordinal)) {
      try {
        using ZipArchiveReader nested =
            await ZipArchiveReader.OpenNestedAsync(reader, path, spool, detach: false, ct);
        if (await CliAssetHandler.FindPackAsync(nested, ct) is { } pack) {
          found.Add((pack.Pack, true));
        }
      }
      catch (LipException ex) when (ex.Code == ErrorCodes.PkgInvalidPackage) {
        // Not an archive of a pack.
      }
    }

    List<string> packDirs = [];
    foreach (string dir in CliAssetHandler.ManifestDirectories(files)
        .Where(d => d != "")
        .OrderBy(d => d.Count(c => c == '/'))
        .ThenBy(d => d, StringComparer.Ordinal)) {
      if (packDirs.Any(p => dir.StartsWith(p + "/", StringComparison.Ordinal))) {
        continue;
      }

      if (await CliAssetHandler.ReadPackAsync(reader, dir, ct) is { } pack) {
        packDirs.Add(dir);
        found.Add((pack, false));
      }
    }

    return found;
  }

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

  public static string ContentFileName(string name, string type) {
    StringBuilder file = new();
    foreach (char c in name) {
      file.Append(c is '\\' or '*' or '?' or '[' ? '_' : c);
    }

    return $"{(file.Length == 0 ? "content" : file.ToString())}.{type}";
  }

  public static string Slug(string text) {
    StringBuilder slug = new();
    foreach (char c in text) {
      char lower = char.IsAsciiLetterUpper(c) ? (char)(c | 0x20) : c;
      if (lower is (>= 'a' and <= 'z') or (>= '0' and <= '9')) {
        slug.Append(lower);
      } else if (slug.Length > 0 && slug[^1] != '-') {
        slug.Append('-');
      }
    }

    string result = slug.ToString().Trim('-');
    if (result.Length == 0) {
      return "content";
    }

    bool majorVersion = result.Length > 1 && result[0] == 'v' && result[1..].All(char.IsAsciiDigit);
    return majorVersion || s_reservedNames.Contains(result) ? result + "-" : result;
  }

  private static string EscapeScriban(string text) =>
      text.Replace("{{", "{{\"{{\"}}", StringComparison.Ordinal);
}
