// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.serverfiles;

import java.util.Arrays;
import java.util.Collections;
import java.util.List;

import org.levimc.lip.LipException;

/**
 * The operations of the module serverfiles (prot/lip-sdk.3.scd, "serverfiles"): the files of the server (prot/lip-tui.1.scd,
 * "Configuration"). Pure text: they read and write no file.
 */
public final class ServerFiles {
    /** The list {@code allowlist.json}. */
    public static final String ALLOWLIST = "allowlist";
    /** The list {@code permissions.json}. */
    public static final String PERMISSIONS = "permissions";

    /**
     * The typed properties that the interface edits: those of the {@code server.properties} of the server, with the
     * types that their comments give ({@link ServerProperties}).
     */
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

    private ServerFiles() { throw new UnsupportedOperationException(); }

    /** Reads {@code server.properties}; {@link ServerProperties#serialize()} changes no other character. */
    public static ServerProperties parseProperties(String text) { throw new UnsupportedOperationException(); }

    /**
     * Adds {@code player} to the list {@code list} ({@link #ALLOWLIST} or {@link #PERMISSIONS}) that {@code text}
     * holds (null: a file that does not exist), and returns the text of the list. In the allowlist, a player of the
     * same name (ASCII case-insensitive) is replaced; in the permissions, the entry of its xuid takes its permission
     * ("member" when it has none). Fails with {@code ERR_JSON_PARSE} when {@code text} is not a JSON array, and with
     * {@code ERR_PKG_INVALID_ARGUMENT} for another list, a player without a name in the allowlist, or without an xuid
     * or with a permission that is not one of {@link PlayerLists#PERMISSIONS} in the permissions.
     */
    public static String addPlayer(String text, String list, Player player) throws LipException { throw new UnsupportedOperationException(); }

    /**
     * Removes the player {@code name} from the list {@code list} that {@code text} holds, and returns the text of the
     * list: in the allowlist, the entries of that name (ASCII case-insensitive); in the permissions, which name
     * players by their xuid, the entries whose xuid is {@code name}. Fails as {@link #addPlayer} does, and with
     * {@code ERR_PKG_INVALID_ARGUMENT} for an empty name.
     */
    public static String removePlayer(String text, String list, String name) throws LipException { throw new UnsupportedOperationException(); }
}
