package org.levimc.lip.engine;

/**
 * Where the Bedrock content of packages (assets of the types "mcpack", "mcaddon" and "mcworld",
 * lip-workspace(7) "Bedrock content") goes in a workspace: directories relative to the workspace root,
 * '/'-separated, without a trailing '/'. The worlds of {@link #worlds} are the worlds whose pack lists
 * activating packs changes, besides the worlds the operation's "mcworld" assets write.
 */
public final class BedrockLayout {
    public final String behaviorPacks, resourcePacks, skinPacks, worlds;
    /** When not null, every Bedrock content asset fails with this reason (what the workspace "cannot hold, as" ...). */
    public final String unavailable;
    /**
     * Whether it is the layout of a server: the worlds whose pack lists activating packs changes are the active world
     * alone, {@code worlds/<level-name>} with the level name of {@code server.properties} (lip-workspace(7), "Bedrock
     * content"), not every world of {@link #worlds}.
     */
    public final boolean server;

    private BedrockLayout(String behaviorPacks, String resourcePacks, String skinPacks, String worlds, String unavailable) {
        this(behaviorPacks, resourcePacks, skinPacks, worlds, unavailable, false);
    }

    private BedrockLayout(String behaviorPacks, String resourcePacks, String skinPacks, String worlds, String unavailable,
                          boolean server) {
        this.server = server;
        this.behaviorPacks = behaviorPacks;
        this.resourcePacks = resourcePacks;
        this.skinPacks = skinPacks;
        this.worlds = worlds;
        this.unavailable = unavailable;
    }

    /**
     * The layout of a game data directory ({@code games/com.mojang}) at {@code gameData}, relative to the
     * workspace: its {@code behavior_packs}, {@code resource_packs}, {@code skin_packs} and {@code minecraftWorlds}.
     */
    public static BedrockLayout gameData(String gameData) {
        String p = gameData.isEmpty() ? "" : gameData + "/";
        return new BedrockLayout(p + "behavior_packs", p + "resource_packs", p + "skin_packs", p + "minecraftWorlds", null);
    }

    /**
     * The layout of a server workspace (lip-workspace(7), "Bedrock content"): {@code behavior_packs},
     * {@code resource_packs} and {@code worlds} at the workspace root, no skin packs (a skin pack is written
     * nowhere); the active world is the one server.properties names.
     */
    public static BedrockLayout server() {
        return new BedrockLayout("behavior_packs", "resource_packs", null, "worlds", null, true);
    }

    /** A layout of a workspace that holds no Bedrock content; {@code reason} completes "... is Bedrock content, which ". */
    public static BedrockLayout unavailable(String reason) {
        return new BedrockLayout(null, null, null, null, reason);
    }
}
