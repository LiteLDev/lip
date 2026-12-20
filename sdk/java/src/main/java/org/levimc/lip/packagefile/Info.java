package org.levimc.lip.packagefile;

import java.util.List;

/** The {@code info} of a package file (protocol/lip.toml.5.scd, "Keys"). */
public final class Info {
    private final String name;
    private final String description;
    private final List<String> tags;
    private final String logo;

    public Info(String name, String description, List<String> tags, String logo) {
        this.name = name;
        this.description = description;
        this.tags = tags == null ? java.util.Collections.emptyList()
                : java.util.Collections.unmodifiableList(new java.util.ArrayList<>(tags));
        this.logo = logo;
    }

    /** Null when absent. */
    public String name() {
        return name;
    }

    /** Null when absent. */
    public String description() {
        return description;
    }

    /** Empty when absent. */
    public List<String> tags() {
        return tags;
    }

    /** Null when absent. */
    public String logo() {
        return logo;
    }

    @java.lang.Override
    public boolean equals(Object o) {
        if (!(o instanceof Info)) return false;
        Info other = (Info) o;
        return java.util.Objects.equals(name, other.name) && java.util.Objects.equals(description, other.description) && java.util.Objects.equals(tags, other.tags) && java.util.Objects.equals(logo, other.logo);
    }

    @java.lang.Override
    public int hashCode() {
        return java.util.Objects.hash(name, description, tags, logo);
    }

    @java.lang.Override
    public String toString() {
        return "Info{" + "name=" + name + ", " + "description=" + description + ", " + "tags=" + tags + ", " + "logo=" + logo + "}";
    }
}
