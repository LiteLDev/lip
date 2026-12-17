// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.engine;

/**
 * Where the Bedrock content of packages (assets of the types "mcpack", "mcaddon" and "mcworld",
 * prot/lip-workspace.7.scd "Bedrock content") goes in a workspace: directories relative to the workspace root,
 * '/'-separated, without a trailing '/'. The worlds of {@link #worlds} are the worlds whose pack lists
 * activating packs changes, besides the worlds the operation's "mcworld" assets write.
 */
public final class BedrockLayout {
    private BedrockLayout() { throw new UnsupportedOperationException(); }

    /** The directory of behaviour packs, relative to the workspace; null when the layout holds none. */
    public String behaviorPacks() { throw new UnsupportedOperationException(); }

    /** The directory of resource packs, relative to the workspace; null when the layout holds none. */
    public String resourcePacks() { throw new UnsupportedOperationException(); }

    /** The directory of skin packs, relative to the workspace; null when the layout holds none. */
    public String skinPacks() { throw new UnsupportedOperationException(); }

    /** The directory of worlds, relative to the workspace; null when the layout holds none. */
    public String worlds() { throw new UnsupportedOperationException(); }

    /** When not null, every Bedrock content asset fails with this reason (what the workspace "cannot hold, as" ...). */
    public String unavailable() { throw new UnsupportedOperationException(); }

    /**
     * Whether it is the layout of a server: the worlds whose pack lists activating packs changes are the active world
     * alone, {@code worlds/<level-name>} with the level name of {@code server.properties} (prot/lip-workspace.7.scd,
     * "Bedrock content"), not every world of {@link #worlds}.
     */
    public boolean isServer() { throw new UnsupportedOperationException(); }

    /**
     * The layout of a game data directory ({@code games/com.mojang}) at {@code gameData}, relative to the
     * workspace: its {@code behavior_packs}, {@code resource_packs}, {@code skin_packs} and {@code minecraftWorlds}.
     */
    public static BedrockLayout gameData(String gameData) { throw new UnsupportedOperationException(); }

    /**
     * The layout of a server workspace (prot/lip-workspace.7.scd, "Bedrock content"): {@code behavior_packs},
     * {@code resource_packs} and {@code worlds} at the workspace root, no skin packs (a skin pack is written
     * nowhere); the active world is the one server.properties names.
     */
    public static BedrockLayout server() { throw new UnsupportedOperationException(); }

    /** A layout of a workspace that holds no Bedrock content; {@code reason} completes "... is Bedrock content, which ". */
    public static BedrockLayout unavailable(String reason) { throw new UnsupportedOperationException(); }
}
