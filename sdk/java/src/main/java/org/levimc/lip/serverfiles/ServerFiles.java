package org.levimc.lip.serverfiles;

import java.util.Arrays;
import java.util.Collections;
import java.util.Iterator;
import java.util.List;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonParseException;

import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.internal.SourceChecks;

/** Pure text operations on {@code server.properties}, {@code allowlist.json} and {@code permissions.json} (prot/lip-sdk.3.scd, "serverfiles"). */
public final class ServerFiles {
    static final String ALLOWLIST = "allowlist";
    static final String PERMISSIONS = "permissions";

    public static final List<PropertyType> PROPERTIES = Collections.unmodifiableList(Arrays.asList(
            new PropertyType("server-name", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("gamemode", PropertyType.Kind.CHOICE, Arrays.asList("survival", "creative", "adventure"), null, null),
            new PropertyType("force-gamemode", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("difficulty", PropertyType.Kind.CHOICE, Arrays.asList("peaceful", "easy", "normal", "hard"), null, null),
            new PropertyType("allow-cheats", PropertyType.Kind.BOOLEAN, Arrays.asList("true", "false"), null, null),
            new PropertyType("max-players", PropertyType.Kind.INTEGER, Collections.<String>emptyList(), 1L, null),
            new PropertyType("online-mode", PropertyType.Kind.BOOLEAN, Arrays.asList("true", "false"), null, null),
            new PropertyType("allow-list", PropertyType.Kind.BOOLEAN, Arrays.asList("true", "false"), null, null),
            new PropertyType("server-port", PropertyType.Kind.INTEGER, Collections.<String>emptyList(), 1L, 65535L),
            new PropertyType("server-portv6", PropertyType.Kind.INTEGER, Collections.<String>emptyList(), 1L, 65535L),
            new PropertyType("server-udp-ports", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("transport", PropertyType.Kind.CHOICE, Arrays.asList("raknet", "nethernet"), null, null),
            new PropertyType("enable-lan-visibility", PropertyType.Kind.BOOLEAN, Arrays.asList("true", "false"), null, null),
            new PropertyType("view-distance", PropertyType.Kind.INTEGER, Collections.<String>emptyList(), 5L, null),
            new PropertyType("tick-distance", PropertyType.Kind.INTEGER, Collections.<String>emptyList(), 4L, 12L),
            new PropertyType("persistent-ticking-area-max-count", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("persistent-ticking-area-max-chunks", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("transient-ticking-area-max-chunks", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("player-idle-timeout", PropertyType.Kind.INTEGER, Collections.<String>emptyList(), 0L, null),
            new PropertyType("max-threads", PropertyType.Kind.INTEGER, Collections.<String>emptyList(), 0L, null),
            new PropertyType("level-name", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("level-seed", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("default-player-permission-level", PropertyType.Kind.CHOICE, Arrays.asList("visitor", "member", "operator"), null, null),
            new PropertyType("texturepack-required", PropertyType.Kind.BOOLEAN, Arrays.asList("true", "false"), null, null),
            new PropertyType("content-log-file-enabled", PropertyType.Kind.BOOLEAN, Arrays.asList("true", "false"), null, null),
            new PropertyType("content-log-console-output-enabled", PropertyType.Kind.BOOLEAN, Arrays.asList("true", "false"), null, null),
            new PropertyType("content-log-level", PropertyType.Kind.CHOICE, Arrays.asList("error", "warning", "info", "verbose"), null, null),
            new PropertyType("compression-threshold", PropertyType.Kind.INTEGER, Collections.<String>emptyList(), 0L, 65535L),
            new PropertyType("compression-algorithm", PropertyType.Kind.CHOICE, Arrays.asList("zlib", "snappy"), null, null),
            new PropertyType("server-authoritative-movement-strict", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("server-authoritative-dismount-strict", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("server-authoritative-entity-interactions-strict", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("server-authoritative-entity-attack-request-validation", PropertyType.Kind.CHOICE, Arrays.asList("disabled", "observe", "enforce"), null, null),
            new PropertyType("server-authoritative-entity-attack-range-validation", PropertyType.Kind.CHOICE, Arrays.asList("disabled", "observe", "enforce"), null, null),
            new PropertyType("server-authoritative-entity-attack-range-tolerance", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("player-position-acceptance-threshold", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("player-movement-action-direction-threshold", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("server-authoritative-block-breaking-pick-range-scalar", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("chat-restriction", PropertyType.Kind.CHOICE, Arrays.asList("None", "Dropped", "Disabled"), null, null),
            new PropertyType("disable-player-interaction", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("client-side-chunk-generation-enabled", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("block-network-ids-are-hashes", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("disable-persona", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("disable-custom-skins", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("server-build-radius-ratio", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("allow-outbound-script-debugging", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("allow-inbound-script-debugging", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null),
            new PropertyType("script-debugger-auto-attach", PropertyType.Kind.TEXT, Collections.<String>emptyList(), null, null)));

    private ServerFiles() {
    }

    public static ServerProperties parseProperties(String text) {
        return ServerProperties.parse(text);
    }

    public static String addPlayer(String text, String list, Player player) throws LipException {
        JsonArray entries = parse(text, list);
        if (player == null) throw invalid("A player is required.");
        if (ALLOWLIST.equals(list)) {
            if (player.name() == null || player.name().isEmpty()) throw invalid("A player of allowlist.json has a name.");
            removeNamed(entries, player.name());
            PlayerLists.allow(entries, player.name(), player.xuid());
        } else {
            String permission = player.permission() == null ? "member" : player.permission();
            try {
                PlayerLists.setPermission(entries, player.xuid(), permission);
            } catch (IllegalArgumentException e) {
                throw invalid(e.getMessage());
            }
        }
        return PlayerLists.serialize(entries);
    }

    public static String removePlayer(String text, String list, String name) throws LipException {
        JsonArray entries = parse(text, list);
        if (name == null || name.isEmpty()) throw invalid("A player to remove has a name.");
        if (ALLOWLIST.equals(list)) {
            removeNamed(entries, name);
        } else {
            for (Iterator<JsonElement> it = entries.iterator(); it.hasNext(); ) {
                if (PlayerLists.text(it.next(), "xuid").equals(name)) it.remove();
            }
        }
        return PlayerLists.serialize(entries);
    }

    private static JsonArray parse(String text, String list) throws LipException {
        if (!ALLOWLIST.equals(list) && !PERMISSIONS.equals(list)) {
            throw invalid("There is no list " + list + "; it is allowlist or permissions.");
        }
        try {
            return PlayerLists.parse(text);
        } catch (JsonParseException e) {
            throw new LipException(ErrorCodes.ERR_JSON_PARSE, e.getMessage(), e);
        }
    }

    private static void removeNamed(JsonArray entries, String name) {
        for (Iterator<JsonElement> it = entries.iterator(); it.hasNext(); ) {
            if (SourceChecks.asciiEqualsIgnoreCase(PlayerLists.text(it.next(), "name"), name)) it.remove();
        }
    }

    private static LipException invalid(String message) {
        return new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, message);
    }
}
