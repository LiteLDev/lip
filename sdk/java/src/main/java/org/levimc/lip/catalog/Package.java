package org.levimc.lip.catalog;

import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Objects;

/** A mod as a client of the catalogue reads it (prot/lip-catalog.7.scd, "Members"). */
public final class Package {
    private final String identifier;
    private final String name;
    private final String description;
    private final String owner;
    private final String url;
    private final String license;
    private final String licenseFamily;
    private final List<String> tags;
    private final List<String> side;
    private final List<String> platform;
    private final Map<String, String> deps;
    private final long stars;
    private final Long downloads;
    private final double percentile;
    private final long heat;
    private final String updated;
    private final String created;
    private final long requiredBy;
    private final List<String> kinds;
    private final boolean modpack;
    private final Games games;
    private final List<String> versions;
    private final List<Variant> variants;
    private final String preferredVariant;
    private final List<Readme> readmes;

    public Package(String identifier, String name, String description, String owner, String url,
            String license, String licenseFamily, List<String> tags, List<String> side, List<String> platform,
            Map<String, String> deps, long stars, Long downloads, double percentile, long heat,
            String updated, String created, long requiredBy, List<String> kinds, boolean modpack,
            Games games, List<String> versions, List<Variant> variants, String preferredVariant,
            List<Readme> readmes) {
        this.identifier = identifier == null ? "" : identifier;
        this.name = name == null ? "" : name;
        this.description = description == null ? "" : description;
        this.owner = owner == null ? "" : owner;
        this.url = url == null ? "" : url;
        this.license = license;
        this.licenseFamily = licenseFamily == null ? "none" : licenseFamily;
        this.tags = list(tags);
        this.side = list(side);
        this.platform = list(platform);
        this.deps = deps == null ? Collections.<String, String>emptyMap()
                : Collections.unmodifiableMap(new LinkedHashMap<>(deps));
        this.stars = stars;
        this.downloads = downloads;
        this.percentile = percentile;
        this.heat = heat;
        this.updated = updated == null ? "" : updated;
        this.created = created == null ? "" : created;
        this.requiredBy = requiredBy;
        this.kinds = list(kinds);
        this.modpack = modpack;
        this.games = games;
        this.versions = list(versions);
        this.variants = list(variants);
        this.preferredVariant = preferredVariant == null ? "" : preferredVariant;
        this.readmes = list(readmes);
    }

    private static <T> List<T> list(List<T> l) {
        return l == null ? Collections.<T>emptyList() : Collections.unmodifiableList(new ArrayList<>(l));
    }

    public String identifier() { return identifier; }
    public String name() { return name; }
    public String description() { return description; }
    public String owner() { return owner; }
    public String url() { return url; }
    public String license() { return license; }
    public String licenseFamily() { return licenseFamily; }
    public List<String> tags() { return tags; }
    public List<String> side() { return side; }
    public List<String> platform() { return platform; }
    public Map<String, String> deps() { return deps; }
    public long stars() { return stars; }
    public Long downloads() { return downloads; }
    public double percentile() { return percentile; }
    public long heat() { return heat; }
    public String updated() { return updated; }
    public String created() { return created; }
    public long requiredBy() { return requiredBy; }
    public List<String> kinds() { return kinds; }
    public boolean modpack() { return modpack; }
    public Games games() { return games; }
    public List<String> versions() { return versions; }
    public List<Variant> variants() { return variants; }
    public String preferredVariant() { return preferredVariant; }
    public List<Readme> readmes() { return readmes; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof Package)) return false;
        Package p = (Package) o;
        return stars == p.stars && Double.compare(percentile, p.percentile) == 0 && heat == p.heat
                && requiredBy == p.requiredBy && modpack == p.modpack
                && identifier.equals(p.identifier) && name.equals(p.name) && description.equals(p.description)
                && owner.equals(p.owner) && url.equals(p.url) && Objects.equals(license, p.license)
                && licenseFamily.equals(p.licenseFamily) && tags.equals(p.tags) && side.equals(p.side)
                && platform.equals(p.platform) && deps.equals(p.deps) && Objects.equals(downloads, p.downloads)
                && updated.equals(p.updated) && created.equals(p.created) && kinds.equals(p.kinds)
                && Objects.equals(games, p.games) && versions.equals(p.versions) && variants.equals(p.variants)
                && preferredVariant.equals(p.preferredVariant) && readmes.equals(p.readmes);
    }

    @Override
    public int hashCode() {
        return Objects.hash(identifier, name, owner, stars, heat, updated);
    }

    @Override
    public String toString() {
        return "Package{" + identifier + "}";
    }
}
