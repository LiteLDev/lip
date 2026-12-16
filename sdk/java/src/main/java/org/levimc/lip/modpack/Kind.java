package org.levimc.lip.modpack;

/** What an item of a plan is (lip-sdk(3), "modpack"). */
public enum Kind {
    /** A mod folder that no package installed, or a mod imported as its content package. */
    MOD("mod"),
    /** A behaviour pack (or an add-on with one) that no package installed. */
    BEHAVIOR_PACK("behaviorPack"),
    /** A resource pack (or an add-on with one and no behaviour pack) that no package installed. */
    RESOURCE_PACK("resourcePack"),
    /** A skin pack (or an add-on of skin packs only) that no package installed. */
    SKIN_PACK("skinPack"),
    /** A world that no package installed. */
    WORLD("world"),
    /** The configuration files of a mod. */
    CONFIG("config"),
    /** The files of a package installed from a local file or URL. */
    FILE("file");

    private final String value;

    Kind(String value) {
        this.value = value;
    }

    /** Its name in lip-sdk(3), such as {@code behaviorPack}; the prefix of the ids of its items. */
    public String value() {
        return value;
    }
}
