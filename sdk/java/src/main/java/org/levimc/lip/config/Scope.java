package org.levimc.lip.config;

/** The scope of a configuration key (config.toml(5)). */
public enum Scope {
    /** The user configuration: that of the user of the host. */
    USER("the user configuration"),
    /** The workspace configuration: that of one workspace. */
    WORKSPACE("the workspace configuration");

    private final String description;

    Scope(String description) {
        this.description = description;
    }

    @Override
    public String toString() {
        return description;
    }
}
