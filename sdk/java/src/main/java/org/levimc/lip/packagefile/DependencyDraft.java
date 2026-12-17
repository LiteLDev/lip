package org.levimc.lip.packagefile;

import org.levimc.lip.internal.SourceChecks;

/** A dependency of an {@link EntryDraft}: the key, {@code <package id>} or {@code <package id>#<variant>}, and the range. */
final class DependencyDraft {
    public String key = "";

    public String range = "";

    public DependencyDraft() {
    }

    public DependencyDraft(String key, String range) {
        this.key = key;
        this.range = range;
    }

    /**
     * The package id of the key, without its variant: a name without '/' stands for a repository of LiteLDev
     * (prot/lip.toml.5.scd, "Keys").
     */
    public String id() {
        int hash = key.indexOf('#');
        return SourceChecks.expandShort(hash < 0 ? key : key.substring(0, hash));
    }
}
