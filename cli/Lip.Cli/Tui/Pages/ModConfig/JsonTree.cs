using System.Globalization;
using System.Text.Json;
using Lip.Cli.Modules.ModConfig;
using Lip.Sdk;

namespace Lip.Cli.Tui.Pages.ModConfig;

internal enum TreeRowKind {
  Member,
  Element,
  Value,
  Add,
}

internal sealed record TreeRow(
    TreeRowKind Kind, string Name, Node? Value, bool ReadOnly, int Index) {
  public bool IsContainer => Value?.Type is "object" or "array";

  public bool IsBoolean => Value?.Type == "boolean";
}

/// Navigates and edits a mod configuration file via Lip.Sdk.ModConfig.ConfigEditor (delegating
/// read-only checks, TOML null checks, JSON Pointer edits, and schema validation to Lip.Sdk).
internal sealed class JsonTree {
  private readonly List<(string Name, int Selected, string Pointer)> _path = [];
  private readonly ConfigEditor _editor;
  private Node _saved;

  public JsonTree(ConfigEditor editor, string format, string? schemaRef) {
    _editor = editor;
    IsToml = format == "toml";
    SchemaRef = schemaRef;
    _saved = editor.Value;
  }

  public Node Value => _editor.Value;

  public bool IsToml { get; }

  public string? SchemaRef { get; }

  public Report? Report => _editor.Report;

  public bool Dirty => !NodesEqual(_editor.Value, _saved);

  public string Pointer => _path.Count == 0 ? "" : _path[^1].Pointer;

  public IReadOnlyList<string> Location => [.. _path.Select(level => level.Name)];

  public string PointerOf(TreeRow row) => row.Kind switch {
    TreeRowKind.Member => ChildPointer(Pointer, row.Name),
    TreeRowKind.Element => ChildPointer(Pointer, row.Index.ToString(CultureInfo.InvariantCulture)),
    _ => Pointer,
  };

  private Node Current => NodeAt(_editor.Value, Pointer) ?? _editor.Value;

  public IReadOnlyList<TreeRow> Rows() {
    Node current = Current;
    return current.Type switch {
      "object" => [
        .. current.Keys.Select((key, i) => {
          string childPtr = ChildPointer(Pointer, key);
          return new TreeRow(
              TreeRowKind.Member,
              key,
              i < current.Children.Count ? current.Children[i] : null,
              _editor.IsReadOnly(childPtr),
              i);
        }),
      ],
      "array" => [
        .. current.Children.Select((child, i) =>
            new TreeRow(TreeRowKind.Element, $"[{i}]", child, false, i)),
        new TreeRow(TreeRowKind.Add, "", null, false, current.Children.Count),
      ],
      _ => [new TreeRow(TreeRowKind.Value, "", current, false, 0)],
    };
  }

  public void Open(TreeRow row, int selected) {
    if (row.IsContainer) {
      _path.Add((row.Name, selected, PointerOf(row)));
    }
  }

  public int? Up() {
    if (_path.Count == 0) {
      return null;
    }

    int selected = _path[^1].Selected;
    _path.RemoveAt(_path.Count - 1);
    return selected;
  }

  public string? TrySet(TreeRow row, Node value) {
    try {
      _editor.Set(PointerOf(row), value);
      return null;
    }
    catch (LipException ex) {
      return ex.Message;
    }
  }

  public string? TryToggle(TreeRow row) {
    if (!row.IsBoolean || row.Value is null) {
      return null;
    }

    bool next = !row.Value.Bool;
    return TrySet(row, new Node("boolean", next ? "true" : "false", next, [], []));
  }

  public string? TryRemove(TreeRow row) {
    try {
      _editor.Remove(PointerOf(row));
      return null;
    }
    catch (LipException ex) {
      return ex.Message;
    }
  }

  public (int Index, string? Error) TryAddElement(Node value) {
    int beforeCount = Current.Children.Count;
    try {
      _editor.AddElement(Pointer);
      string addedPtr = ChildPointer(Pointer, beforeCount.ToString(CultureInfo.InvariantCulture));
      try {
        _editor.Set(addedPtr, value);
        return (beforeCount, null);
      }
      catch (LipException ex) {
        // Revert the placeholder element if setting the value was rejected.
        try {
          _editor.Remove(addedPtr);
        }
        catch (LipException) {
        }

        return (-1, ex.Message);
      }
    }
    catch (LipException ex) {
      return (-1, ex.Message);
    }
  }

