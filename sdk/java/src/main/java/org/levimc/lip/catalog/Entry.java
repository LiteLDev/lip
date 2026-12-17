package org.levimc.lip.catalog;

import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.Map;
import java.util.Objects;

/** One entry of a variant in a mod file (prot/lip-catalog.7.scd, "Members"). */
public final class Entry {
    private final String side;
    private final String platform;
    private final Map<String, String> deps;

    public Entry(String side, String platform, Map<String, String> deps) {
        this.side = side == null ? "" : side;
        this.platform = platform == null ? "" : platform;
        this.deps = deps == null ? Collections.<String, String>emptyMap()
                : Collections.unmodifiableMap(new LinkedHashMap<>(deps));
    }

    public String side() {
        return side;
    }

    public String platform() {
        return platform;
    }

    public Map<String, String> deps() {
        return deps;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof Entry)) return false;
        Entry e = (Entry) o;
        return side.equals(e.side) && platform.equals(e.platform) && deps.equals(e.deps);
    }

    @Override
    public int hashCode() {
        return Objects.hash(side, platform, deps);
    }
}
