package org.levimc.lip.modpack;

/** Kind of a {@link ModpackItem} (prot/lip-sdk.3.scd, "modpack"). */
public enum Kind {
    DEPENDENCY("dependency"),
    MOD("mod"),
    BEHAVIOR_PACK("behaviorPack"),
    RESOURCE_PACK("resourcePack"),
    SKIN_PACK("skinPack"),
    WORLD("world"),
    CONFIG("config"),
    FILE("file");

    private final String value;

    Kind(String value) {
        this.value = value;
    }

    String value() {
        return value;
    }
}
