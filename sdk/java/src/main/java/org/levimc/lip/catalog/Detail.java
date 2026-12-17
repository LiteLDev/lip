package org.levimc.lip.catalog;

import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Objects;

/** The file of a mod (prot/lip-catalog.7.scd, "Members"). */
public final class Detail {
    private final String id;
    private final String name;
    private final String description;
    private final String owner;
    private final String url;
    private final String repository;
    private final String license;
    private final List<String> tags;
    private final List<String> side;
    private final List<String> platform;
    private final Map<String, String> deps;
    private final long stars;
    private final Long downloads;
    private final String updated;
    private final String created;
    private final long requiredBy;
    private final List<String> kinds;
    private final Games games;
    private final DetailLatest latest;
    private final Map<String, DetailDependency> dependencies;
    private final List<DetailVersion> versions;
    private final List<Readme> readmes;

    public Detail(String id, String name, String description, String owner, String url, String repository,
            String license, List<String> tags, List<String> side, List<String> platform, Map<String, String> deps,
            long stars, Long downloads, String updated, String created, long requiredBy, List<String> kinds,
            Games games, DetailLatest latest, Map<String, DetailDependency> dependencies,
            List<DetailVersion> versions, List<Readme> readmes) {
        this.id = id == null ? "" : id;
        this.name = name == null ? "" : name;
        this.description = description == null ? "" : description;
        this.owner = owner == null ? "" : owner;
        this.url = url == null ? "" : url;
        this.repository = repository == null ? "" : repository;
        this.license = license;
        this.tags = list(tags);
        this.side = list(side);
        this.platform = list(platform);
        this.deps = deps == null ? Collections.<String, String>emptyMap()
                : Collections.unmodifiableMap(new LinkedHashMap<>(deps));
        this.stars = stars;
        this.downloads = downloads;
        this.updated = updated == null ? "" : updated;
        this.created = created == null ? "" : created;
        this.requiredBy = requiredBy;
        this.kinds = list(kinds);
        this.games = games;
        this.latest = latest;
        this.dependencies = dependencies == null ? Collections.<String, DetailDependency>emptyMap()
                : Collections.unmodifiableMap(new LinkedHashMap<>(dependencies));
        this.versions = list(versions);
        this.readmes = list(readmes);
    }

    private static <T> List<T> list(List<T> l) {
        return l == null ? Collections.<T>emptyList() : Collections.unmodifiableList(new ArrayList<>(l));
    }

    public String id() { return id; }
    public String name() { return name; }
    public String description() { return description; }
    public String owner() { return owner; }
    public String url() { return url; }
    public String repository() { return repository; }
    public String license() { return license; }
    public List<String> tags() { return tags; }
    public List<String> side() { return side; }
    public List<String> platform() { return platform; }
    public Map<String, String> deps() { return deps; }
    public long stars() { return stars; }
    public Long downloads() { return downloads; }
    public String updated() { return updated; }
    public String created() { return created; }
    public long requiredBy() { return requiredBy; }
    public List<String> kinds() { return kinds; }
    public Games games() { return games; }
    public DetailLatest latest() { return latest; }
    public Map<String, DetailDependency> dependencies() { return dependencies; }
    public List<DetailVersion> versions() { return versions; }
    public List<Readme> readmes() { return readmes; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof Detail)) return false;
        Detail d = (Detail) o;
        return stars == d.stars && requiredBy == d.requiredBy && id.equals(d.id) && name.equals(d.name)
                && description.equals(d.description) && owner.equals(d.owner) && url.equals(d.url)
                && repository.equals(d.repository) && Objects.equals(license, d.license)
                && tags.equals(d.tags) && side.equals(d.side) && platform.equals(d.platform)
                && deps.equals(d.deps) && Objects.equals(downloads, d.downloads)
                && updated.equals(d.updated) && created.equals(d.created) && kinds.equals(d.kinds)
                && Objects.equals(games, d.games) && Objects.equals(latest, d.latest)
                && dependencies.equals(d.dependencies) && versions.equals(d.versions) && readmes.equals(d.readmes);
    }

    @Override
    public int hashCode() {
        return Objects.hash(id, name, owner, stars, updated, versions);
    }
}
