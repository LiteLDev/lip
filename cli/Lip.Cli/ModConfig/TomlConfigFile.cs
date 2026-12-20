using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Cli.Internal;
using Lip.Cli.PackageEditing;

namespace Lip.Cli.Modules.ModConfig;

/// A TOML configuration file of a mod (protocol/lip-tui.1.scd, "Configuration"): read as a TOML
/// file, and saved by changing its text only where its value changed (TomlPatcher), or written
/// whole when that cannot be done.
internal sealed class TomlConfigFile {
  private const char _bom = '﻿';

  // The text of the file without its byte order mark, and the value it holds.
  private string _text;
  private JsonObject _value;
  private readonly bool _bomPrefixed;

  private TomlConfigFile(string text, JsonObject value, bool bom) {
    _text = text;
    _value = value;
    _bomPrefixed = bom;
    Value = (JsonObject)value.DeepClone();
  }

  /// The value that the file holds, which the user changes.
  public JsonObject Value { get; }

  /// Reads the text of a TOML configuration file. Throws TomlFormatException.
  public static TomlConfigFile Parse(string text) {
    bool bom = text.StartsWith(_bom);
    string body = bom ? text[1..] : text;
    JsonObject value = Read(body);
    return new TomlConfigFile(body, value, bom);
  }

  /// The text of the file holding the changed value: the text read with only what changed
  /// changed, or, when that cannot be done, the value written whole. Throws ArgumentException
  /// when the value holds null, which TOML cannot hold.
  public string Serialize() {
    if (!CanHold(Value)) {
      throw new ArgumentException("TOML has no null.");
    }

    string text = JsonNode.DeepEquals(_value, Value) ? _text
        : TomlPatcher.Patch(_text, _value, Value) ?? TomlJson.Serialize(Value);
    return _bomPrefixed ? _bom + text : text;
  }

  /// The file now holds text, written by Serialize: what is saved next changes it.
  public void MarkSaved(string text) {
    _text = text.StartsWith(_bom) ? text[1..] : text;
    _value = (JsonObject)Value.DeepClone();
  }

  /// Whether a value can be held by a TOML file: it holds no null.
  public static bool CanHold(JsonNode? value) => value switch {
    null => false,
    JsonObject o => o.All(member => CanHold(member.Value)),
    JsonArray a => a.All(CanHold),
    _ => value.GetValueKind() != JsonValueKind.Null,
  };

  private static JsonObject Read(string text) {
    using JsonDocument document = TomlJson.Parse(text);
    return JsonNode.Parse(document.RootElement.GetRawText())!.AsObject();
  }
}
