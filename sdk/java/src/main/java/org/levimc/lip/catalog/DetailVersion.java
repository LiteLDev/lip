package org.levimc.lip.catalog;

import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Objects;

/** One version in a mod file (prot/lip-catalog.7.scd, "Members"). */
public final class DetailVersion {
    private final String version;
    private final Integer format;
    private final String released;
    private final Map<String, List<Entry>> variants;
    private final Games games;
    private final List<String> clientBuilds;

    public DetailVersion(String version, Integer format, String released,
            Map<String, List<Entry>> variants, Games games, List<String> clientBuilds) {
        this.version = version == null ? "" : version;
        this.format = format;
        this.released = released == null ? "" : released;
        if (variants == null) {
            this.variants = null;
        } else {
            Map<String, List<Entry>> copy = new LinkedHashMap<>();
            for (Map.Entry<String, List<Entry>> e : variants.entrySet()) {
                copy.put(e.getKey(), e.getValue() == null ? Collections.<Entry>emptyList()
                        : Collections.unmodifiableList(new ArrayList<>(e.getValue())));
            }
            this.variants = Collections.unmodifiableMap(copy);
        }
        this.games = games;
        this.clientBuilds = clientBuilds == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(clientBuilds));
    }

    public String version() {
        return version;
    }

    public Integer format() {
        return format;
    }

    public String released() {
        return released;
    }

    public Map<String, List<Entry>> variants() {
        return variants;
    }

    public Games games() {
        return games;
    }

    public List<String> clientBuilds() {
        return clientBuilds;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof DetailVersion)) return false;
        DetailVersion v = (DetailVersion) o;
        return version.equals(v.version) && Objects.equals(format, v.format) && released.equals(v.released)
                && Objects.equals(variants, v.variants) && Objects.equals(games, v.games)
                && clientBuilds.equals(v.clientBuilds);
    }

    @Override
    public int hashCode() {
        return Objects.hash(version, format, released, variants, games, clientBuilds);
    }
}
