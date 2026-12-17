package org.levimc.lip.engine;

import java.util.Objects;

/** Directories of Bedrock content in a workspace (prot/lip-workspace.7.scd, "Bedrock content"). */
public final class BedrockLayout {
    private final String behaviorPacks;
    private final String resourcePacks;
    private final String skinPacks;
    private final String worlds;
    private final boolean activatesLevel;
    private final String unavailableReason;

    public BedrockLayout(String behaviorPacks, String resourcePacks, String worlds,
            boolean activatesLevel, String unavailableReason) {
        this(behaviorPacks, resourcePacks, deriveSkinPacks(behaviorPacks, activatesLevel), worlds, activatesLevel, unavailableReason);
    }

    private BedrockLayout(String behaviorPacks, String resourcePacks, String skinPacks, String worlds,
            boolean activatesLevel, String unavailableReason) {
        this.behaviorPacks = behaviorPacks;
        this.resourcePacks = resourcePacks;
        this.skinPacks = skinPacks;
        this.worlds = worlds;
        this.activatesLevel = activatesLevel;
        this.unavailableReason = unavailableReason;
    }

    private static String deriveSkinPacks(String behaviorPacks, boolean activatesLevel) {
        if (activatesLevel || behaviorPacks == null) return null;
        int slash = behaviorPacks.lastIndexOf('/');
        return slash < 0 ? "skin_packs" : behaviorPacks.substring(0, slash + 1) + "skin_packs";
    }

    public String behaviorPacks() { return behaviorPacks; }
    public String resourcePacks() { return resourcePacks; }
    public String worlds() { return worlds; }
    public boolean activatesLevel() { return activatesLevel; }
    public String unavailableReason() { return unavailableReason; }

    String skinPacks() { return skinPacks; }
    String unavailable() { return unavailableReason; }
    boolean isServer() { return activatesLevel; }

    static BedrockLayout gameData(String gameData) {
        String p = gameData.isEmpty() ? "" : gameData + "/";
        return new BedrockLayout(p + "behavior_packs", p + "resource_packs", p + "skin_packs", p + "minecraftWorlds", false, null);
    }

    static BedrockLayout server() {
        return new BedrockLayout("behavior_packs", "resource_packs", null, "worlds", true, null);
    }

    static BedrockLayout unavailable(String reason) {
        return new BedrockLayout(null, null, null, null, false, reason);
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof BedrockLayout)) return false;
        BedrockLayout b = (BedrockLayout) o;
        return activatesLevel == b.activatesLevel
                && Objects.equals(behaviorPacks, b.behaviorPacks)
                && Objects.equals(resourcePacks, b.resourcePacks)
                && Objects.equals(worlds, b.worlds)
                && Objects.equals(unavailableReason, b.unavailableReason);
    }

    @Override
    public int hashCode() {
        return Objects.hash(behaviorPacks, resourcePacks, worlds, activatesLevel, unavailableReason);
    }
}
