using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.ModConfig;
using Lip.Sdk.Sources;

namespace Lip.Sdk.Mcmod.Install;

/// A pack that a package installs or owns (prot/lip-workspace.7.scd, "Bedrock content"): its
/// pack id, the header.version of its manifest.json (null for a pack read from the files a package
/// owns), and its kinds.
internal sealed record BedrockPack(
    string Id, JsonNode? Version, bool Behavior, bool Resource, bool Skin = false);

/// One file that Bedrock content writes: the workspace-relative target, and where its content is.
/// Owned is false for the files of a world, which no package owns.
internal sealed record BedrockWrite(string Target, ISource Source, string Key, bool Owned);

/// What the Bedrock content assets of a package write (prot/lip-workspace.7.scd, "Bedrock
/// content"): the files, the packs, and the world directories of its "mcworld" assets
/// (workspace-relative, without a trailing '/').
internal sealed record BedrockPlan(
    IReadOnlyList<BedrockWrite> Writes,
    IReadOnlyList<BedrockPack> Packs,
    IReadOnlyList<string> Worlds);

/// Reads "mcpack", "mcaddon" and "mcworld" assets (prot/lip-workspace.7.scd, "Bedrock content").
internal static partial class BedrockContent {
  public const string BehaviorPacksDirectory = "behavior_packs";
  public const string ResourcePacksDirectory = "resource_packs";
  public const string WorldsDirectory = "worlds";
  public const string ManifestFileName = "manifest.json";

  private const string _levelDat = "level.dat";
  private const string _levelName = "levelname.txt";

  [GeneratedRegex("^[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}$")]
  private static partial Regex UuidPattern();

  /// The files of one asset: (path in the asset, key in source) pairs.
  public sealed record AssetFiles(
      ISource Source, IReadOnlyList<(string Path, string Key)> Files);

  /// Plans the writes of a Bedrock content asset into the directories of layout, those of the
  /// server without it. label names the package in messages, asset is the index of the asset,
  /// and worldExists says whether a workspace-relative directory exists. Throws
  /// McmodInstallException when the asset is not what its type requires, or when layout is
  /// unavailable.
  public static async Task<BedrockPlan> Plan(
      string label,
      int asset,
      EntryAsset entryAsset,
      AssetFiles files,
      Func<string, bool> worldExists,
      Engine.BedrockLayout? layout = null) {
    layout ??= Engine.BedrockLayout.Server;
    if (layout.UnavailableReason is { } reason) {
      throw new McmodInstallException(
          $"Cannot install {label}: asset {asset} ({Describe(entryAsset)}) is Bedrock content,"
          + $" which this workspace has no place for: {reason}. Nothing was changed.");
    }

    List<BedrockWrite> writes = [];
    List<BedrockPack> packs = [];
    List<string> worlds = [];
    switch (entryAsset.Type) {
      case AssetType.Mcpack: {
          (string Dir, BedrockPack Pack)? pack = await FindPack(files);
          if (pack is null) {
            throw Invalid(label, asset, entryAsset,
                "has no manifest.json of a pack (a JSON object with header.uuid, a UUID, and"
                + " header.version)");
          }

          AddPack(files, pack.Value.Dir, pack.Value.Pack, layout, writes, packs);
          break;
        }

      case AssetType.Mcaddon:
        await PlanAddon(label, asset, entryAsset, files, layout, writes, packs);
        break;
      case AssetType.Mcworld:
        await PlanWorld(label, asset, entryAsset, files, worldExists, layout, writes, worlds);
        break;
      default:
        throw new ArgumentException(
            $"The asset type {entryAsset.Type} is not Bedrock content.", nameof(entryAsset));
    }

    return new BedrockPlan(writes, packs, worlds);
  }

