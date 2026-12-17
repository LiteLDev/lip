package org.levimc.lip.catalog;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** Search, filter and sort criteria for {@link Catalog#search} (prot/lip-sdk.3.scd, "catalog"). */
public final class Query {
    private final String text;
    private final List<String> category;
    private final List<String> gameVersions;
    private final Facet tags;
    private final List<String> license;
    private final List<String> deps;
    private final List<String> authors;
    private final String loaderVersion;
    private final LoaderList loaders;
    private final String sort;

    public Query(String text, List<String> category, List<String> gameVersions, Facet tags,
            List<String> license, List<String> deps, List<String> authors,
            String loaderVersion, LoaderList loaders, String sort) {
        this.text = text == null ? "" : text;
        this.category = list(category);
        this.gameVersions = list(gameVersions);
        this.tags = tags == null ? new Facet(null, null) : tags;
        this.license = list(license);
        this.deps = list(deps);
        this.authors = list(authors);
        this.loaderVersion = loaderVersion;
        this.loaders = loaders;
        this.sort = sort == null || sort.isEmpty() ? "relevance" : sort;
    }

    private static List<String> list(List<String> l) {
        return l == null ? Collections.<String>emptyList() : Collections.unmodifiableList(new ArrayList<>(l));
    }

    public String text() { return text; }
    public List<String> category() { return category; }
    public List<String> gameVersions() { return gameVersions; }
    public Facet tags() { return tags; }
    public List<String> license() { return license; }
    public List<String> deps() { return deps; }
    public List<String> authors() { return authors; }
    public String loaderVersion() { return loaderVersion; }
    public LoaderList loaders() { return loaders; }
    public String sort() { return sort; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof Query)) return false;
        Query q = (Query) o;
        return text.equals(q.text) && category.equals(q.category) && gameVersions.equals(q.gameVersions)
                && tags.equals(q.tags) && license.equals(q.license) && deps.equals(q.deps)
                && authors.equals(q.authors) && Objects.equals(loaderVersion, q.loaderVersion)
                && Objects.equals(loaders, q.loaders) && sort.equals(q.sort);
    }

    @Override
    public int hashCode() {
        return Objects.hash(text, category, gameVersions, tags, license, deps, authors, loaderVersion, sort);
    }
}
