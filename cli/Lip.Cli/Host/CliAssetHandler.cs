using System.IO.Abstractions;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Lip.Cli.Internal;
using Lip.Cli.Modules.ModConfig;
using Lip.Cli.Modules.ServerFiles;
using Lip.Sdk;
using Lip.Sdk.Host;
using Lip.Sdk.Ids;
using Semver;

namespace Lip.Cli.Host;

/// Host IAssetHandler for the lip CLI: handles "mcmod", "mcpack", "mcaddon" and "mcworld"
/// assets, activates Bedrock packs in FinalizeAssetsAsync, and discovers unowned mods/packs/worlds
/// in ScanUnownedAsync (protocol/lip-workspace.7.scd, "Bedrock content", "Adoption"; protocol/lip-sdk.3.scd).
internal sealed partial class CliAssetHandler(
    IFileSystem fileSystem, string? cacheDir = null) : IAssetHandler {
  public const string ModsDirectory = "mods";
  public const string BehaviorPacksDirectory = "behavior_packs";
  public const string ResourcePacksDirectory = "resource_packs";
  public const string WorldsDirectory = "worlds";
  public const string ManifestFileName = "manifest.json";
  public const string BehaviorPackList = "world_behavior_packs.json";
  public const string ResourcePackList = "world_resource_packs.json";
  public const string ServerPropertiesFile = "server.properties";
  public const string DefaultLevelName = "Bedrock level";

  private const string LevelDat = "level.dat";
  private const string LevelNameFile = "levelname.txt";

  private static readonly JsonDocumentOptions s_strictJson = new() {
    AllowDuplicateProperties = false,
    AllowTrailingCommas = false,
    CommentHandling = JsonCommentHandling.Disallow,
  };

  private readonly IFileSystem _fs = fileSystem;
  private readonly string? _cacheDir = cacheDir;

  public bool Handles(string assetType) =>
      assetType is "mcmod" or "mcpack" or "mcaddon" or "mcworld";

  public async Task<AssetPlanResult> PlanInstallAsync(
      AssetPlanRequest request,
      CancellationToken cancellationToken) {
    cancellationToken.ThrowIfCancellationRequested();
    return request.AssetType switch {
      "mcmod" => await PlanMcmodAsync(request, cancellationToken),
      "mcpack" => await PlanMcpackAsync(request, cancellationToken),
      "mcaddon" => await PlanMcaddonAsync(request, cancellationToken),
      "mcworld" => await PlanMcworldAsync(request, cancellationToken),
      _ => throw new LipException(
          ErrorCodes.PkgUnsupportedAsset,
          $"Asset type \"{request.AssetType}\" is not supported by lip."),
    };
  }

  public Task<IReadOnlyList<FileWrite>> FinalizeAssetsAsync(
      AssetFinalizeRequest request,
      CancellationToken cancellationToken) {
    cancellationToken.ThrowIfCancellationRequested();
    List<BedrockPack> installedPacks = [];
    List<string> extraWorlds = [];
    foreach (PackageAssetState pkg in request.Installed) {
      installedPacks.AddRange(ReadInstalledPacks(pkg));
      extraWorlds.AddRange(ReadWorlds(pkg));
    }

    List<BedrockPack> uninstalledPacks = [];
    foreach (PackageAssetState pkg in request.Uninstalled) {
      uninstalledPacks.AddRange(ReadUninstalledPacks(pkg));
    }

    if (installedPacks.Count == 0 && uninstalledPacks.Count == 0) {
      return Task.FromResult<IReadOnlyList<FileWrite>>([]);
    }

    List<string> worlds = [$"{WorldsDirectory}/{ReadLevelName(request.Workspace)}"];
    foreach (string world in extraWorlds) {
      if (!worlds.Contains(world, StringComparer.OrdinalIgnoreCase)) {
        worlds.Add(world);
      }
    }

    List<FileWrite> writes = [];
    foreach (string world in worlds) {
      foreach (bool behavior in new[] { true, false }) {
        cancellationToken.ThrowIfCancellationRequested();
        if (BuildPackListWrite(
            request.Workspace, world, behavior, request.Installed, uninstalledPacks) is { } fw) {
          writes.Add(fw);
        }
      }
    }

    return Task.FromResult<IReadOnlyList<FileWrite>>(writes);
  }

  public async Task<IReadOnlyList<AdoptedContent>> ScanUnownedAsync(
      UnownedScanRequest request,
      CancellationToken cancellationToken) {
    cancellationToken.ThrowIfCancellationRequested();
    string root = _fs.Path.GetFullPath(request.Workspace);
    List<string> owned = [.. request.Installed.SelectMany(p => p.Files)];
    HashSet<string> ownedDirectories = ServerFileRecord.DirectoriesOf(owned);
    HashSet<string> identities = new(
        request.Installed.Select(p => Ids.PackageKey(p.Identity)), StringComparer.Ordinal);
    List<AdoptedContent> adopted = [];
    Func<string, bool>? holdsServerFiles = null;

    // A directory that holds a file of the server is not adopted; which those are is read only
    // when some directory may be.
    bool IsServers(string directory) => (holdsServerFiles ??= ServerFileRecord.HoldsServerFiles(
        _fs, root, _cacheDir ?? Invocation.Current.Environment.CacheDir, owned))(directory);

    // 1. Mods under mods/<m>/
    foreach (string mod in Subdirectories(root, ModsDirectory)) {
      cancellationToken.ThrowIfCancellationRequested();
      string directory = $"{ModsDirectory}/{mod}";
      if (ownedDirectories.Contains(directory) || IsServers(directory)) {
        continue;
      }

      string full = Full(root, directory);
      using DirectoryArchiveReader reader = new(_fs, full, topLevelOnly: true);
      if (await ContentSniffer.ReadAsync(reader, mod, "mcmod", cancellationToken) is { } content
          && identities.Add(Ids.PackageKey(content.Id))) {
        byte[] manifest = ContentSniffer.BuildManifest(
            content.Id, content.Version, "mcmod", content.ContentFileName,
            request.Side, request.Platform);
        List<string> files = [.. FilesBelow(root, directory)];
        adopted.Add(new AdoptedContent(
            content.Id, content.Version, mod, "mcmod", mod, manifest,
            full, content.ContentFileName, files));
      }
    }

    // 2. Packs under behavior_packs/<d>/ and resource_packs/<d>/, grouped by pack id in the
    // order of their first directory.
    List<(string Name, List<string> Directories)> packs = [];
    Dictionary<string, List<string>> packDirectories = new(StringComparer.Ordinal);
    foreach (string kind in (string[])[BehaviorPacksDirectory, ResourcePacksDirectory]) {
      foreach (string name in Subdirectories(root, kind)) {
        string directory = $"{kind}/{name}";
        if (ownedDirectories.Contains(directory) || IsServers(directory)
            || ReadPackIdFromDisk(root, directory) is not string packId) {
          continue;
        }

        if (!packDirectories.TryGetValue(packId, out List<string>? directories)) {
          packDirectories[packId] = directories = [];
          packs.Add((name, directories));
        }

        directories.Add(directory);
      }
    }

    foreach ((string name, List<string> directories) in packs) {
      cancellationToken.ThrowIfCancellationRequested();
      string full = Full(root, directories[0]);
      using DirectoryArchiveReader reader = RootReader(full, ManifestFileName);
      if (await ContentSniffer.ReadAsync(reader, name, "mcpack", cancellationToken) is { } content
          && identities.Add(Ids.PackageKey(content.Id))) {
        byte[] manifest = ContentSniffer.BuildManifest(
            content.Id, content.Version, "mcpack", content.ContentFileName,
            request.Side, request.Platform);
        List<string> files = [.. directories.SelectMany(d => FilesBelow(root, d))];
        adopted.Add(new AdoptedContent(
            content.Id, content.Version, name, "mcpack", name, manifest,
            full, content.ContentFileName, files));
      }
    }

    // 3. Worlds under worlds/<d>/
    foreach (string world in Subdirectories(root, WorldsDirectory)) {
      cancellationToken.ThrowIfCancellationRequested();
      string directory = $"{WorldsDirectory}/{world}";
      if (!_fs.File.Exists(Full(root, $"{directory}/{LevelDat}")) || IsServers(directory)) {
        continue;
      }

      // The identity of a world follows from its root alone: its directories are not walked.
      string full = Full(root, directory);
      using DirectoryArchiveReader reader = RootReader(full, LevelDat);
      if (await ContentSniffer.ReadAsync(reader, world, "mcworld", cancellationToken) is { } content
          && identities.Add(Ids.PackageKey(content.Id))) {
        byte[] manifest = ContentSniffer.BuildManifest(
            content.Id, content.Version, "mcworld", content.ContentFileName,
            request.Side, request.Platform);
        Dictionary<string, JsonElement> assetData = new(StringComparer.Ordinal) {
          ["mcworld"] = SerializeWorldState([directory]),
        };
        adopted.Add(new AdoptedContent(
            content.Id, content.Version, world, "mcworld", world, manifest,
            full, content.ContentFileName, [], assetData));
      }
    }

    return adopted;
  }

  /// The files at the root of a directory, which decide what content it is when the file
  /// marker is among them; every file below it otherwise, as when a file system that ignores
  /// case found marker under another spelling.
  private DirectoryArchiveReader RootReader(string full, string marker) {
    DirectoryArchiveReader reader = new(_fs, full, topLevelOnly: true);
    return reader.Files().Contains(marker, StringComparer.Ordinal)
        ? reader
        : new DirectoryArchiveReader(_fs, full);
  }

  private async Task<AssetPlanResult> PlanMcmodAsync(
      AssetPlanRequest request, CancellationToken ct) {
    // LeviMC hosts reject a symlinked mods/ directory (protocol/lip-workspace.7.scd).
    string modsFull = _fs.Path.Join(request.Workspace, ModsDirectory);
    if (_fs.DirectoryInfo.New(modsFull).LinkTarget is { } target) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          $"The mods directory '{modsFull}' is a link to '{target}', but lip only installs into a"
          + " real directory.");
    }

    IReadOnlyList<string> files = request.Archive.Files();
    if (!files.Contains(ManifestFileName, StringComparer.Ordinal)) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          $"Cannot install {request.PackageIdentity} {request.PackageVersion}: its asset of type"
          + $" \"mcmod\" has no {ManifestFileName} at the root of its archive.");
    }

    byte[] manifestBytes = await request.Archive.OpenAsync(ManifestFileName, ct);
    string modName = ReadModName(manifestBytes, request.PackageIdentity, request.PackageVersion);

    List<string> existingMods = [];
    if (request.ExistingState is { ValueKind: JsonValueKind.Object } prev
        && prev.TryGetProperty("mods", out JsonElement modsEl)
        && modsEl.ValueKind == JsonValueKind.Array) {
      foreach (JsonElement m in modsEl.EnumerateArray()) {
        if (m.ValueKind == JsonValueKind.String && m.GetString() is { } existing) {
          if (string.Equals(existing, modName, StringComparison.OrdinalIgnoreCase)) {
            throw new LipException(
                ErrorCodes.PkgOperationFailed,
                $"Cannot install {request.PackageIdentity} {request.PackageVersion}: multiple"
                + $" assets of type \"mcmod\" have the same mod name '{modName}'.");
          }

          existingMods.Add(existing);
        }
      }
    }

    existingMods.Add(modName);
    List<PlannedWrite> writes = [
      .. files.Select(f => new PlannedWrite($"{ModsDirectory}/{modName}/{f}", SourceKey: f, Owned: true)),
    ];
    JsonObject stateObj = new() {
      ["mods"] = new JsonArray([.. existingMods.Select(m => (JsonNode)m)]),
    };
    using JsonDocument stateDoc = JsonDocument.Parse(stateObj.ToJsonString());
    return new AssetPlanResult(writes, stateDoc.RootElement.Clone());
  }

  private async Task<AssetPlanResult> PlanMcpackAsync(
      AssetPlanRequest request, CancellationToken ct) {
    (string Dir, BedrockPack Pack)? found = await FindPackAsync(request.Archive, ct);
    if (found is null) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          $"Cannot install {request.PackageIdentity} {request.PackageVersion}: asset of type"
          + " \"mcpack\" has no manifest.json of a pack.");
    }

    List<PlannedWrite> writes = [];
    List<BedrockPack> packs = ReadPacksFromState(request.ExistingState);
    AddPackWrites(request.Archive, null, found.Value.Dir, found.Value.Pack, writes, packs);
    return new AssetPlanResult(writes, SerializePacksState(packs));
  }

  private async Task<AssetPlanResult> PlanMcaddonAsync(
      AssetPlanRequest request, CancellationToken ct) {
    List<PlannedWrite> writes = [];
    List<BedrockPack> packs = ReadPacksFromState(request.ExistingState);
    int found = 0;

    IReadOnlyList<string> files = request.Archive.Files();
    foreach (string path in files
        .Where(f => f.EndsWith(".mcpack", StringComparison.OrdinalIgnoreCase))
        .OrderBy(f => f, StringComparer.Ordinal)) {
      byte[] bytes = await request.Archive.OpenAsync(path, ct);
      ZipArchiveReader nested = ZipArchiveReader.FromBytes(bytes, path);
      (string Dir, BedrockPack Pack)? pack = await FindPackAsync(nested, ct);
      if (pack is null) {
        nested.Dispose();
        throw new LipException(
            ErrorCodes.PkgOperationFailed,
            $"Cannot install {request.PackageIdentity} {request.PackageVersion}: asset of type"
            + $" \"mcaddon\" holds '{path}', which has no manifest.json of a pack.");
      }

      AddPackWrites(nested, nested, pack.Value.Dir, pack.Value.Pack, writes, packs);
      found++;
    }

    List<string> packDirs = [];
    foreach (string dir in ManifestDirectories(files)
        .Where(d => d != "")
        .OrderBy(d => d.Count(c => c == '/'))
        .ThenBy(d => d, StringComparer.Ordinal)) {
      if (packDirs.Any(p => dir.StartsWith(p + "/", StringComparison.Ordinal))) {
        continue;
      }

      if (await ReadPackAsync(request.Archive, dir, ct) is { } pack) {
        packDirs.Add(dir);
        AddPackWrites(request.Archive, null, dir, pack, writes, packs);
        found++;
      }
    }

    if (found == 0) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          $"Cannot install {request.PackageIdentity} {request.PackageVersion}: asset of type"
          + " \"mcaddon\" holds no pack.");
    }

    return new AssetPlanResult(writes, SerializePacksState(packs));
  }

  private async Task<AssetPlanResult> PlanMcworldAsync(
      AssetPlanRequest request, CancellationToken ct) {
    IReadOnlyList<string> files = request.Archive.Files();
    string? world = FindWorld(files);
    if (world is null) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          $"Cannot install {request.PackageIdentity} {request.PackageVersion}: asset of type"
          + " \"mcworld\" has no level.dat of a world.");
    }

    string prefix = world == "" ? "" : world + "/";
    string? levelName = await ReadLevelNameFromArchiveAsync(request.Archive, prefix + LevelNameFile, ct);
    bool isUrl = request.AssetHint.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
    string hint = isUrl
        ? request.AssetHint
        : request.AssetHint[(request.AssetHint.LastIndexOf('/') + 1)..];
    string worldName = ComputeWorldName(levelName, hint, isUrl);
    string directory = $"{WorldsDirectory}/{worldName}";

    List<string> worlds = ReadWorldsFromState(request.ExistingState);
    if (!worlds.Contains(directory, StringComparer.OrdinalIgnoreCase)) {
      worlds.Add(directory);
    }

    JsonElement state = SerializeWorldState(worlds);
    string fullDir = Full(request.Workspace, directory);
    if (_fs.Directory.Exists(fullDir) || _fs.File.Exists(fullDir)) {
      return new AssetPlanResult([], state);
    }

    List<PlannedWrite> writes = [
      .. files
          .Where(f => f.StartsWith(prefix, StringComparison.Ordinal))
          .Select(f => new PlannedWrite(
              $"{directory}/{f[prefix.Length..]}",
              SourceKey: f,
              Owned: false,
              SkipIfExists: true)),
    ];
    return new AssetPlanResult(writes, state);
  }

  private FileWrite? BuildPackListWrite(
      string root,
      string world,
      bool behavior,
      IReadOnlyList<PackageAssetState> installed,
      IReadOnlyList<BedrockPack> uninstalled) {
    bool OfKind(BedrockPack pack) => behavior ? pack.Behavior : pack.Resource;

    List<BedrockPack> allInstalled = [.. installed.SelectMany(ReadInstalledPacks).Where(OfKind)];
    HashSet<string> removed = new(
        uninstalled.Where(OfKind).Select(p => p.Id),
        StringComparer.OrdinalIgnoreCase);
    removed.ExceptWith(allInstalled.Select(p => p.Id));
    if (allInstalled.Count == 0 && removed.Count == 0) {
      return null;
    }

    string relative = $"{world}/{(behavior ? BehaviorPackList : ResourcePackList)}";
    string full = Full(root, relative);
    bool exists = _fs.File.Exists(full);
    JsonArray list;
    if (exists) {
      try {
        list = JsonConfigFile.Parse(_fs.File.ReadAllText(full)) as JsonArray
            ?? throw new JsonException("It does not hold a JSON array.");
      }
      catch (JsonException ex) {
        throw new LipException(
            ErrorCodes.PkgOperationFailed,
            $"lip cannot activate packs in '{relative}': it is not a JSON array ({ex.Message}).",
            ex);
      }
    } else {
      list = [];
    }

    string original = list.ToJsonString();
    static string? PackId(JsonNode? member) =>
        member is JsonObject o && o["pack_id"] is JsonValue v && v.TryGetValue(out string? id)
            ? id
            : null;

    for (int i = list.Count - 1; i >= 0; i--) {
      if (PackId(list[i]) is string id && removed.Contains(id)) {
        list.RemoveAt(i);
      }
    }

    foreach (PackageAssetState pkg in installed) {
      foreach (BedrockPack pack in ReadInstalledPacks(pkg)
          .Where(OfKind)
          .OrderBy(p => p.Id, StringComparer.Ordinal)) {
        JsonObject? member = list
            .OfType<JsonObject>()
            .FirstOrDefault(m => PackId(m) is string id
                && string.Equals(id, pack.Id, StringComparison.OrdinalIgnoreCase));
        if (member is not null) {
          member["version"] = pack.Version?.DeepClone();
        } else {
          list.Add((JsonNode)new JsonObject {
            ["pack_id"] = pack.Id,
            ["version"] = pack.Version?.DeepClone(),
          });
        }
      }
    }

    if (list.ToJsonString() == original && (exists || list.Count == 0)) {
      return null;
    }

    return new FileWrite(relative, Encoding.UTF8.GetBytes(JsonConfigFile.Serialize(list)));
  }

  private string ReadLevelName(string root) {
    string path = _fs.Path.Join(root, ServerPropertiesFile);
    if (!_fs.File.Exists(path)) {
      return DefaultLevelName;
    }

    string? value = ServerProperties.Parse(_fs.File.ReadAllText(path))
        .Find("level-name")?.Value.Trim();
    return string.IsNullOrEmpty(value) ? DefaultLevelName : value;
  }

  private static IReadOnlyList<BedrockPack> ReadInstalledPacks(PackageAssetState pkg) {
    List<BedrockPack> packs = [];
    if (pkg.AssetData is not null) {
      foreach (string key in (string[])["mcpack", "mcaddon"]) {
        if (pkg.AssetData.TryGetValue(key, out JsonElement el)) {
          packs.AddRange(ReadPacksFromState(el));
        }
      }
    }

    return packs;
  }

  private static IReadOnlyList<BedrockPack> ReadUninstalledPacks(PackageAssetState pkg) {
    if (!pkg.AssetTypes.Contains("mcpack", StringComparer.Ordinal)
        && !pkg.AssetTypes.Contains("mcaddon", StringComparer.Ordinal)) {
      return [];
    }

    Dictionary<string, (bool Behavior, bool Resource)> found = new(StringComparer.OrdinalIgnoreCase);
    List<string> order = [];
    foreach (string file in pkg.Files) {
      string[] segments = file.Replace('\\', '/').Split('/');
      if (segments.Length != 3
          || !string.Equals(segments[2], ManifestFileName, StringComparison.OrdinalIgnoreCase)) {
        continue;
      }

      bool behavior = string.Equals(segments[0], BehaviorPacksDirectory, StringComparison.OrdinalIgnoreCase);
      bool resource = string.Equals(segments[0], ResourcePacksDirectory, StringComparison.OrdinalIgnoreCase);
      if (!behavior && !resource) {
        continue;
      }

      string id = segments[1];
      if (!found.TryGetValue(id, out (bool Behavior, bool Resource) kinds)) {
        order.Add(id);
      }

      found[id] = (kinds.Behavior || behavior, kinds.Resource || resource);
    }

    return [.. order.Select(id => new BedrockPack(id, null, found[id].Behavior, found[id].Resource))];
  }

  private static IReadOnlyList<string> ReadWorlds(PackageAssetState pkg) =>
      pkg.AssetData is not null && pkg.AssetData.TryGetValue("mcworld", out JsonElement el)
          ? ReadWorldsFromState(el)
          : [];

  internal static string ReadModName(byte[] manifestBytes, string identity, string version) {
    ReadOnlyMemory<byte> bytes = manifestBytes;
    if (bytes.Span.StartsWith(Encoding.UTF8.Preamble)) {
      bytes = bytes[Encoding.UTF8.Preamble.Length..];
    }

    JsonDocument doc;
    try {
      doc = JsonDocument.Parse(bytes, s_strictJson);
    }
    catch (JsonException ex) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          $"Cannot install {identity} {version}: invalid {ManifestFileName}.", ex);
    }

    using (doc) {
      if (ReadModNameOrNull(doc.RootElement) is not { } name) {
        throw new LipException(
            ErrorCodes.PkgOperationFailed,
            $"Cannot install {identity} {version}: {ManifestFileName} must be a JSON object with a"
            + " valid \"name\".");
      }

      return name;
    }
  }

  internal static string? ReadModNameOrNull(JsonElement root) =>
      root.ValueKind == JsonValueKind.Object
      && root.TryGetProperty("name", out JsonElement name)
      && name.ValueKind == JsonValueKind.String
      && name.GetString() is { } text
      && ModNamePattern().IsMatch(text)
          ? text
          : null;

  internal static async Task<(string Dir, BedrockPack Pack)?> FindPackAsync(
      IArchiveReader archive, CancellationToken ct) {
    string? directory = ManifestDirectories(archive.Files())
        .OrderBy(d => d == "" ? 0 : d.Count(c => c == '/') + 1)
        .ThenBy(d => d, StringComparer.Ordinal)
        .Cast<string?>()
        .FirstOrDefault();
    return directory is not null && await ReadPackAsync(archive, directory, ct) is { } pack
        ? (directory, pack)
        : null;
  }

  internal static async Task<BedrockPack?> ReadPackAsync(
      IArchiveReader archive, string directory, CancellationToken ct) {
    string path = directory == "" ? ManifestFileName : $"{directory}/{ManifestFileName}";
    if (!archive.Files().Contains(path, StringComparer.Ordinal)) {
      return null;
    }

    byte[] bytes = await archive.OpenAsync(path, ct);
    return ParsePack(Encoding.UTF8.GetString(bytes));
  }

  internal static BedrockPack? ParsePack(string text) {
    JsonNode manifest;
    try {
      manifest = JsonConfigFile.Parse(text);
    }
    catch (JsonException) {
      return null;
    }

    if (manifest is not JsonObject root || root["header"] is not JsonObject header
        || header["uuid"] is not JsonValue uuidValue
        || !uuidValue.TryGetValue(out string? uuid) || !UuidPattern().IsMatch(uuid)
        || !header.ContainsKey("version")) {
      return null;
    }

    bool behavior = false;
    bool resource = false;
    if (root["modules"] is JsonArray modules) {
      foreach (JsonNode? module in modules) {
        string? type = module is JsonObject m && m["type"] is JsonValue t
            && t.TryGetValue(out string? s) ? s : null;
        resource |= type == "resources";
        behavior |= type is "data" or "script" or "javascript";
      }
    }

    return new BedrockPack(
        uuid.ToLowerInvariant(), header["version"]?.DeepClone(), behavior, resource);
  }

  internal static string? FindWorld(IReadOnlyList<string> files) => files
      .Where(f => f == LevelDat || f.EndsWith("/" + LevelDat, StringComparison.Ordinal))
      .Select(Parent)
      .OrderBy(d => d == "" ? 0 : d.Count(c => c == '/') + 1)
      .ThenBy(d => d, StringComparer.Ordinal)
      .Cast<string?>()
      .FirstOrDefault();

  internal static async Task<string?> ReadLevelNameFromArchiveAsync(
      IArchiveReader archive, string path, CancellationToken ct) {
    if (!archive.Files().Contains(path, StringComparer.Ordinal)) {
      return null;
    }

    byte[] bytes = await archive.OpenAsync(path, ct);
    using StreamReader reader = new(new MemoryStream(bytes, writable: false), Encoding.UTF8);
    return (await reader.ReadLineAsync(ct))?.TrimStart('\uFEFF');
  }

  internal static string ComputeWorldName(string? levelName, string hint, bool isUrl) {
    string name = CleanWorldName(levelName ?? "");
    if (name != "") {
      return name;
    }

    string last = hint;
    if (isUrl) {
      int end = last.IndexOfAny(['?', '#']);
      if (end >= 0) {
        last = last[..end];
      }

      last = last.TrimEnd('/');
      last = last[(last.LastIndexOf('/') + 1)..];
      try {
        last = Uri.UnescapeDataString(last);
      }
      catch (UriFormatException) {
      }
    }

    int dot = last.LastIndexOf('.');
    name = CleanWorldName(dot > 0 ? last[..dot] : last);
    return name != "" ? name : "world";
  }

  private static string CleanWorldName(string text) {
    StringBuilder builder = new();
    foreach (char c in text.Trim()) {
      builder.Append(c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|'
          || char.IsControl(c) ? '_' : c);
    }

    return builder.ToString().TrimEnd('.', ' ');
  }

  private static void AddPackWrites(
      IArchiveReader archive,
      IArchiveReader? sourceArchiveOverride,
      string directory,
      BedrockPack pack,
      List<PlannedWrite> writes,
      List<BedrockPack> packs) {
    string prefix = directory == "" ? "" : directory + "/";
    List<string> targets = [];
    if (pack.Behavior) {
      targets.Add($"{BehaviorPacksDirectory}/{pack.Id}/");
    }

    if (pack.Resource) {
      targets.Add($"{ResourcePacksDirectory}/{pack.Id}/");
    }

    foreach (string target in targets) {
      foreach (string path in archive.Files().Where(f => f.StartsWith(prefix, StringComparison.Ordinal))) {
        writes.Add(new PlannedWrite(
            target + path[prefix.Length..],
            SourceArchive: sourceArchiveOverride,
            SourceKey: path,
            Owned: true));
      }
    }

    if (targets.Count > 0) {
      packs.RemoveAll(p => p.Id == pack.Id);
      packs.Add(pack);
    }
  }

  internal static IEnumerable<string> ManifestDirectories(IReadOnlyList<string> files) => files
      .Where(f => f == ManifestFileName || f.EndsWith("/" + ManifestFileName, StringComparison.Ordinal))
      .Select(Parent)
      .Distinct(StringComparer.Ordinal);

  private static string Parent(string path) {
    int slash = path.LastIndexOf('/');
    return slash < 0 ? "" : path[..slash];
  }

  private static List<BedrockPack> ReadPacksFromState(JsonElement? state) {
    List<BedrockPack> result = [];
    if (state is not { ValueKind: JsonValueKind.Object } obj
        || !obj.TryGetProperty("packs", out JsonElement arr)
        || arr.ValueKind != JsonValueKind.Array) {
      return result;
    }

    foreach (JsonElement item in arr.EnumerateArray()) {
      if (item.ValueKind != JsonValueKind.Object
          || !item.TryGetProperty("id", out JsonElement idEl)
          || idEl.ValueKind != JsonValueKind.String) {
        continue;
      }

      bool behavior = item.TryGetProperty("behavior", out JsonElement b) && b.ValueKind == JsonValueKind.True;
      bool resource = item.TryGetProperty("resource", out JsonElement r) && r.ValueKind == JsonValueKind.True;
      JsonNode? version = item.TryGetProperty("version", out JsonElement v)
          ? JsonNode.Parse(v.GetRawText())
          : null;
      result.Add(new BedrockPack(idEl.GetString()!, version, behavior, resource));
    }

    return result;
  }

  private static JsonElement SerializePacksState(List<BedrockPack> packs) {
    JsonArray arr = [];
    foreach (BedrockPack p in packs) {
      JsonObject obj = new() {
        ["id"] = p.Id,
        ["behavior"] = p.Behavior,
        ["resource"] = p.Resource,
      };
      if (p.Version is not null) {
        obj["version"] = p.Version.DeepClone();
      }

      arr.Add((JsonNode)obj);
    }

    JsonObject root = new() { ["packs"] = arr };
    using JsonDocument doc = JsonDocument.Parse(root.ToJsonString());
    return doc.RootElement.Clone();
  }

  private static List<string> ReadWorldsFromState(JsonElement? state) {
    List<string> result = [];
    if (state is not { ValueKind: JsonValueKind.Object } obj
        || !obj.TryGetProperty("worlds", out JsonElement arr)
        || arr.ValueKind != JsonValueKind.Array) {
      return result;
    }

    foreach (JsonElement item in arr.EnumerateArray()) {
      if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } w) {
        result.Add(w);
      }
    }

    return result;
  }

  private static JsonElement SerializeWorldState(IReadOnlyList<string> worlds) {
    JsonObject root = new() {
      ["worlds"] = new JsonArray([.. worlds.Select(w => (JsonNode)w)]),
    };
    using JsonDocument doc = JsonDocument.Parse(root.ToJsonString());
    return doc.RootElement.Clone();
  }

  private string? ReadPackIdFromDisk(string root, string directory) {
    try {
      string manifest = Full(root, $"{directory}/{ManifestFileName}");
      return _fs.File.Exists(manifest)
          ? ParsePack(_fs.File.ReadAllText(manifest, Encoding.UTF8))?.Id
          : null;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DecoderFallbackException) {
      return null;
    }
  }

  private List<string> Subdirectories(string root, string directory) {
    string full = Full(root, directory);
    try {
      return _fs.Directory.Exists(full)
          ? [.. _fs.Directory.EnumerateDirectories(full).Select(_fs.Path.GetFileName).OfType<string>()
              .Order(StringComparer.Ordinal)]
          : [];
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      return [];
    }
  }

  private IEnumerable<string> FilesBelow(string root, string directory) {
    string full = Full(root, directory);
    return _fs.Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories)
        .Select(f => $"{directory}/{_fs.Path.GetRelativePath(full, f).Replace('\\', '/')}")
        .Order(StringComparer.Ordinal);
  }

  private string Full(string root, string relative) =>
      _fs.Path.Combine([root, .. relative.Split('/')]);

  [GeneratedRegex("^[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}$")]
  private static partial Regex UuidPattern();

  [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]*$")]
  private static partial Regex ModNamePattern();

  internal sealed record BedrockPack(string Id, JsonNode? Version, bool Behavior, bool Resource);
}

