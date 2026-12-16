using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.ModConfig;

namespace Lip.Cli.Tui.Pages.ModConfig;

/// What a row of a JsonTree is.
internal enum TreeRowKind {
  /// A member of an object.
  Member,

  /// An element of an array.
  Element,

  /// The value of a file that holds neither an object nor an array.
  Value,

  /// The row after the elements of an array that adds one.
  Add,
}

/// A row of a JsonTree: its name, its value, whether the user may not change it, and its index
/// in the object or the array.
internal sealed record TreeRow(
    TreeRowKind Kind, string Name, JsonNode? Value, bool ReadOnly, int Index) {
  /// Whether the value is an object or an array, which Enter opens.
  public bool IsContainer => Value is JsonObject or JsonArray;

  /// Whether the value is true or false, which Space switches.
  public bool IsBoolean =>
      Value is JsonValue value
      && value.GetValueKind() is JsonValueKind.True or JsonValueKind.False;
}

/// A JSON or TOML configuration file as it is edited (prot/lip-tui.1.scd, "Configuration"): a
/// tree of objects and arrays, of which one level is shown at a time. A TOML file is edited as
/// the JSON value it represents.
internal sealed class JsonTree {
  // The levels opened, each with the JSON Pointer of its value.
  private readonly List<(JsonNode Node, string Name, int Selected, string Pointer)> _path = [];
  private readonly TomlConfigFile? _toml;
  private JsonNode _root;
  private string _saved;
  private bool? _dirty;

  public JsonTree(JsonNode root) {
    _root = root;
    _saved = JsonConfigFile.Serialize(root);
  }

  public JsonTree(TomlConfigFile toml) : this(toml.Value) => _toml = toml;

  /// The value of the file as it is edited.
  public JsonNode Value => _root;

  /// Whether the file is a TOML file, which cannot hold null.
  public bool IsToml => _toml is not null;

  /// The schema of the file, once it is loaded; null without one.
  public ConfigSchema? Schema {
    get;
    set {
      field = value;
      _report = null;
    }
  }

  /// Whether the top-level member $schema is the schema reference, which the user does not
  /// change.
  public bool SchemaMember { get; set; }

  private ConfigReport? _report;

  /// What the schema says of the value as it is now; null without a schema.
  public ConfigReport? Report => Schema is null ? null : _report ??= Schema.Evaluate(_root);

  /// The JSON Pointer of the level shown.
  public string Pointer => _path.Count == 0 ? "" : _path[^1].Pointer;

  /// The JSON Pointer of the value of a row of the level shown; for the row that adds a value,
  /// of the array.
  public string PointerOf(TreeRow row) => row.Kind switch {
    TreeRowKind.Member => ConfigReport.Child(Pointer, row.Name),
    TreeRowKind.Element => ConfigReport.Child(Pointer, row.Index),
    _ => Pointer,
  };

  /// Why the schema does not take a change, or null when it does: the change, made to a copy
  /// of the value at the level shown, gives an error at location or below it that the value
  /// does not give.
  public string? Rejects(string location, Action<JsonNode> change) {
    if (Report is not { } before) {
      return null;
    }

    JsonNode copy = _root.DeepClone();
    JsonNode? level = copy;
    foreach (string segment in Segments(Pointer)) {
      level = level switch {
        JsonObject o => o[segment],
        JsonArray a when int.TryParse(segment, out int i) && i < a.Count => a[i],
        _ => null,
      };
    }

    if (level is null) {
      return null;
    }

    change(level);
    return Schema!.Evaluate(copy).NewErrorAtOrBelow(before, location);
  }

  private static IEnumerable<string> Segments(string pointer) =>
      pointer.Length == 0 ? []
          : pointer[1..].Split('/').Select(s => s.Replace("~1", "/").Replace("~0", "~"));

  /// Whether the tree is not what the file holds. Computed again only after a change: the
  /// screen asks several times a frame.
  public bool Dirty => _dirty ??= JsonConfigFile.Serialize(_root) != _saved;

  /// The names of the levels from the top to the one shown.
  public IReadOnlyList<string> Location => [.. _path.Select(level => level.Name)];

  private JsonNode Current => _path.Count == 0 ? _root : _path[^1].Node;

  /// The rows of the level shown.
  public IReadOnlyList<TreeRow> Rows() => Current switch {
    JsonObject o => [
      .. o.Select((member, i) => new TreeRow(
          TreeRowKind.Member, member.Key, member.Value,
          JsonConfigFile.IsReadOnly(o, member.Key) || IsSchemaMember(o, member.Key), i)),
    ],
    JsonArray a => [
      .. a.Select((value, i) => new TreeRow(TreeRowKind.Element, $"[{i}]", value, false, i)),
      new TreeRow(TreeRowKind.Add, "", null, false, a.Count),
    ],
    _ => [new TreeRow(TreeRowKind.Value, "", Current, false, 0)],
  };

  /// Whether a member of an object is the member $schema that is the schema reference.
  public bool IsSchemaMember(JsonNode? container, string? member) =>
      SchemaMember && container is JsonObject o && o.Parent is null && member == "$schema";

  /// Shows the level of the object or the array of a row; selected is the index of that row,
  /// which Up gives back.
  public void Open(TreeRow row, int selected) {
    if (row.Value is JsonObject or JsonArray) {
      _path.Add((row.Value, row.Name, selected, PointerOf(row)));
    }
  }

  /// Shows the level above, and returns the index of the row that was opened; null at the top.
  public int? Up() {
    if (_path.Count == 0) {
      return null;
    }

    int selected = _path[^1].Selected;
    _path.RemoveAt(_path.Count - 1);
    return selected;
  }

  /// Gives the row another value.
  public void Set(TreeRow row, JsonNode? value) {
    switch (Current) {
      case JsonObject o when row.Kind == TreeRowKind.Member:
        o[row.Name] = value;
        break;
      case JsonArray a when row.Kind == TreeRowKind.Element && row.Index < a.Count:
        a[row.Index] = value;
        break;
      default:
        if (row.Kind == TreeRowKind.Value && _path.Count == 0 && value is not null) {
          _root = value;
        }

        break;
    }

    _dirty = null;
    _report = null;
  }

  /// Switches the row between true and false.
  public void Toggle(TreeRow row) {
    if (row.IsBoolean) {
      Set(row, JsonValue.Create(row.Value!.GetValueKind() != JsonValueKind.True));
    }
  }

  /// Removes the element of a row from the array shown.
  public void Remove(TreeRow row) {
    if (Current is JsonArray a && row.Kind == TreeRowKind.Element && row.Index < a.Count) {
      a.RemoveAt(row.Index);
      _dirty = null;
      _report = null;
    }
  }

  /// Adds a value to the end of the array shown, and returns its index; -1 when no array is
  /// shown.
  public int Add(JsonNode? value) {
    if (Current is not JsonArray a) {
      return -1;
    }

    a.Add(value);
    _dirty = null;
    _report = null;
    return a.Count - 1;
  }

  /// The text of the file that holds the tree.
  public string Serialize() => _toml?.Serialize() ?? JsonConfigFile.Serialize(_root);

  /// The file now holds text, which Serialize gave.
  public void MarkSaved(string text) {
    _toml?.MarkSaved(text);
    _saved = JsonConfigFile.Serialize(_root);
    _dirty = null;
    _report = null;
  }
}
