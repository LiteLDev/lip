using System.Globalization;
using System.Text.Json.Nodes;

namespace Lip.Cli.Modules.ModConfig;

/// Why an edit of ConfigEditor is not taken.
internal enum ConfigEditProblem {
  /// The place is not to be edited (ConfigEditor.IsReadOnly).
  ReadOnly,

  /// A TOML file holds no null.
  TomlNull,

  /// The object has a member of the name already.
  Exists,

  /// A member needs a name.
  EmptyName,

  /// With the edit, the validation against the schema gives a new error (Reason).
  Schema,

  /// There is no value at the place, or it is not an object or an array as the edit needs.
  Failed,
}

/// What became of an edit: whether it was taken, and if not, why: Problem, with Reason the
/// error of the schema in English for Schema, and Name the member that exists for Exists.
internal sealed record ConfigEditOutcome(
    bool Taken, ConfigEditProblem? Problem = null, string? Reason = null, string? Name = null) {
  internal static ConfigEditOutcome Ok { get; } = new(true);
}

/// Edits the value of a configuration file that ModConfigService read: each edit is checked as
/// ModConfigService.CheckAsync checks a change, and taken only when it passes. A place is the
/// list of the members and the element indices from the value of the file down to a value; the
/// empty place is the value of the file.
internal sealed class InternalConfigEditor {
  private readonly ModConfigService _service;
  private readonly string _rel;
  private ModConfigReadResult _read;

  /// For a file that service read at rel.
  public InternalConfigEditor(ModConfigService service, string rel, ModConfigReadResult read) {
    _service = service;
    _rel = rel;
    _read = read;
    Root = read.Value.DeepClone();
    Report = read.Report;
  }

  /// The value of the file, as edited.
  public JsonNode Root { get; private set; }

  /// The validation of the value as edited.
  public ConfigReport Report { get; private set; }

  /// Whether the value was edited since it was read or saved.
  public bool IsDirty { get; private set; }

  /// Whether the file is a TOML file.
  public bool IsToml => _read.Format == "toml";

  /// The JSON Pointer of a place.
  public static string Pointer(IReadOnlyList<string> path) =>
      string.Concat(path.Select(segment =>
          "/" + segment.Replace("~", "~0", StringComparison.Ordinal)
              .Replace("/", "~1", StringComparison.Ordinal)));

  /// The value at a place, or null when there is none (or it is a JSON null).
  public JsonNode? Get(IReadOnlyList<string> path) => Find(Root, path, out _);

  /// Whether the value at a place is not to be edited: the member or key $schema of the file
  /// when it says where its schema is, or the top-level integer "version" of a JSON file that a
  /// mod keeps to itself.
  public bool IsReadOnly(IReadOnlyList<string> path) {
    if (path.Count != 1) {
      return false;
    }

    return (_read.SchemaMember && path[0] == "$schema")
        || (!IsToml && JsonConfigFile.IsReadOnly(Root, path[0]));
  }

  /// Changes the value at a place; the root is the empty place.
  public ConfigEditOutcome Set(IReadOnlyList<string> path, JsonNode? value) {
    if (IsReadOnly(path)) {
      return new ConfigEditOutcome(false, ConfigEditProblem.ReadOnly);
    }

    if (path.Count == 0) {
      return value is null
          ? new ConfigEditOutcome(false, IsToml ? ConfigEditProblem.TomlNull : ConfigEditProblem.Failed)
          : Apply(value.DeepClone(), "");
    }

    JsonNode next = Root.DeepClone();
    if (Find(next, Parent(path), out bool found) is not { } parent || !found) {
      return new ConfigEditOutcome(false, ConfigEditProblem.Failed);
    }

    string last = path[^1];
    switch (parent) {
      case JsonObject obj when obj.ContainsKey(last):
        obj[last] = value?.DeepClone();
        break;
      case JsonArray array when Index(last, array.Count) is int index:
        array[index] = value?.DeepClone();
        break;
      default:
        return new ConfigEditOutcome(false, ConfigEditProblem.Failed);
    }

    return Apply(next, Pointer(path));
  }

