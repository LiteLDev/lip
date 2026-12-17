package org.levimc.lip.catalog;

import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Objects;

/** One version of an offered variant with its dependency ranges (prot/lip-catalog.7.scd). */
public final class VariantVersion {
    private final String version;
    private final boolean prerelease;
    private final Map<String, String> deps;
    private final List<String> loaderRanges;
    private final List<String> gameRanges;
    private final List<String> games;
    private final boolean modpack;

    public VariantVersion(String version, boolean prerelease, Map<String, String> deps,
            List<String> loaderRanges, List<String> gameRanges, List<String> games, boolean modpack) {
        this.version = version == null ? "" : version;
        this.prerelease = prerelease;
        this.deps = deps == null ? Collections.<String, String>emptyMap()
                : Collections.unmodifiableMap(new LinkedHashMap<>(deps));
        this.loaderRanges = loaderRanges == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(loaderRanges));
        this.gameRanges = gameRanges == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(gameRanges));
        this.games = games == null ? null : Collections.unmodifiableList(new ArrayList<>(games));
        this.modpack = modpack;
    }

    public String version() { return version; }
    public boolean prerelease() { return prerelease; }
    public Map<String, String> deps() { return deps; }
    public List<String> loaderRanges() { return loaderRanges; }
    public List<String> gameRanges() { return gameRanges; }
    public List<String> games() { return games; }
    public boolean modpack() { return modpack; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof VariantVersion)) return false;
        VariantVersion v = (VariantVersion) o;
        return prerelease == v.prerelease && modpack == v.modpack && version.equals(v.version)
                && deps.equals(v.deps) && loaderRanges.equals(v.loaderRanges)
                && gameRanges.equals(v.gameRanges) && Objects.equals(games, v.games);
    }

    @Override
    public int hashCode() {
        return Objects.hash(version, prerelease, deps, loaderRanges, gameRanges, games, modpack);
    }
}
