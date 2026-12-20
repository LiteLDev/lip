using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Cli.Modules.ModConfig;
using Lip.Sdk;

namespace Lip.Cli.Modules.ServerFiles;

/// Pure text operations on server.properties, allowlist.json and permissions.json
/// (protocol/lip-sdk.3.scd, "serverfiles"; protocol/lip-tui.1.scd, "Configuration").
public static class ServerFiles {
  private const string Allowlist = "allowlist";
  private const string Permissions = "permissions";

  /// The typed properties of server.properties that the interface edits.
  public static IReadOnlyList<PropertyType> Properties { get; } = [
    new("server-name", "string", []),
    new("gamemode", "enum", ["survival", "creative", "adventure"]),
    new("force-gamemode", "string", []),
    new("difficulty", "enum", ["peaceful", "easy", "normal", "hard"]),
    new("allow-cheats", "bool", ["true", "false"]),
    new("max-players", "int", []),
    new("online-mode", "bool", ["true", "false"]),
    new("allow-list", "bool", ["true", "false"]),
    new("server-port", "int", []),
    new("server-portv6", "int", []),
    new("server-udp-ports", "string", []),
    new("transport", "enum", ["raknet", "nethernet"]),
    new("enable-lan-visibility", "bool", ["true", "false"]),
    new("view-distance", "int", []),
    new("tick-distance", "int", []),
    new("persistent-ticking-area-max-count", "string", []),
    new("persistent-ticking-area-max-chunks", "string", []),
    new("transient-ticking-area-max-chunks", "string", []),
    new("player-idle-timeout", "int", []),
    new("max-threads", "int", []),
    new("level-name", "string", []),
    new("level-seed", "string", []),
    new("default-player-permission-level", "enum", ["visitor", "member", "operator"]),
    new("texturepack-required", "bool", ["true", "false"]),
    new("content-log-file-enabled", "bool", ["true", "false"]),
    new("content-log-console-output-enabled", "bool", ["true", "false"]),
    new("content-log-level", "enum", ["error", "warning", "info", "verbose"]),
    new("compression-threshold", "int", []),
    new("compression-algorithm", "enum", ["zlib", "snappy"]),
    new("server-authoritative-movement-strict", "string", []),
    new("server-authoritative-dismount-strict", "string", []),
    new("server-authoritative-entity-interactions-strict", "string", []),
    new("server-authoritative-entity-attack-request-validation", "enum", ["disabled", "observe", "enforce"]),
    new("server-authoritative-entity-attack-range-validation", "enum", ["disabled", "observe", "enforce"]),
    new("server-authoritative-entity-attack-range-tolerance", "string", []),
    new("player-position-acceptance-threshold", "string", []),
    new("player-movement-action-direction-threshold", "string", []),
    new("server-authoritative-block-breaking-pick-range-scalar", "string", []),
    new("chat-restriction", "enum", ["None", "Dropped", "Disabled"]),
    new("disable-player-interaction", "string", []),
    new("client-side-chunk-generation-enabled", "string", []),
    new("block-network-ids-are-hashes", "string", []),
    new("disable-persona", "string", []),
    new("disable-custom-skins", "string", []),
    new("server-build-radius-ratio", "string", []),
    new("allow-outbound-script-debugging", "string", []),
    new("allow-inbound-script-debugging", "string", []),
    new("script-debugger-auto-attach", "string", []),
  ];

  /// Parses server.properties; serializing preserves every character outside changed values.
  public static ServerProperties ParseProperties(string text) {
    ArgumentNullException.ThrowIfNull(text);
    return ServerProperties.Parse(text);
  }

  /// Adds player to list ("allowlist" or "permissions") in JSON text and returns the updated
  /// JSON text.
  public static string AddPlayer(string text, string list, Player player) {
    ArgumentNullException.ThrowIfNull(player);
    JsonArray entries = ParseList(text, list);
    if (list == Allowlist) {
      if (string.IsNullOrEmpty(player.Name)) {
        throw new LipException(
            ErrorCodes.PkgInvalidArgument, "A player of allowlist.json must have a name.");
      }

      RemoveByName(entries, player.Name);
      PlayerLists.Allow(entries, player.Name, player.Xuid ?? "");
    } else {
      string xuid = player.Xuid ?? "";
      if (xuid.Length == 0) {
        throw new LipException(
            ErrorCodes.PkgInvalidArgument, "A player of permissions.json must have an xuid.");
      }

      string permission = player.Permission ?? "member";
      try {
        PlayerLists.SetPermission(entries, xuid, permission);
      }
      catch (ArgumentException ex) {
        throw new LipException(ErrorCodes.PkgInvalidArgument, ex.Message, ex);
      }
    }

    return JsonConfigFile.Serialize(entries);
  }

  /// Removes player named name from list ("allowlist" or "permissions") in JSON text and returns
  /// the updated JSON text.
  public static string RemovePlayer(string text, string list, string name) {
    JsonArray entries = ParseList(text, list);
    if (string.IsNullOrEmpty(name)) {
      throw new LipException(ErrorCodes.PkgInvalidArgument, "A player to remove must have a name.");
    }

    if (list == Allowlist) {
      RemoveByName(entries, name);
    } else {
      for (int i = entries.Count - 1; i >= 0; i--) {
        if (PlayerLists.Text(entries[i], "xuid") == name) {
          entries.RemoveAt(i);
        }
      }
    }

    return JsonConfigFile.Serialize(entries);
  }

  private static JsonArray ParseList(string? text, string list) {
    if (list is not (Allowlist or Permissions)) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          $"'{list}' is not a player list: it must be \"{Allowlist}\" or \"{Permissions}\".");
    }

    try {
      return PlayerLists.Parse(string.IsNullOrWhiteSpace(text) ? null : text);
    }
    catch (JsonException ex) {
      throw new LipException(ErrorCodes.JsonParse, ex.Message, ex);
    }
  }

  private static void RemoveByName(JsonArray entries, string name) {
    for (int i = entries.Count - 1; i >= 0; i--) {
      if (string.Equals(PlayerLists.Text(entries[i], "name"), name, StringComparison.OrdinalIgnoreCase)) {
        entries.RemoveAt(i);
      }
    }
  }
}

/// Metadata for one typed server.properties key: Type is "string", "bool", "int" or "enum".
public sealed record PropertyType(string Key, string Type, IReadOnlyList<string> Values);

/// A player entry for allowlist.json or permissions.json.
public sealed record Player(string Name, string? Xuid, string? Permission);
