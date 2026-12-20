using System.Collections.Concurrent;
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
  private readonly ConcurrentDictionary<string, Lazy<Task<CurseForgeApi>>> _projects =
      new(StringComparer.OrdinalIgnoreCase);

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

    if (_fs.Directory.Exists(full)) {
      using DirectoryArchiveReader reader = new(_fs, full);
      string name = _fs.Path.GetFileName(full);
      ContentSniffer.DetectedContent? detected =
          await ContentSniffer.ReadAsync(reader, name, forcedType: null, cancellationToken);
      if (detected is null) {
        return null;
      }

      byte[] contentZip = await ContentSniffer.ZipReaderAsync(reader, cancellationToken);
      byte[] manifest = ContentSniffer.BuildManifest(
          detected.Id, detected.Version, detected.Type, detected.ContentFileName, side, platform);
      return new ProvidedPackage(
          manifest,
          new SingleFileArchiveReader(detected.ContentFileName, contentZip),
          LocalStore: true,
          ContentType: detected.Type,
          Name: name);
    }

    if (!_fs.File.Exists(full)) {
      return null;
    }

    string? forcedType = ContentSniffer.TypeOfExtension(full);
    byte[] rawBytes = await _fs.File.ReadAllBytesAsync(full, cancellationToken);
    ZipArchiveReader zipReader;
    try {
      zipReader = ZipArchiveReader.FromBytes(rawBytes, path);
    }
    catch (LipException) {
      return null;
    }

    using (zipReader) {
      string fileName = _fs.Path.GetFileName(full);
      int dot = fileName.LastIndexOf('.');
      string name = dot > 0 ? fileName[..dot] : fileName;
      ContentSniffer.DetectedContent? detected =
          await ContentSniffer.ReadAsync(zipReader, name, forcedType, cancellationToken);
      if (detected is null) {
        return null;
      }

      byte[] manifest = ContentSniffer.BuildManifest(
          detected.Id, detected.Version, detected.Type, detected.ContentFileName, side, platform);
      return new ProvidedPackage(
          manifest,
          new SingleFileArchiveReader(detected.ContentFileName, rawBytes),
          LocalStore: true,
          ContentType: detected.Type,
          Name: name);
    }
  }

  private async Task<CurseForgeApi> LoadProjectAsync(string location, CancellationToken ct) {
    string projectId = CurseForgeApi.ProjectId(location);
    Lazy<Task<CurseForgeApi>> lazy = _projects.GetOrAdd(
        projectId,
        _ => new(() => CurseForgeApi.Load(
            location, url => CurseForgeApi.Get(url, _apiKey, _environment, ct))));
    try {
      return await lazy.Value;
    }
    catch {
      _projects.TryRemove(new KeyValuePair<string, Lazy<Task<CurseForgeApi>>>(projectId, lazy));
      throw;
    }
  }

  private sealed class SingleFileArchiveReader(string fileName, byte[] content) : IArchiveReader {
    private readonly IReadOnlyList<string> _files = [fileName];

    public IReadOnlyList<string> Files() => _files;

    public Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default) {
      cancellationToken.ThrowIfCancellationRequested();
      return string.Equals(file, fileName, StringComparison.Ordinal)
          ? Task.FromResult(content)
          : throw new FileNotFoundException($"Archive has no file '{file}'.");
    }

    public void Dispose() { }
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
      IArchiveReader reader, string name, string? forcedType, CancellationToken ct) {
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
        await ReadAddonPacksAsync(reader, ct);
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

  public static async Task<byte[]> ZipReaderAsync(IArchiveReader reader, CancellationToken ct) {
    using MemoryStream ms = new();
    using (ZipArchive zip = new(ms, ZipArchiveMode.Create, leaveOpen: true)) {
      foreach (string key in reader.Files().Order(StringComparer.Ordinal)) {
        ct.ThrowIfCancellationRequested();
        byte[] content = await reader.OpenAsync(key, ct);
        ZipArchiveEntry entry = zip.CreateEntry(key, CompressionLevel.Optimal);
        entry.LastWriteTime = s_entryTime;
        entry.ExternalAttributes = 0x81A4 << 16;
        using Stream s = entry.Open();
        s.Write(content);
      }
    }

    return ms.ToArray();
  }

  private static async Task<(string Name, SemVersion Version)?> ReadModAsync(
      IArchiveReader reader, CancellationToken ct) {
    if (!reader.Files().Contains(CliAssetHandler.ManifestFileName, StringComparer.Ordinal)) {
      return null;
    }

    try {
      byte[] bytes = await reader.OpenAsync(CliAssetHandler.ManifestFileName, ct);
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
      IArchiveReader reader, CancellationToken ct) {
    List<(CliAssetHandler.BedrockPack, bool)> found = [];
    IReadOnlyList<string> files = reader.Files();
    foreach (string path in files
        .Where(f => f.EndsWith(".mcpack", StringComparison.OrdinalIgnoreCase))
        .OrderBy(f => f, StringComparer.Ordinal)) {
      byte[] bytes = await reader.OpenAsync(path, ct);
      ZipArchiveReader nested;
      try {
        nested = ZipArchiveReader.FromBytes(bytes, path);
      }
      catch (LipException) {
        continue;
      }

      using (nested) {
        if (await CliAssetHandler.FindPackAsync(nested, ct) is { } pack) {
          found.Add((pack.Pack, true));
        }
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
