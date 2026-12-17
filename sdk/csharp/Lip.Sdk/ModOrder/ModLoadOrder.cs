using System.IO.Abstractions;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Resolution;
using Lip.Sdk.PackageFile;

namespace Lip.Sdk.ModOrder;

/// The load order of the mods of an instance, kept in mods/.load_order.json
/// (prot/lip-modorder.5.scd).
///
/// A launcher writes the file before it starts the game (WriteAsync): a mod directory comes after
/// the mod directories of the packages that its package depends on, directly or through other
/// installed packages (as the state file records them); mod directories of packages that depend
/// on each other form one group; mod directories that do not depend on each other keep the
/// preferred order, the names the launcher keeps for the instance followed by the other
/// directories by name. A reader loads the mod directories in the order of the file (Load).
///
/// Earlier versions of LeviLauncher for Android kept a preferred order in other files of mods,
/// which LegacyPreferred reads.
internal static class ModLoadOrder {
  /// The load order file, relative to the directory mods.
  public const string FileName = ".load_order.json";

  /// The format_version written to the load order file.
  public const int FormatVersion = 1;

  /// The files in which earlier versions of LeviLauncher for Android kept the preferred order,
  /// in mods (prot/lip-modorder.5.scd, "Preferred order").
  public const string LegacyOrderFileName = "mods_load_order.json";

  public const string LegacyConfigFileName = "mods_config.json";

  public const string LegacyMigratedConfigFileName = "mods_config.json.migrated";

  private const string _modsDirectory = "mods";

  private static readonly JsonWriterOptions _writeOptions = new() {
    Indented = true,
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
  };

  /// The mod directories of an instance: the directories directly in modsDir whose names do not
  /// start with '.'; null when modsDir does not exist.
  public static IReadOnlyList<string>? Folders(IFileSystem fileSystem, string modsDir) {
    if (!fileSystem.Directory.Exists(modsDir)) {
      return null;
    }

    return [
      .. fileSystem.Directory.EnumerateDirectories(modsDir)
          .Select(fileSystem.Path.GetFileName)
          .OfType<string>()
          .Where(name => !name.StartsWith('.')),
    ];
  }

  /// The load order of the mod directories of instanceDir (prot/lip-modorder.5.scd, "Writing"),
  /// computed from them and its state file; preferred is the preferred order of names that the
  /// launcher keeps for the instance, null for none. Null when the instance has no directory
  /// mods.
  public static async Task<IReadOnlyList<string>?> ComputeAsync(
      IFileSystem fileSystem, string instanceDir, IReadOnlyList<string>? preferred = null,
      CancellationToken cancellationToken = default) {
    if (Folders(fileSystem, fileSystem.Path.Join(instanceDir, _modsDirectory)) is not { } folders) {
      return null;
    }

    LockFile? state;
    try {
      state = await new LockStore(fileSystem).Load(instanceDir);
    }
    catch (Exception ex) when (ex is LockFormatException or IOException
        or UnauthorizedAccessException or InvalidOperationException) {
      // A state file that cannot be read gives no dependencies.
      state = null;
    }

    cancellationToken.ThrowIfCancellationRequested();
    return Order(folders, state, preferred);
  }

  /// The load order of the mod directories folders given the state file of the instance (null
  /// for none) and its preferred order (null for none), as prot/lip-modorder.5.scd, "Writing",
  /// computes it.
  public static IReadOnlyList<string> Order(
      IReadOnlyList<string> folders, LockFile? state, IReadOnlyList<string>? preferred) {
    IReadOnlyList<LockedPackage> packages = state?.Packages ?? [];

    // The owner of a mod directory is the first package with a file mods/<g> or below it, <g>
    // equal to the name of the directory ASCII case-insensitively.
    Dictionary<string, int> owner = [];
    for (int i = 0; i < packages.Count; i++) {
      foreach (string file in packages[i].Files) {
        if (!file.StartsWith(_modsDirectory + "/", StringComparison.Ordinal)) {
          continue;
        }

        string rest = file[(_modsDirectory.Length + 1)..];
        int slash = rest.IndexOf('/');
        string folder = slash < 0 ? rest : rest[..slash];
        if (folder.Length > 0) {
          owner.TryAdd(PackageNames.Fold(folder), i);
        }
      }
    }

    List<(string Folder, int Package)> nodes = [
      .. folders.Select(f => (f, owner.TryGetValue(PackageNames.Fold(f), out int p) ? p : -1)),
    ];
    nodes = PreferredOrder(nodes, preferred);

    // The packages each package depends on, directly or through other packages of the state
    // file.
    Dictionary<string, List<int>> byId = [];
    for (int i = 0; i < packages.Count; i++) {
      string id = PackageNames.Fold(packages[i].Id);
      if (!byId.TryGetValue(id, out List<int>? list)) {
        byId[id] = list = [];
      }

      list.Add(i);
    }

    List<int>[] direct = new List<int>[packages.Count];
    for (int i = 0; i < packages.Count; i++) {
      direct[i] = [
        .. DependencyIds(packages[i], state!)
            .SelectMany(id => byId.TryGetValue(id, out List<int>? list) ? list : []),
      ];
    }

    HashSet<int>?[] reach = new HashSet<int>?[packages.Count];
    HashSet<int> Reachable(int p) {
      if (reach[p] is { } known) {
        return known;
      }

      HashSet<int> seen = [];
      Stack<int> stack = new(direct[p]);
      while (stack.TryPop(out int q)) {
        if (seen.Add(q)) {
          foreach (int r in direct[q]) {
            stack.Push(r);
          }
        }
      }

      return reach[p] = seen;
    }

    IReadOnlyList<int> order = GraphSolver.InstallOrder(nodes.Count, i => {
      int p = nodes[i].Package;
      if (p < 0) {
        return [];
      }

      HashSet<int> dependencies = Reachable(p);
      return Enumerable.Range(0, nodes.Count)
          .Where(j => nodes[j].Package >= 0 && nodes[j].Package != p
              && dependencies.Contains(nodes[j].Package));
    });
    return [.. order.Select(i => nodes[i].Folder)];
  }

