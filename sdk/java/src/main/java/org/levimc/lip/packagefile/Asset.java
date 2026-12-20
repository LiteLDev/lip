package org.levimc.lip.packagefile;

import java.util.List;

/** An asset of an entry (protocol/lip.toml.5.scd, "Keys"). */
public final class Asset {
    private final String type;
    private final List<String> urls;
    private final String src;
    private final List<Place> place;

    public Asset(String type, List<String> urls, String src, List<Place> place) {
        this.type = type;
        this.urls = urls == null ? java.util.Collections.emptyList() : java.util.Collections.unmodifiableList(new java.util.ArrayList<>(urls));
        this.src = src;
        this.place = place == null ? java.util.Collections.emptyList() : java.util.Collections.unmodifiableList(new java.util.ArrayList<>(place));
    }

    /** "self", "zip", "mcmod", "mcpack", "mcaddon" or "mcworld". */
    public String type() {
        return type;
    }

    public List<String> urls() {
        return urls;
    }

    /** The file of the archive of the package that is the asset (an embedded asset); null when none. */
    public String src() {
        return src;
    }

    public List<Place> place() {
        return place;
    }

    @java.lang.Override
    public boolean equals(Object o) {
        if (!(o instanceof Asset)) return false;
        Asset other = (Asset) o;
        return java.util.Objects.equals(type, other.type) && java.util.Objects.equals(urls, other.urls) && java.util.Objects.equals(src, other.src) && java.util.Objects.equals(place, other.place);
    }

    @java.lang.Override
    public int hashCode() {
        return java.util.Objects.hash(type, urls, src, place);
    }

    @java.lang.Override
    public String toString() {
        return "Asset{" + "type=" + type + ", " + "urls=" + urls + ", " + "src=" + src + ", " + "place=" + place + "}";
    }
}
