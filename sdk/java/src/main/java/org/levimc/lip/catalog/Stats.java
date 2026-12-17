package org.levimc.lip.catalog;

import java.util.Objects;

/** Popularity statistics of a mod (prot/lip-catalog.7.scd, "Popularity"). */
public final class Stats {
    private final long stars;
    private final Long downloads;
    private final double percentile;
    private final long heat;

    public Stats(long stars, Long downloads, double percentile, long heat) {
        this.stars = stars;
        this.downloads = downloads;
        this.percentile = percentile;
        this.heat = heat;
    }

    public long stars() {
        return stars;
    }

    public Long downloads() {
        return downloads;
    }

    public double percentile() {
        return percentile;
    }

    public long heat() {
        return heat;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof Stats)) return false;
        Stats s = (Stats) o;
        return stars == s.stars && Objects.equals(downloads, s.downloads)
                && Double.compare(percentile, s.percentile) == 0 && heat == s.heat;
    }

    @Override
    public int hashCode() {
        return Objects.hash(stars, downloads, percentile, heat);
    }
}
