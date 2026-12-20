package org.levimc.lip.packagefile;

import java.util.List;

/** An entry of a variant of a package file (protocol/lip.toml.5.scd, "Keys"). */
public final class Entry {
    private final String side;
    private final String platform;
    private final List<Dependency> deps;
    private final boolean modpack;
    private final List<Asset> assets;
    private final List<String> preserve;
    private final List<String> purge;
    private final Hooks hooks;

    public Entry(String side, String platform, List<Dependency> deps, boolean modpack, List<Asset> assets, List<String> preserve, List<String> purge, Hooks hooks) {
        this.side = side;
        this.platform = platform;
        this.deps = deps == null ? java.util.Collections.emptyList() : java.util.Collections.unmodifiableList(new java.util.ArrayList<>(deps));
        this.modpack = modpack;
        this.assets = assets == null ? java.util.Collections.emptyList() : java.util.Collections.unmodifiableList(new java.util.ArrayList<>(assets));
        this.preserve = preserve == null ? java.util.Collections.emptyList() : java.util.Collections.unmodifiableList(new java.util.ArrayList<>(preserve));
        this.purge = purge == null ? java.util.Collections.emptyList() : java.util.Collections.unmodifiableList(new java.util.ArrayList<>(purge));
        this.hooks = hooks;
    }

    /** "server" or "client". */
    public String side() {
        return side;
    }

    /** A runtime identifier. */
    public String platform() {
        return platform;
    }

    /** The dependencies other than the fake ones, in the order of the file. */
    public List<Dependency> deps() {
        return deps;
    }

    /** Whether the entry has the fake dependency {@code @modpack}: it is the entry of a modpack. */
    public boolean modpack() {
        return modpack;
    }

    public List<Asset> assets() {
        return assets;
    }

    public List<String> preserve() {
        return preserve;
    }

    public List<String> purge() {
        return purge;
    }

    public Hooks hooks() {
        return hooks;
    }

    @java.lang.Override
    public boolean equals(Object o) {
        if (!(o instanceof Entry)) return false;
        Entry other = (Entry) o;
        return java.util.Objects.equals(side, other.side) && java.util.Objects.equals(platform, other.platform) && java.util.Objects.equals(deps, other.deps) && java.util.Objects.equals(modpack, other.modpack) && java.util.Objects.equals(assets, other.assets) && java.util.Objects.equals(preserve, other.preserve) && java.util.Objects.equals(purge, other.purge) && java.util.Objects.equals(hooks, other.hooks);
    }

    @java.lang.Override
    public int hashCode() {
        return java.util.Objects.hash(side, platform, deps, modpack, assets, preserve, purge, hooks);
    }

    @java.lang.Override
    public String toString() {
        return "Entry{" + "side=" + side + ", " + "platform=" + platform + ", " + "deps=" + deps + ", " + "modpack=" + modpack + ", " + "assets=" + assets + ", " + "preserve=" + preserve + ", " + "purge=" + purge + ", " + "hooks=" + hooks + "}";
    }
}