  /// The packs of the files a package owns (prot/lip-workspace.7.scd, "Bedrock content", "The
  /// packs of a package"): the x of each behavior_packs/x/manifest.json and
  /// resource_packs/x/manifest.json, below the directories of layout, those of the server
  /// without it.
  public static IReadOnlyList<BedrockPack> OwnedPacks(
      IEnumerable<string> files, WorkspacePaths paths, Engine.BedrockLayout? layout = null) {
    layout ??= Engine.BedrockLayout.Server;
    string[] behaviorPacks = layout.BehaviorPacks.Split('/');
    string[] resourcePacks = layout.ResourcePacks.Split('/');
    bool Below(string[] segments, string[] directory) =>
        segments.Length == directory.Length + 2
        && directory.Select((d, i) => paths.AreEqual(segments[i], d)).All(e => e);

    Dictionary<string, (bool Behavior, bool Resource)> found =
        new(AsciiIgnoreCaseComparer.Instance);
    List<string> order = [];
    foreach (string file in files) {
      string[] segments = file.Split('/');
      if (segments.Length < 3 || !paths.AreEqual(segments[^1], ManifestFileName)) {
        continue;
      }

      bool behavior = Below(segments, behaviorPacks);
      bool resource = Below(segments, resourcePacks);
      if (!behavior && !resource) {
        continue;
      }

      string id = segments[^2];
      if (!found.TryGetValue(id, out (bool Behavior, bool Resource) kinds)) {
        order.Add(id);
      }

      found[id] = (kinds.Behavior || behavior, kinds.Resource || resource);
    }

    return [.. order.Select(id => new BedrockPack(id, null, found[id].Behavior, found[id].Resource))];
  }

  private static async Task PlanAddon(
      string label,
      int asset,
      EntryAsset entryAsset,
      AssetFiles files,
      Engine.BedrockLayout layout,
      List<BedrockWrite> writes,
      List<BedrockPack> packs) {
    int found = 0;
    // The .mcpack files, each a ZIP archive of its own.
    foreach ((string path, string key) in files.Files
        .Where(f => f.Path.EndsWith(".mcpack", StringComparison.OrdinalIgnoreCase))
        .OrderBy(f => f.Path, StringComparer.Ordinal)) {
      byte[] content;
      await using (Stream stream = await files.Source.OpenRead(key)) {
        using MemoryStream buffer = new();
        await stream.CopyToAsync(buffer);
        content = buffer.ToArray();
      }

      string subject = $"The file '{path}' of asset {asset} ({Describe(entryAsset)}) of {label}";
      try {
        using MemoryStream check = new(content, writable: false);
        ZipValidator.Validate(check, subject);
      }
      catch (ArchiveUnavailableException ex) {
        throw new McmodInstallException(
            $"Cannot install {label}: {ex.Message} Report this to the author of the package.", ex);
      }

      ZipSource nested = new(content, $"'{path}' of asset {asset}");
      AssetFiles nestedFiles = new(nested, [.. nested.Keys.Select(k => (k, k))]);
      (string Dir, BedrockPack Pack)? pack = await FindPack(nestedFiles);
      if (pack is null) {
        throw Invalid(label, asset, entryAsset,
            $"holds '{path}', which has no manifest.json of a pack");
      }

      AddPack(nestedFiles, pack.Value.Dir, pack.Value.Pack, layout, writes, packs);
      found++;
    }

    // The directories that are packs, other than the root and those below another pack.
    List<string> packDirectories = [];
    foreach (string directory in ManifestDirectories(files)
        .Where(d => d != "")
        .OrderBy(d => d.Count(c => c == '/'))
        .ThenBy(d => d, StringComparer.Ordinal)) {
      if (packDirectories.Any(p => directory.StartsWith(p + "/", StringComparison.Ordinal))) {
        continue;
      }

      if (await ReadPack(files, directory) is BedrockPack pack) {
        packDirectories.Add(directory);
        AddPack(files, directory, pack, layout, writes, packs);
        found++;
      }
    }

    if (found == 0) {
      throw Invalid(label, asset, entryAsset,
          "holds no pack (a .mcpack file, or a directory with the manifest.json of a pack)");
    }
  }

