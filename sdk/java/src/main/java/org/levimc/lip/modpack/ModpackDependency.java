package org.levimc.lip.modpack;

/**
 * A package installed from outside the instance, which the export depends on at its exact version instead of
 * embedding it.
 */
public final class ModpackDependency {
    private final String id;

    /** Identifies it in a selection: "dependency:" and its identity. */
    public String id() {
        return id;
    }

    private final String identity;

    /** The package identity (id, then '#' and the variant when not ""). */
    public String identity() {
        return identity;
    }

    private final String range;

    /** The exact range of its version. */
    public String range() {
        return range;
    }

    private final boolean required;

    /** Cannot be left out: LeviLamina. */
    public boolean required() {
        return required;
    }

    ModpackDependency(String identity, String range, boolean required) {
        this.id = "dependency:" + identity;
        this.identity = identity;
        this.range = range;
        this.required = required;
    }
}