  /// The nodes in the preferred order: each at the place of the first name of preferred equal
  /// to its name, then the others by their names with A-Z replaced by a-z, then by their names.
  private static List<(string Folder, int Package)> PreferredOrder(
      List<(string Folder, int Package)> nodes, IReadOnlyList<string>? preferred) {
    Dictionary<string, int> place = new(StringComparer.Ordinal);
    for (int i = 0; i < (preferred?.Count ?? 0); i++) {
      place.TryAdd(preferred![i], i);
    }

    return [
      .. nodes
          .OrderBy(n => place.TryGetValue(n.Folder, out int i) ? i : int.MaxValue)
          .ThenBy(n => PackageNames.Fold(n.Folder), StringComparer.Ordinal)
          .ThenBy(n => n.Folder, StringComparer.Ordinal),
    ];
  }

  /// The folded package ids (without variant) that a package depends on in its entry for the
  /// side and the platform of the state file; a location without '/' stands for
  /// github.com/LiteLDev/&lt;location&gt;. None when it has no such entry.
  private static IEnumerable<string> DependencyIds(LockedPackage package, LockFile state) {
    if (!McmodSideExtensions.TryParse(state.Side, out McmodSide side)) {
      return [];
    }

    try {
      PackageEntry? entry = PackageFileParser.Parse(package.Manifest)
          .SelectEntry(package.Variant, new LipEnvironment(side, state.Platform));
      return entry?.Dependencies.Select(d => PackageNames.Fold(d.Source.Target)).ToList() ?? [];
    }
    catch (PackageFormatException) {
      return [];
    }
  }

  /// Computes the load order with the preferred order preferred (null for none) and writes it
  /// atomically to mods/.load_order.json of instanceDir, leaving the file alone when its content
  /// would not change. Writes nothing when the instance has no directory mods.
  public static async Task WriteAsync(
      IFileSystem fileSystem, string instanceDir, IReadOnlyList<string>? preferred = null,
      CancellationToken cancellationToken = default) {
    if (await ComputeAsync(fileSystem, instanceDir, preferred, cancellationToken)
        is not { } order) {
      return;
    }

    byte[] content = Serialize(order);
    string path = fileSystem.Path.Join(instanceDir, _modsDirectory, FileName);
    if (fileSystem.File.Exists(path)
        && (await fileSystem.File.ReadAllBytesAsync(path, cancellationToken))
            .AsSpan().SequenceEqual(content)) {
      return;
    }

    string temporary = path + ".tmp";
    try {
      await fileSystem.File.WriteAllBytesAsync(temporary, content, cancellationToken);
      fileSystem.File.Move(temporary, path, overwrite: true);
    }
    catch {
      try {
        fileSystem.File.Delete(temporary);
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
        // What failed first is what the caller hears of.
      }

      throw;
    }
  }

  /// The content of the load order file of an order: format_version 1 and the order, indented
  /// by two spaces, ending with a line break.
  private static byte[] Serialize(IReadOnlyList<string> order) {
    using MemoryStream stream = new();
    using (Utf8JsonWriter writer = new(stream, _writeOptions)) {
      writer.WriteStartObject();
      writer.WriteNumber("format_version", FormatVersion);
      writer.WriteStartArray("order");
      foreach (string name in order) {
        writer.WriteStringValue(name);
      }

      writer.WriteEndArray();
      writer.WriteEndObject();
    }

    stream.WriteByte((byte)'\n');
    return stream.ToArray();
  }

