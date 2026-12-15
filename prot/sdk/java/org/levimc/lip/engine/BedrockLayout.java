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

    public final String behaviorPacks;

    public final String resourcePacks;

    public final String skinPacks;

    public final String worlds;

    /** When not null, every Bedrock content asset fails with this reason (what the workspace "cannot hold, as" ...). */
    public final String unavailable;

    /**
     * The layout of a game data directory ({@code games/com.mojang}) at {@code gameData}, relative to the
     * workspace: its {@code behavior_packs}, {@code resource_packs}, {@code skin_packs} and {@code minecraftWorlds}.
     */
    public static BedrockLayout gameData(String gameData) { throw new UnsupportedOperationException(); }

    /** A layout of a workspace that holds no Bedrock content; {@code reason} completes "... is Bedrock content, which ". */
    public static BedrockLayout unavailable(String reason) { throw new UnsupportedOperationException(); }
}
