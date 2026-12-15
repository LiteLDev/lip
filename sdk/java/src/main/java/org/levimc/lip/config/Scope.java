package org.levimc.lip.config;

/** The scope of a configuration key (config.toml(5)). */
public enum Scope {
    /** The user configuration: {@code config.toml} in the config directory. */
    USER("the user configuration"),
    /** The workspace configuration: {@code .lip/config.toml} in a workspace. */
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
