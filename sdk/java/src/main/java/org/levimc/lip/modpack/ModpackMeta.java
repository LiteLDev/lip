package org.levimc.lip.modpack;

/** Metadata written into an exported modpack's {@code lip.toml} (prot/lip-sdk.3.scd, "modpack"). */
public final class ModpackMeta {
    private final String id;
    private final String version;
    private final String name;
    private final String description;

    public ModpackMeta(String id, String version, String name, String description) {
        this.id = id == null ? "" : id.trim();
        this.version = version == null ? "" : version.trim();
        this.name = name == null ? "" : name.trim();
        this.description = description == null ? "" : description.trim();
    }

    static ModpackMeta defaults(String name) {
        return new ModpackMeta("modpack.local/" + Modpack.slug(name), "1.0.0", name, "");
    }

    public String id() {
        return id;
    }

    public String version() {
        return version;
    }

    public String name() {
        return name;
    }

    public String description() {
        return description;
    }
}