  private static async Task PlanWorld(
      string label,
      int asset,
      EntryAsset entryAsset,
      AssetFiles files,
      Func<string, bool> worldExists,
      Engine.BedrockLayout layout,
      List<BedrockWrite> writes,
      List<string> worlds) {
    string? world = FindWorld(files);
    if (world is null) {
      throw Invalid(label, asset, entryAsset, "has no level.dat of a world");
    }

    if (string.IsNullOrEmpty(layout.Worlds)) {
      string why = string.IsNullOrEmpty(layout.WorldsUnavailableReason)
          ? "needs a worlds directory, which this workspace has none of"
          : layout.WorldsUnavailableReason;
      throw new McmodInstallException(
          $"Cannot install {label}: asset {asset} ({Describe(entryAsset)}) {why}. Nothing was changed.");
    }

    string prefix = world == "" ? "" : world + "/";
    string? levelName = await ReadLevelName(files, prefix + _levelName);
    string name = entryAsset.Src is { } src
        ? WorldName(levelName, src[(src.LastIndexOf('/') + 1)..], isUrl: false)
        : WorldName(levelName, entryAsset.Origin);
    string directory = $"{layout.Worlds}/{name}";
    worlds.Add(directory);
    if (worldExists(directory)) {
      RunTrace.Write("install", $"{label}: keeping the existing world {directory}/");
      return;
    }

    foreach ((string path, string key) in files.Files
        .Where(f => f.Path.StartsWith(prefix, StringComparison.Ordinal))) {
      writes.Add(new BedrockWrite($"{directory}/{path[prefix.Length..]}", files.Source, key, false));
    }
  }

