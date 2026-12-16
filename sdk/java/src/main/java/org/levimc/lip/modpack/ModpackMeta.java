package org.levimc.lip.modpack;

/** What the package file of a modpack says about it (lip-sdk(3), "modpack": {@code ModpackMeta}). */
public final class ModpackMeta {
    private final String id;
    private final String version;
    private final String name;
    private final String description;

    /** The meta of a modpack; each value is trimmed, and null is "". */
    public ModpackMeta(String id, String version, String name, String description) {
        this.id = id == null ? "" : id.trim();
        this.version = version == null ? "" : version.trim();
        this.name = name == null ? "" : name.trim();
        this.description = description == null ? "" : description.trim();
    }

    /** The meta without a description. */
    public ModpackMeta(String id, String version, String name) {
        this(id, version, name, "");
    }

    /** The defaults for an instance named {@code name}: id modpack.local/&lt;slug&gt;, version 1.0.0. */
    public static ModpackMeta defaults(String name) {
        return new ModpackMeta("modpack.local/" + Modpack.slug(name), "1.0.0", name);
    }

    /** The package id of the modpack. */
    public String id() {
        return id;
    }

    /** Its version. */
    public String version() {
        return version;
    }

    /** Its {@code info.name}, "" for none. */
    public String name() {
        return name;
    }

    /** Its {@code info.description}, "" for none. */
    public String description() {
        return description;
    }
}