/// In-memory ZIP IArchiveReader for nested .mcpack archives inside .mcaddon files and local files.
internal sealed class ZipArchiveReader : IArchiveReader {
  private readonly Dictionary<string, byte[]> _entries;
  private readonly IReadOnlyList<string> _files;

  private ZipArchiveReader(Dictionary<string, byte[]> entries) {
    _entries = entries;
    _files = [.. entries.Keys.Order(StringComparer.Ordinal)];
  }

  public static ZipArchiveReader FromBytes(byte[] zipBytes, string label) {
    try {
      using ZipArchive zip = new(new MemoryStream(zipBytes, writable: false), ZipArchiveMode.Read);
      Dictionary<string, byte[]> entries = new(StringComparer.Ordinal);
      foreach (ZipArchiveEntry entry in zip.Entries) {
        if (entry.FullName.EndsWith('/')) {
          continue;
        }

        string key = entry.FullName;
        if (key.Length == 0 || key.StartsWith('/') || key.Contains('\\')
            || key.Split('/').Contains("..")) {
          throw new LipException(
              ErrorCodes.PkgInvalidPackage,
              $"Archive '{label}' contains invalid entry path '{key}'.");
        }

        using Stream s = entry.Open();
        using MemoryStream ms = new();
        s.CopyTo(ms);
        entries[key] = ms.ToArray();
      }

      return new ZipArchiveReader(entries);
    }
    catch (InvalidDataException ex) {
      throw new LipException(
          ErrorCodes.PkgInvalidPackage, $"Archive '{label}' is not a valid ZIP archive.", ex);
    }
  }