  /// The world name (prot/lip-workspace.7.scd, "Bedrock content"): of levelname.txt, or else of
  /// the URL, or of the src of an embedded asset when isUrl is false.
  public static string WorldName(string? levelName, string url, bool isUrl = true) {
    string name = Clean(levelName ?? "");
    if (name != "") {
      return name;
    }

    string last = url;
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
        // The segment as it is.
      }
    }

    int dot = last.LastIndexOf('.');
    name = Clean(dot > 0 ? last[..dot] : last);
    return name != "" ? name : "world";
  }

  private static string Clean(string text) {
    StringBuilder builder = new();
    foreach (char c in text.Trim()) {
      builder.Append(c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|'
          || char.IsControl(c) ? '_' : c);
    }

    return builder.ToString().TrimEnd('.', ' ');
  }

  /// The world of an "mcworld" archive: the directory with a level.dat with the fewest
  /// segments, the first in ordinal order of several ("" for the root); null without one.
  internal static string? FindWorld(AssetFiles files) => files.Files
      .Where(f => f.Path == _levelDat || f.Path.EndsWith("/" + _levelDat, StringComparison.Ordinal))
      .Select(f => Parent(f.Path))
      .OrderBy(d => d == "" ? 0 : d.Count(c => c == '/') + 1)
      .ThenBy(d => d, StringComparer.Ordinal)
      .Cast<string?>()
      .FirstOrDefault();

  /// The level name of the world in a directory ("" for the root): the first line of its
  /// levelname.txt, or null without one.
  internal static Task<string?> ReadLevelNameOf(AssetFiles files, string world) =>
      ReadLevelName(files, (world == "" ? "" : world + "/") + _levelName);

  /// The packs that an "mcaddon" asset of the archive writes, in order, each with whether it is
  /// in a .mcpack file of the archive; a .mcpack file that is no ZIP archive or has no pack is
  /// left out, as are the directories that are not packs.
  internal static async Task<IReadOnlyList<(BedrockPack Pack, bool InFile)>> ReadAddonPacks(
      AssetFiles files) {
    List<(BedrockPack, bool)> found = [];
    foreach ((string path, string key) in files.Files
        .Where(f => f.Path.EndsWith(".mcpack", StringComparison.OrdinalIgnoreCase))
        .OrderBy(f => f.Path, StringComparer.Ordinal)) {
      byte[] content;
      await using (Stream stream = await files.Source.OpenRead(key)) {
        using MemoryStream buffer = new();
        await stream.CopyToAsync(buffer);
        content = buffer.ToArray();
      }

      try {
        using MemoryStream check = new(content, writable: false);
        ZipValidator.Validate(check, $"'{path}'");
      }
      catch (ArchiveUnavailableException) {
        continue;
      }

      ZipSource nested = new(content, $"'{path}'");
      if (await FindPack(new(nested, [.. nested.Keys.Select(k => (k, k))])) is { } pack) {
        found.Add((pack.Pack, true));
      }
    }

    List<string> packDirectories = [];
    foreach (string directory in ManifestDirectories(files)
        .Where(d => d != "")
        .OrderBy(d => d.Count(c => c == '/'))
        .ThenBy(d => d, StringComparer.Ordinal)) {
      if (packDirectories.Any(p => directory.StartsWith(p + "/", StringComparison.Ordinal))) {
        continue;
      }

      if (await ReadPack(files, directory) is BedrockPack pack) {
        packDirectories.Add(directory);
        found.Add((pack, false));
      }
    }

    return found;
  }

  private static async Task<string?> ReadLevelName(AssetFiles files, string path) {
    foreach ((string p, string key) in files.Files) {
      if (p != path) {
        continue;
      }

      await using Stream stream = await files.Source.OpenRead(key);
      using StreamReader reader = new(stream, Encoding.UTF8);
      return (await reader.ReadLineAsync())?.TrimStart('\uFEFF');
    }

    return null;
  }

  /// The pack of an "mcpack" archive: the directory with a manifest.json with the fewest
  /// segments, the first in ordinal order of several.
  internal static async Task<(string Dir, BedrockPack Pack)?> FindPack(AssetFiles files) {
    string? directory = ManifestDirectories(files)
        .OrderBy(d => d == "" ? 0 : d.Count(c => c == '/') + 1)
        .ThenBy(d => d, StringComparer.Ordinal)
        .Cast<string?>()
        .FirstOrDefault();
    return directory is not null && await ReadPack(files, directory) is BedrockPack pack
        ? (directory, pack)
        : null;
  }

  private static IEnumerable<string> ManifestDirectories(AssetFiles files) =>
      files.Files
          .Where(f => f.Path == ManifestFileName
              || f.Path.EndsWith("/" + ManifestFileName, StringComparison.Ordinal))
          .Select(f => Parent(f.Path))
          .Distinct(StringComparer.Ordinal);

  /// Reads the manifest.json of a directory ("" for the root); null when it is not a pack.
  internal static async Task<BedrockPack?> ReadPack(AssetFiles files, string directory) {
    string path = directory == "" ? ManifestFileName : $"{directory}/{ManifestFileName}";
    string? key = files.Files.FirstOrDefault(f => f.Path == path).Key;
    if (key is null) {
      return null;
    }

    await using Stream stream = await files.Source.OpenRead(key);
    using StreamReader reader = new(stream, Encoding.UTF8);
    return ParsePack(await reader.ReadToEndAsync());
  }

  /// The pack of the text of a manifest.json; null when it is not a pack.
  public static BedrockPack? ParsePack(string text) {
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
    bool skin = false;
    if (root["modules"] is JsonArray modules) {
      foreach (JsonNode? module in modules) {
        string? type = module is JsonObject m && m["type"] is JsonValue t
            && t.TryGetValue(out string? s) ? s : null;
        resource |= type == "resources";
        behavior |= type is "data" or "script" or "javascript";
        skin |= type == "skin_pack";
      }
    }

    return new BedrockPack(
        uuid.ToLowerInvariant(), header["version"]?.DeepClone(), behavior, resource, skin);
  }

  private static void AddPack(
      AssetFiles files,
      string directory,
      BedrockPack pack,
      Engine.BedrockLayout layout,
      List<BedrockWrite> writes,
      List<BedrockPack> packs) {
    string prefix = directory == "" ? "" : directory + "/";
    List<string> targets = [];
    if (pack.Behavior) {
      targets.Add($"{layout.BehaviorPacks}/{pack.Id}/");
    }
    if (pack.Resource) {
      targets.Add($"{layout.ResourcePacks}/{pack.Id}/");
    }
    if (pack.Skin && layout.SkinPacks.Length > 0) {
      targets.Add($"{layout.SkinPacks}/{pack.Id}/");
    }

    foreach (string target in targets) {
      foreach ((string path, string key) in files.Files
          .Where(f => f.Path.StartsWith(prefix, StringComparison.Ordinal))) {
        writes.Add(new BedrockWrite(target + path[prefix.Length..], files.Source, key, true));
      }
    }

    if (targets.Count > 0) {
      packs.RemoveAll(p => p.Id == pack.Id);
      packs.Add(pack);
    } else {
      RunTrace.Write("install", $"The pack {pack.Id} has no resources, data or script module;"
          + " it is not written");
    }
  }

  private static string Parent(string path) {
    int slash = path.LastIndexOf('/');
    return slash < 0 ? "" : path[..slash];
  }

  private static string Describe(EntryAsset asset) =>
      $"type \"{asset.Type.ToToml()}\", {asset.DescribeOrigin()}";

  private static McmodInstallException Invalid(
      string label, int asset, EntryAsset entryAsset, string reason) =>
      new($"Cannot install {label}: asset {asset} ({Describe(entryAsset)}) {reason}, so nothing"
          + " was changed. Report this to the author of the package.");
}
