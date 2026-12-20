using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Cli.Modules.ServerFiles;
using Lip.Sdk;

namespace Lip.Cli.Tui.Pages.GameConfig;

/// A configuration file of the server as the page edits it (protocol/lip-tui.1.scd, "Configuration").
internal abstract class GameFile(string name, string? source) {
  public string Name { get; } = name;

  public string? Source { get; private set; } = source;

  public string? Problem { get; protected init; }

  public string? Raw { get; protected init; }

  public virtual bool Missing => false;

  public bool Editable => Problem is null && !Missing;

  public abstract bool Dirty { get; }

  public abstract string Serialize();

  public virtual void MarkSaved(string text) => Source = text;
}

internal sealed record PropertyEntry(
    string Key,
    string Original,
    IReadOnlyList<string> Comment,
    PropertyType Type);

/// server.properties backed by Lip.Sdk.ServerFiles.ServerFiles.ParseProperties and ServerProperties.
internal sealed class PropertiesFile : GameFile {
  public const string FileName = "server.properties";

  private static readonly Dictionary<string, PropertyType> s_types =
      ServerFiles.Properties.ToDictionary(p => p.Key, StringComparer.Ordinal);

  private ServerProperties? _properties;
  private List<PropertyEntry> _entries = [];

  public PropertiesFile(string? text, string? problem) : base(FileName, text) {
    Problem = problem;
    if (text is not null && problem is null) {
      Load(text);
    }
  }

  public IReadOnlyList<PropertyEntry> Entries => _entries;

  public override bool Missing => _properties is null && Problem is null;

  public override bool Dirty => _properties is not null && _entries.Any(IsChanged);

  public string ValueOf(PropertyEntry entry) => _properties?.Get(entry.Key) ?? entry.Original;

  public bool IsChanged(PropertyEntry entry) => ValueOf(entry) != entry.Original;

  public void Set(PropertyEntry entry, string value) => _properties!.Set(entry.Key, value);

  public void Reset(PropertyEntry entry) => _properties!.Set(entry.Key, entry.Original);

  public override string Serialize() => _properties!.Serialize();

  public override void MarkSaved(string text) {
    base.MarkSaved(text);
    Load(text);
  }

  private void Load(string text) {
    _properties = ServerFiles.ParseProperties(text);
    _entries = ParseEntries(text, _properties);
  }

  private static List<PropertyEntry> ParseEntries(string text, ServerProperties parsed) {
    string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
    List<PropertyEntry> result = [];
    HashSet<string> seen = new(StringComparer.Ordinal);
    for (int i = 0; i < lines.Length; i++) {
      string content = lines[i].TrimEnd('\r');
      int equals = content.IndexOf('=', StringComparison.Ordinal);
      if (content.StartsWith('#') || equals < 0) {
        continue;
      }

      string key = content[..equals].TrimStart('\uFEFF').Trim();
      if (!seen.Add(key)) {
        continue;
      }

      List<string> comment = [];
      for (int j = i + 1; j < lines.Length; j++) {
        string next = lines[j].TrimStart();
        if (!next.StartsWith('#')) {
          break;
        }

        comment.Add(next[1..].Trim());
      }

      PropertyType type = s_types.GetValueOrDefault(key)
          ?? new PropertyType(key, "string", []);
      result.Add(new PropertyEntry(key, parsed.Get(key) ?? content[(equals + 1)..], comment, type));
    }

    return result;
  }
}

/// allowlist.json or permissions.json: delegates player add/remove edits to
/// Lip.Sdk.ServerFiles.ServerFiles.AddPlayer and ServerFiles.RemovePlayer.
internal sealed class PlayerListFile : GameFile {
  public const string AllowlistFileName = "allowlist.json";
  public const string PermissionsFileName = "permissions.json";

  public static readonly IReadOnlyList<string> PermissionLevels =
      ["operator", "member", "visitor"];

  private string _current = "[]\n";
  private string _saved = "[]\n";
  private JsonArray _players = [];

  public PlayerListFile(string name, string? text, string? problem) : base(name, text) {
    Problem = problem;
    if (problem is not null) {
      return;
    }

    try {
      string initial = string.IsNullOrWhiteSpace(text) ? "[]" : text;
      JsonNode? parsed = JsonNode.Parse(initial, documentOptions: new JsonDocumentOptions {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
      });
      if (parsed is not JsonArray arr) {
        throw new JsonException("The file does not hold an array.");
      }

      _players = arr;
      _current = FormatArray(arr);
      _saved = _current;
    }
    catch (JsonException ex) {
      Problem = ex.Message;
      Raw = text;
    }
  }

  public string ListKind => Name == AllowlistFileName ? "allowlist" : "permissions";

  public JsonArray Players => _players;

  public override bool Dirty => _current != _saved;

  /// Adds or updates a player via Lip.Sdk.ServerFiles.ServerFiles.AddPlayer.
  public void AddPlayer(Player player) {
    _current = ServerFiles.AddPlayer(_current, ListKind, player);
    _players = JsonNode.Parse(_current)!.AsArray();
  }

  /// Removes a player via Lip.Sdk.ServerFiles.ServerFiles.RemovePlayer.
  public void RemovePlayer(string nameOrXuid) {
    _current = ServerFiles.RemovePlayer(_current, ListKind, nameOrXuid);
    _players = JsonNode.Parse(_current)!.AsArray();
  }

  /// Toggles ignoresPlayerLimit on an allowlist entry (allowlist-specific UI toggle).
  public void ToggleIgnoresLimit(int index) {
    if (index < 0 || index >= _players.Count || _players[index] is not JsonObject obj) {
      return;
    }

    bool current = obj["ignoresPlayerLimit"]?.GetValueKind() == JsonValueKind.True;
    obj["ignoresPlayerLimit"] = !current;
    _current = FormatArray(_players);
  }

  public override string Serialize() => _current;

  public override void MarkSaved(string text) {
    base.MarkSaved(text);
    _current = text;
    _saved = text;
  }

  public static string Text(JsonNode? entry, string member) =>
      entry is JsonObject o && o[member] is JsonValue v && v.GetValueKind() == JsonValueKind.String
          ? v.GetValue<string>()
          : "";

  private static string FormatArray(JsonArray arr) =>
      arr.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
}