  public IReadOnlyList<string> Files() => _files;

  public Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default) {
    cancellationToken.ThrowIfCancellationRequested();
    return _entries.TryGetValue(file, out byte[]? bytes)
        ? Task.FromResult(bytes)
        : throw new FileNotFoundException($"Archive has no file '{file}'.");
  }

  public void Dispose() { }
}

/// Directory IArchiveReader backed by IFileSystem.
internal sealed class DirectoryArchiveReader : IArchiveReader {
  private readonly IFileSystem _fs;
  private readonly string _root;
  private readonly IReadOnlyList<string> _files;

  /// With topLevelOnly, only the files at the root of the directory.
  public DirectoryArchiveReader(IFileSystem fs, string root, bool topLevelOnly = false) {
    _fs = fs;
    _root = fs.Path.TrimEndingDirectorySeparator(fs.Path.GetFullPath(root));
    _files = [
      .. fs.Directory.EnumerateFiles(
              _root, "*", topLevelOnly ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories)
          .Select(f => fs.Path.GetRelativePath(_root, f).Replace('\\', '/'))
          .Order(StringComparer.Ordinal),
    ];
  }

  public IReadOnlyList<string> Files() => _files;

  public Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default) {
    cancellationToken.ThrowIfCancellationRequested();
    string full = _fs.Path.Combine([_root, .. file.Split('/')]);
    return _fs.File.ReadAllBytesAsync(full, cancellationToken);
  }

  public void Dispose() { }
}
