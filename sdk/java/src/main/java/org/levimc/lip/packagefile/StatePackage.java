package org.levimc.lip.packagefile;

import com.google.gson.JsonObject;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

/** An installed package of a state file (a member of {@code packages}, prot/state.json.5.scd). Immutable. */
public final class StatePackage {
    private final PackageFileDocument manifest;
    private final String variant;
    private final boolean explicit;
    private final String ref;
    private final String commit;
    private final List<String> files;
    private final List<String> worlds;
    private final String hooksConfirmed;
    private final List<Override> overrides;
    /** The members of the package that prot/state.json.5.scd does not describe, as read. */
    final JsonObject unknown;

    public StatePackage(PackageFileDocument manifest, String variant, boolean explicit, String ref,
            String commit, List<String> files, String hooksConfirmed, List<Override> overrides) {
        this(manifest, variant, explicit, ref, commit, files, null, hooksConfirmed, overrides, null);
    }

    public StatePackage(PackageFileDocument manifest, String variant, boolean explicit, String ref,
            String commit, List<String> files, List<String> worlds, String hooksConfirmed, List<Override> overrides) {
        this(manifest, variant, explicit, ref, commit, files, worlds, hooksConfirmed, overrides, null);
    }

    StatePackage(PackageFileDocument manifest, String variant, boolean explicit, String ref, String commit,
                 List<String> files, List<String> worlds, String hooksConfirmed, List<Override> overrides, JsonObject unknown) {
        this.manifest = manifest;
        this.variant = variant == null ? "" : variant;
        this.explicit = explicit;
        this.ref = ref == null ? "" : ref;
        this.commit = commit;
        this.files = files == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(files));
        this.worlds = worlds == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(worlds));
        this.hooksConfirmed = hooksConfirmed;
        this.overrides = overrides == null ? Collections.<Override>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(overrides));
        this.unknown = unknown == null ? new JsonObject() : unknown.deepCopy();
    }

    /** Its package file as prot/lip-package.7.scd, "Resolution" read it; every member is kept. */
    public PackageFileDocument manifest() {
        return manifest;
    }

    /** The variant of its source. */
    public String variant() {
        return variant;
    }

    /** Whether a request named it. */
    public boolean explicit() {
        return explicit;
    }

    /** Its source; a local path as the file: URI of its absolute path. */
    public String ref() {
        return ref;
    }

    /** 40 lowercase hexadecimal digits; null when it has none. */
    public String commit() {
        return commit;
    }

    /** The files it owns, workspace-relative and '/'-separated. */
    public List<String> files() {
        return files;
    }

    /** The world directories written by its "mcworld" assets. */
    public List<String> worlds() {
        return worlds;
    }

    /** The hooks hash whose hook commands the user let run; null when none. */
    public String hooksConfirmed() {
        return hooksConfirmed;
    }

    /** The files of other packages that it overrode; empty when none. */
    public List<Override> overrides() {
        return overrides;
    }

    /** The identity: the id, then '#' and the variant when it is not "". */
    String identity() {
        return variant.isEmpty() ? manifest.id() : manifest.id() + "#" + variant;
    }

    /**
     * This package as an operation that keeps it installed records it: requested explicitly or not, from the source
     * {@code ref}; everything else, the members not described included, is kept.
     */
    StatePackage kept(boolean explicit, String ref) {
        return new StatePackage(manifest, variant, explicit, ref, commit, files, worlds, hooksConfirmed, overrides, unknown);
    }
}
