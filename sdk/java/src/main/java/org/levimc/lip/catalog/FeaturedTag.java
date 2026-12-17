package org.levimc.lip.catalog;

import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Objects;

/** A featured tag with its aliases and localized labels ("en", "zh-Hans", "zh-Hant"). */
public final class FeaturedTag {
    private final String id;
    private final List<String> aliases;
    private final Map<String, String> labels;

    public FeaturedTag(String id, List<String> aliases, Map<String, String> labels) {
        this.id = id == null ? "" : id;
        this.aliases = aliases == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(aliases));
        this.labels = labels == null ? Collections.<String, String>emptyMap()
                : Collections.unmodifiableMap(new LinkedHashMap<>(labels));
    }

    public String id() { return id; }
    public List<String> aliases() { return aliases; }
    public Map<String, String> labels() { return labels; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof FeaturedTag)) return false;
        FeaturedTag f = (FeaturedTag) o;
        return id.equals(f.id) && aliases.equals(f.aliases) && labels.equals(f.labels);
    }

    @Override
    public int hashCode() {
        return Objects.hash(id, aliases, labels);
    }
}