  /// The order in which a reader loads the mod directories of instanceDir (LoadOrder); null when
  /// it has no directory mods.
  public static async Task<IReadOnlyList<string>?> LoadAsync(
      IFileSystem fileSystem, string instanceDir, CancellationToken cancellationToken = default) {
    string modsDir = fileSystem.Path.Join(instanceDir, _modsDirectory);
    if (Folders(fileSystem, modsDir) is not { } folders) {
      return null;
    }

    string? text;
    try {
      text = await fileSystem.File.ReadAllTextAsync(
          fileSystem.Path.Join(modsDir, FileName), cancellationToken);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      text = null;
    }

    return LoadOrder(folders, text);
  }

  /// The order in which a reader loads the mod directories folders given the text of the load
  /// order file, null when there is none (prot/lip-modorder.5.scd, "Reading"): first the
  /// directories that its order names, in its order, each name compared ignoring case, each
  /// directory at most once; then the others in ordinal order of their names. A file that is not
  /// JSON, or not an object whose order is an array, gives the ordinal order of the names.
  public static IReadOnlyList<string> LoadOrder(IReadOnlyList<string> folders, string? file) {
    List<string> sorted = [.. folders.Order(StringComparer.Ordinal)];
    if (file is null || Parse(file) is not { } document) {
      return sorted;
    }

    using (document) {
      if (document.RootElement.ValueKind != JsonValueKind.Object
          || !document.RootElement.TryGetProperty("order", out JsonElement items)
          || items.ValueKind != JsonValueKind.Array) {
        return sorted;
      }

      bool[] taken = new bool[sorted.Count];
      List<string> result = new(sorted.Count);
      foreach (JsonElement item in items.EnumerateArray()) {
        if (item.ValueKind != JsonValueKind.String) {
          continue;
        }

        string name = item.GetString()!;
        for (int i = 0; i < sorted.Count; i++) {
          if (!taken[i] && string.Equals(sorted[i], name, StringComparison.OrdinalIgnoreCase)) {
            taken[i] = true;
            result.Add(sorted[i]);
            break;
          }
        }
      }

      result.AddRange(sorted.Where((_, i) => !taken[i]));
      return result;
    }
  }

  /// The preferred order that the earlier files of LeviLauncher for Android in modsDir give, by
  /// the first of them that exists (prot/lip-modorder.5.scd, "Preferred order"); empty when none
  /// gives one.
  public static IReadOnlyList<string> LegacyPreferred(IFileSystem fileSystem, string modsDir) {
    Dictionary<string, string> files = [];
    foreach (string name in (string[])[
        LegacyOrderFileName, LegacyMigratedConfigFileName, LegacyConfigFileName]) {
      string path = fileSystem.Path.Join(modsDir, name);
      if (!fileSystem.File.Exists(path)) {
        continue;
      }

      try {
        files[name] = fileSystem.File.ReadAllText(path, Encoding.UTF8);
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
        // A mods_load_order.json that cannot be read gives the empty order; another file that
        // cannot be read gives no name.
        if (name == LegacyOrderFileName) {
          files[name] = "";
        }
      }
    }

    return LegacyPreferred(files);
  }

  /// LegacyPreferred over the texts of the files that exist, by name.
  public static IReadOnlyList<string> LegacyPreferred(IReadOnlyDictionary<string, string> files) {
    if (files.TryGetValue(LegacyOrderFileName, out string? order)) {
      using JsonDocument? document = Parse(order);
      if (document?.RootElement.ValueKind != JsonValueKind.Array) {
        return [];
      }

      return [
        .. document.RootElement.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString()!),
      ];
    }

    foreach (string name in (string[])[LegacyMigratedConfigFileName, LegacyConfigFileName]) {
      if (files.TryGetValue(name, out string? text) && LegacyConfigOrder(text) is { Count: > 0 } names) {
        return names;
      }
    }

    return [];
  }

  /// The names of a mods_config.json: those of its elements that are objects with a string
  /// name and a number order, each with the integer part of the order of the last element that
  /// gives it, ordered by it, those of equal order in the order of their first elements.
  private static List<string> LegacyConfigOrder(string text) {
    using JsonDocument? document = Parse(text);
    if (document?.RootElement.ValueKind != JsonValueKind.Array) {
      return [];
    }

    List<string> names = [];
    Dictionary<string, double> orderOf = new(StringComparer.Ordinal);
    foreach (JsonElement item in document.RootElement.EnumerateArray()) {
      if (item.ValueKind != JsonValueKind.Object
          || !item.TryGetProperty("name", out JsonElement name)
          || name.ValueKind != JsonValueKind.String
          || !item.TryGetProperty("order", out JsonElement order)
          || order.ValueKind != JsonValueKind.Number) {
        continue;
      }

      string key = name.GetString()!;
      if (!orderOf.ContainsKey(key)) {
        names.Add(key);
      }

      orderOf[key] = Math.Truncate(order.GetDouble());
    }

    // OrderBy is stable: names of equal order keep the order of their first elements.
    return [.. names.OrderBy(n => orderOf[n])];
  }

  private static JsonDocument? Parse(string text) {
    try {
      return JsonDocument.Parse(text);
    }
    catch (JsonException) {
      return null;
    }
  }
}
