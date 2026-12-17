package org.levimc.lip.modpack;

import java.io.File;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

/** One exportable item in a {@link ModpackPlan} (prot/lip-sdk.3.scd, "modpack"). */
public final class ModpackItem {
    private final String id;
    private final Kind kind;
    private final String name;
    private final String detail;
    long size;
    private final boolean required;
    private final String owner;

    final List<String> files = new ArrayList<>();
    final File dir;
    final List<File> dirs = new ArrayList<>();
    String archivePath;
    String asset;

    public ModpackItem(String id, Kind kind, String name, String detail, long size,
            List<String> files, boolean required, String owner) {
        this.id = id;
        this.kind = kind;
        this.name = name;
        this.detail = detail == null ? "" : detail;
        this.size = size;
        if (files != null) this.files.addAll(files);
        this.required = required;
        this.owner = owner;
        this.dir = null;
    }

    ModpackItem(String key, Kind kind, String name, String detail, long size, String owner, File dir) {
        this.id = kind.value() + ":" + key;
        this.kind = kind;
        this.name = name;
        this.detail = detail == null ? "" : detail;
        this.size = size;
        this.required = false;
        this.owner = owner;
        this.dir = dir;
    }

    public String id() {
        return id;
    }

    public Kind kind() {
        return kind;
    }

    public String name() {
        return name;
    }

    public String detail() {
        return detail;
    }

    public long size() {
        return size;
    }

    public List<String> files() {
        return asset != null ? Collections.<String>emptyList() : Collections.unmodifiableList(files);
    }

    public boolean required() {
        return required;
    }

    public String owner() {
        return owner;
    }
}