  /// Adds a member to the object at a place.
  public ConfigEditOutcome AddMember(
      IReadOnlyList<string> objectPath, string name, JsonNode? value) {
    if (name.Length == 0) {
      return new ConfigEditOutcome(false, ConfigEditProblem.EmptyName);
    }

    JsonNode next = Root.DeepClone();
    if (Find(next, objectPath, out _) is not JsonObject obj) {
      return new ConfigEditOutcome(false, ConfigEditProblem.Failed);
    }

    if (obj.ContainsKey(name)) {
      return new ConfigEditOutcome(false, ConfigEditProblem.Exists, Name: name);
    }

    obj[name] = value?.DeepClone();
    return Apply(next, Pointer(objectPath));
  }

  /// Adds an element at the end of the array at a place.
  public ConfigEditOutcome AddElement(IReadOnlyList<string> arrayPath, JsonNode? value) {
    JsonNode next = Root.DeepClone();
    if (Find(next, arrayPath, out _) is not JsonArray array) {
      return new ConfigEditOutcome(false, ConfigEditProblem.Failed);
    }

    array.Add(value?.DeepClone());
    return Apply(next, Pointer(arrayPath));
  }

  /// Removes the member or the element at a place.
  public ConfigEditOutcome Remove(IReadOnlyList<string> path) {
    if (path.Count == 0) {
      return new ConfigEditOutcome(false, ConfigEditProblem.Failed);
    }

    if (IsReadOnly(path)) {
      return new ConfigEditOutcome(false, ConfigEditProblem.ReadOnly);
    }

    JsonNode next = Root.DeepClone();
    IReadOnlyList<string> parentPath = Parent(path);
    switch (Find(next, parentPath, out _)) {
      case JsonObject obj when obj.Remove(path[^1]):
        break;
      case JsonArray array when Index(path[^1], array.Count) is int index:
        array.RemoveAt(index);
        break;
      default:
        return new ConfigEditOutcome(false, ConfigEditProblem.Failed);
    }

    return Apply(next, Pointer(parentPath));
  }

  /// Writes the file (ModConfigService.SaveAsync). Throws ModConfigException.
  public async Task SaveAsync(CancellationToken cancellationToken = default) {
    await _service.SaveAsync(_rel, Root, cancellationToken);
    IsDirty = false;
  }

  /// Takes the value next unless the check refuses it.
  private ConfigEditOutcome Apply(JsonNode next, string location) {
    ModConfigCheckResult check = ModConfigService.Check(_read, Root, next, location);
    if (check.Null) {
      return new ConfigEditOutcome(false, ConfigEditProblem.TomlNull);
    }

    if (check.Reason is { } reason) {
      return new ConfigEditOutcome(false, ConfigEditProblem.Schema, reason);
    }

    Root = next;
    Report = check.Report;
    IsDirty = true;
    return ConfigEditOutcome.Ok;
  }

  /// The value at a place below value; found says whether the place exists.
  private static JsonNode? Find(JsonNode? value, IEnumerable<string> path, out bool found) {
    JsonNode? current = value;
    foreach (string segment in path) {
      switch (current) {
        case JsonObject obj when obj.TryGetPropertyValue(segment, out JsonNode? member):
          current = member;
          break;
        case JsonArray array when Index(segment, array.Count) is int index:
          current = array[index];
          break;
        default:
          found = false;
          return null;
      }
    }

    found = true;
    return current;
  }

  private static List<string> Parent(IReadOnlyList<string> path) => [.. path.Take(path.Count - 1)];

  private static int? Index(string segment, int count) =>
      int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
      && index < count
      && segment == index.ToString(CultureInfo.InvariantCulture)
          ? index
          : null;
}
