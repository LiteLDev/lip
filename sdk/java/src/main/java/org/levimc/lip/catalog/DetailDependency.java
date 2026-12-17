package org.levimc.lip.catalog;

import java.util.Objects;

/** A dependency entry in a mod file's dependencies map (prot/lip-catalog.7.scd, "Members"). */
public final class DetailDependency {
    private final String id;
    private final String name;
    private final String owner;
    private final String url;

    public DetailDependency(String id, String name, String owner, String url) {
        this.id = id == null ? "" : id;
        this.name = name == null ? "" : name;
        this.owner = owner == null ? "" : owner;
        this.url = url == null ? "" : url;
    }

    public String id() {
        return id;
    }

    public String name() {
        return name;
    }

    public String owner() {
        return owner;
    }

    public String url() {
        return url;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof DetailDependency)) return false;
        DetailDependency d = (DetailDependency) o;
        return id.equals(d.id) && name.equals(d.name) && owner.equals(d.owner) && url.equals(d.url);
    }

    @Override
    public int hashCode() {
        return Objects.hash(id, name, owner, url);
    }
}
