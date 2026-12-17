package org.levimc.lip.catalog;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** Available filter values across a list of packages (prot/lip-sdk.3.scd, "catalog"). */
public final class Facets {
    private final List<String> category;
    private final List<String> gameVersions;
    private final List<String> tags;
    private final List<LicenseFacet> license;
    private final List<String> deps;
    private final List<String> authors;

    public Facets(List<String> category, List<String> gameVersions, List<String> tags,
            List<LicenseFacet> license, List<String> deps, List<String> authors) {
        this.category = list(category);
        this.gameVersions = list(gameVersions);
        this.tags = list(tags);
        this.license = list(license);
        this.deps = list(deps);
        this.authors = list(authors);
    }

    private static <T> List<T> list(List<T> l) {
        return l == null ? Collections.<T>emptyList() : Collections.unmodifiableList(new ArrayList<>(l));
    }

    public List<String> category() { return category; }
    public List<String> gameVersions() { return gameVersions; }
    public List<String> tags() { return tags; }
    public List<LicenseFacet> license() { return license; }
    public List<String> deps() { return deps; }
    public List<String> authors() { return authors; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof Facets)) return false;
        Facets f = (Facets) o;
        return category.equals(f.category) && gameVersions.equals(f.gameVersions) && tags.equals(f.tags)
                && license.equals(f.license) && deps.equals(f.deps) && authors.equals(f.authors);
    }

    @Override
    public int hashCode() {
        return Objects.hash(category, gameVersions, tags, license, deps, authors);
    }
}