  public void MarkSaved() => _saved = _editor.Value;

  public bool HasErrorAtOrBelow(string location) =>
      ErrorsAtOrBelow(location).Any();

  public IEnumerable<string> ErrorsAtOrBelow(string location) {
    if (Report is not { } report) {
      yield break;
    }

    foreach ((string key, IReadOnlyList<Issue> issues) in report.Errors) {
      if (IsAtOrBelow(key, location)) {
        foreach (Issue issue in issues) {
          yield return issue.Message;
        }
      }
    }
  }

  public static Node ParseScalarText(string text) {
    string trimmed = text.Trim();
    if (trimmed == "null") {
      return new Node("null", "", false, [], []);
    }

    if (trimmed == "true") {
      return new Node("boolean", "true", true, [], []);
    }

    if (trimmed == "false") {
      return new Node("boolean", "false", false, [], []);
    }

    try {
      using JsonDocument doc = JsonDocument.Parse(trimmed);
      if (doc.RootElement.ValueKind == JsonValueKind.Number) {
        return new Node("number", trimmed, false, [], []);
      }

      if (doc.RootElement.ValueKind == JsonValueKind.String) {
        return new Node("string", doc.RootElement.GetString()!, false, [], []);
      }
    }
    catch (JsonException) {
    }

    return new Node("string", text, false, [], []);
  }

  public static string EditText(Node? node) => node?.Type switch {
    "string" => node.Text,
    "number" => node.Text,
    "boolean" => node.Bool ? "true" : "false",
    "null" => "null",
    _ => "",
  };

  public static bool TryEdit(Node? current, string text, out Node edited) {
    switch (current?.Type) {
      case "string":
        edited = new Node("string", text, false, [], []);
        return true;
      case "number": {
          string trimmed = text.Trim();
          try {
            using JsonDocument doc = JsonDocument.Parse(trimmed);
            if (doc.RootElement.ValueKind == JsonValueKind.Number) {
              edited = new Node("number", trimmed, false, [], []);
              return true;
            }
          }
          catch (JsonException) {
          }

          edited = current;
          return false;
        }
      case "boolean":
        if (text.Trim() is "true" or "false") {
          bool b = text.Trim() == "true";
          edited = new Node("boolean", b ? "true" : "false", b, [], []);
          return true;
        }

        edited = current;
        return false;
      default:
        edited = ParseScalarText(text);
        return true;
    }
  }

  private static string ChildPointer(string parent, string segment) =>
      parent + "/" + segment.Replace("~", "~0", StringComparison.Ordinal)
          .Replace("/", "~1", StringComparison.Ordinal);

  private static bool IsAtOrBelow(string candidate, string location) =>
      location.Length == 0
      || candidate == location
      || candidate.StartsWith(location + "/", StringComparison.Ordinal);

  private static Node? NodeAt(Node root, string pointer) {
    if (string.IsNullOrEmpty(pointer)) {
      return root;
    }

    Node current = root;
    foreach (string seg in pointer[1..].Split('/')) {
      string key = seg.Replace("~1", "/", StringComparison.Ordinal)
          .Replace("~0", "~", StringComparison.Ordinal);
      if (current.Type == "object") {
        int idx = -1;
        for (int i = 0; i < current.Keys.Count; i++) {
          if (current.Keys[i] == key) {
            idx = i;
            break;
          }
        }

        if (idx < 0 || idx >= current.Children.Count) {
          return null;
        }

        current = current.Children[idx];
      } else if (current.Type == "array"
          && int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
          && index >= 0 && index < current.Children.Count) {
        current = current.Children[index];
      } else {
        return null;
      }
    }

    return current;
  }

  private static bool NodesEqual(Node a, Node b) {
    if (a.Type != b.Type || a.Text != b.Text || a.Bool != b.Bool
        || a.Keys.Count != b.Keys.Count || a.Children.Count != b.Children.Count) {
      return false;
    }

    for (int i = 0; i < a.Keys.Count; i++) {
      if (a.Keys[i] != b.Keys[i]) {
        return false;
      }
    }

    for (int i = 0; i < a.Children.Count; i++) {
      if (!NodesEqual(a.Children[i], b.Children[i])) {
        return false;
      }
    }

    return true;
  }
}
