using System.IO.Abstractions;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.ModConfig;
using Lip.Sdk.ServerFiles;

namespace Lip.Sdk.Mcmod.Install;

/// Activating packs (prot/lip-workspace.7.scd, "Bedrock content"): once per operation, after
/// every package of it was uninstalled and installed, the packs that it installs are added to the
/// pack lists of the target worlds, and the packs of the packages it uninstalls for good are
/// removed from them, through the transaction of the operation.
internal sealed class PackActivation(IFileSystem fileSystem) {
  public const string BehaviorPackList = "world_behavior_packs.json";
  public const string ResourcePackList = "world_resource_packs.json";
  public const string ServerPropertiesFile = "server.properties";
  public const string DefaultLevelName = "Bedrock level";

  private readonly IFileSystem _fs = fileSystem;

  /// Whether the plans install or uninstall a pack, so that activating packs may change a file.
  public static bool Concerns(IEnumerable<PackagePlan> plans) => plans.Any(p => p.Packs.Count > 0);

  /// Activates the packs of the plans of an operation: installs are the plans of the packages it
  /// installs, in installation order, and uninstalls those of the packages it uninstalls. The
  /// worlds are those that the operation installs, after the level of server.properties in the
  /// worlds of layout when it activates packs there (Engine.BedrockLayout.ActivatesLevel).
  /// Throws McmodInstallException when a pack list is not a JSON array.
  public async Task Apply(
      string root,
      Engine.BedrockLayout layout,
      WorkspacePaths paths,
      IReadOnlyList<PackagePlan> installs,
      IReadOnlyList<PackagePlan> uninstalls,
      WorkspaceTransaction transaction,
      CancellationToken cancellationToken) {
    if (!Concerns(installs) && !Concerns(uninstalls)) {
      return;
    }

    List<string> worlds = layout.TargetWorlds is { Count: > 0 } targetWorlds
        ? [.. targetWorlds]
        : layout.ActivatesLevel ? [$"{layout.Worlds}/{LevelName(root)}"] : [];
    foreach (string world in installs.SelectMany(p => p.Worlds)) {
      if (!worlds.Contains(world, paths.Comparer)) {
        worlds.Add(world);
      }
    }

    foreach (string world in worlds) {
      foreach (bool behavior in new[] { true, false }) {
        cancellationToken.ThrowIfCancellationRequested();
        await Activate(root, world, behavior, installs, uninstalls, transaction,
            cancellationToken);
      }
    }
  }

  /// The level name: the value of level-name in server.properties, or "Bedrock level".
  public string LevelName(string root) {
    string path = _fs.Path.Join(root, ServerPropertiesFile);
    if (!_fs.File.Exists(path)) {
      return DefaultLevelName;
    }

    string? value = ServerProperties.Parse(_fs.File.ReadAllText(path))
        .Find("level-name")?.Value.Trim();
    return string.IsNullOrEmpty(value) ? DefaultLevelName : value;
  }

  private async Task Activate(
      string root,
      string world,
      bool behavior,
      IReadOnlyList<PackagePlan> installs,
      IReadOnlyList<PackagePlan> uninstalls,
      WorkspaceTransaction transaction,
      CancellationToken cancellationToken) {
    bool OfKind(BedrockPack pack) => behavior ? pack.Behavior : pack.Resource;

    List<BedrockPack> added = [.. installs.SelectMany(p => p.Packs).Where(OfKind)];
    HashSet<string> removed = new(
        uninstalls.SelectMany(p => p.Packs).Where(OfKind).Select(p => p.Id),
        AsciiIgnoreCaseComparer.Instance);
    removed.ExceptWith(added.Select(p => p.Id));
    if (added.Count == 0 && removed.Count == 0) {
      return;
    }

    string relative = $"{world}/{(behavior ? BehaviorPackList : ResourcePackList)}";
    string full = _fs.Path.Join(root, relative.Replace('/', _fs.Path.DirectorySeparatorChar));
    bool exists = _fs.File.Exists(full);
    JsonArray list;
    if (exists) {
      try {
        list = JsonConfigFile.Parse(_fs.File.ReadAllText(full)) as JsonArray
            ?? throw new JsonException("It does not hold a JSON array.");
      }
      catch (JsonException ex) {
        throw new McmodInstallException(
            $"lip cannot activate packs in '{relative}': it is not a JSON array ({ex.Message})."
            + " Fix or delete the file, then try again.",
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

    foreach (BedrockPack pack in installs
        .SelectMany(p => p.Packs.Where(OfKind).OrderBy(k => k.Id, StringComparer.Ordinal))) {
      JsonObject? member = list
          .OfType<JsonObject>()
          .FirstOrDefault(m => PackId(m) is string id
              && AsciiIgnoreCaseComparer.Instance.Equals(id, pack.Id));
      if (member is not null) {
        member["version"] = pack.Version?.DeepClone();
      } else {
        // The JsonNode overload: the generic one is not safe to trim.
        JsonNode entry = new JsonObject {
          ["pack_id"] = pack.Id,
          ["version"] = pack.Version?.DeepClone(),
        };
        list.Add(entry);
      }
    }

    if (list.ToJsonString() == original && (exists || list.Count == 0)) {
      RunTrace.Write("install", $"{relative} needs no change");
      return;
    }

    using MemoryStream content = new(Encoding.UTF8.GetBytes(JsonConfigFile.Serialize(list)));
    await transaction.WriteFile(full, content, cancellationToken);
    RunTrace.Write("install", $"Activated packs in {relative}: {list.Count} packs");
  }
}
