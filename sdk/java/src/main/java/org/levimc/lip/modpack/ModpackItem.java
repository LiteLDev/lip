package org.levimc.lip.modpack;

import java.io.File;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

/** One thing an export can share (lip-sdk(3), "modpack": {@code ModpackItem}). */
public final class ModpackItem {
    private final String id;

    /** Identifies it in a selection, e.g. "world:abc=". */
    public String id() {
        return id;
    }

    private final Kind kind;

    public Kind kind() {
        return kind;
    }

    private final String name;

    /** What to show: the package identity, the world or pack name, the mod folder. */
    public String name() {
        return name;
    }

    private final String detail;

    /** The version of a pack, mod or package of files; the folder of a world. */
    public String detail() {
        return detail;
    }

    long size;

    /** The bytes it puts into the archive. */
    public long size() {
        return size;
    }

    private final String owner;

    /** For configuration, the item or {@link ModpackDependency} whose leaving out leaves it out too; else null. */
    public String owner() {
        return owner;
    }

    /** Workspace-relative files it puts under files/ or config/mcmod/; empty for embedded content. */
    public List<String> files() {
        return asset != null ? Collections.<String>emptyList() : Collections.unmodifiableList(files);
    }

    /**
     * Whether it cannot be left out: false for every item, since what a modpack must hold is a required
     * {@link ModpackDependency}.
     */
    public boolean required() {
        return false;
    }

    final List<String> files = new ArrayList<>();
    /** The folder of a world, pack or mod. */
    final File dir;
    /** The folders of the packs of an addon. */
    final List<File> dirs = new ArrayList<>();
    /** The .mcworld, .mcpack, .mcaddon or .mcmod path in the archive. */
    String archivePath;
    /** The asset type it is embedded as (mcmod, mcpack, mcaddon or mcworld); null for files and configuration. */
    String asset;

    ModpackItem(String key, Kind kind, String name, String detail, long size, String owner, File dir) {
        this.id = kind.value() + ":" + key;
        this.kind = kind;
        this.name = name;
        this.detail = detail == null ? "" : detail;
        this.size = size;
        this.owner = owner;
        this.dir = dir;
    }
}
