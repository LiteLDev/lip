package org.levimc.lip.catalog;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;

/**
 * lip's popularity of the catalogue's packages, which every LeviMC client computes the same way, over the whole
 * catalogue index (before any side, platform, search or filter).
 * <p>
 * For a package, aboveS is how many packages have more stars and aboveD how many have more downloads (a missing count
 * is 0, and so is a negative count or one with a fraction); k = max(aboveS, aboveD) and the percentile p = k / N. The
 * heat value shown is round(sqrt((S[k] + 1) * (D[k] + 1))) - 1, with S and D the stars and downloads sorted in
 * descending order.
 */
public final class Popularity {
    private Popularity() {
    }

    /**
     * A count of the catalogue (stars, downloads) as lip-catalog(7) reads it ("Members"): a non-negative integer; a
     * negative value, a value with a fraction and NaN are read as missing, 0.
     */
    public static double count(double v) {
        return Double.isNaN(v) || v <= 0 || v != Math.floor(v) ? 0 : v;
    }

    /**
     * One index entry: its id as given, and its stars and its downloads, each read as {@link #count}: a negative
     * count, a count with a fraction and NaN are 0 (lip-catalog(7), "Members").
     */
    public static final class Entry {
        final String id;
        public String id() {
            return id;
        }
        final double stars;
        public double stars() {
            return stars;
        }
        final double downloads;
        public double downloads() {
            return downloads;
        }

        public Entry(String id, double stars, double downloads) {
            this.id = id;
            this.stars = count(stars);
            this.downloads = count(downloads);
        }
    }

    /** A package's rank. */
    public static final class Stat {
        final int k;
        public int k() {
            return k;
        }
        final double percentile;
        public double percentile() {
            return percentile;
        }
        final long heat;
        public long heat() {
            return heat;
        }

        Stat(int k, double percentile, long heat) {
            this.k = k;
            this.percentile = percentile;
            this.heat = heat;
        }
    }

    /**
     * The rank of every entry by id. As the catalogue's index is read (lip-catalog(7), "Members"), an entry whose id
     * is missing or empty, or equal ASCII case-insensitively to the id of an entry before it, is left out before
     * ranking; ids are read and compared as given, white space included, and N counts only the entries left in. The
     * map iterates over the entries left in, in their order.
     */
    public static Map<String, Stat> compute(List<Entry> entries) {
        List<Entry> mods = new ArrayList<>();
        Set<String> seen = new HashSet<>();
        for (Entry e : entries) {
            if (e == null || e.id == null || e.id.isEmpty()) continue;
            if (seen.add(CatalogStrings.asciiLower(e.id))) mods.add(e);
        }
        int n = mods.size();
        double[] s = new double[n];
        double[] d = new double[n];
        for (int i = 0; i < n; i++) {
            s[i] = mods.get(i).stars;
            d[i] = mods.get(i).downloads;
        }
        Arrays.sort(s);
        Arrays.sort(d);
        Map<String, Stat> out = new LinkedHashMap<>();
        for (Entry e : mods) {
            int k = Math.max(above(s, e.stars), above(d, e.downloads));
            // S[k] and D[k] in descending order are the ascending arrays' n-1-k.
            double sk = s[n - 1 - k], dk = d[n - 1 - k];
            long heat = Math.round(Math.sqrt((sk + 1.0) * (dk + 1.0))) - 1;
            out.put(e.id, new Stat(k, (double) k / n, heat));
        }
        return out;
    }

    /** How many values of ascending are greater than v. */
    private static int above(double[] ascending, double v) {
        int lo = 0, hi = ascending.length;
        while (lo < hi) {
            int mid = (lo + hi) >>> 1;
            if (ascending[mid] <= v) lo = mid + 1;
            else hi = mid;
        }
        return ascending.length - lo;
    }

    /**
     * Sets the percentile and heat of the details that have none (a catalogue copy of an older launcher) from the
     * details' own counts, the closest to the whole index there is without it.
     */
    static void fillMissing(List<CatalogModels.Detail> details) {
        boolean missing = false;
        for (CatalogModels.Detail x : details) {
            if (x != null && (x.catalogPercentile == null || x.catalogHeat == null)) {
                missing = true;
                break;
            }
        }
        if (!missing) return;
        List<Entry> entries = new ArrayList<>();
        for (CatalogModels.Detail x : details) {
            if (x != null) entries.add(new Entry(CatalogStrings.trim(x.id), x.stars, x.downloads));
        }
        Map<String, Stat> stats = compute(entries);
        for (CatalogModels.Detail x : details) {
            if (x == null || x.catalogPercentile != null && x.catalogHeat != null) continue;
            Stat st = stats.get(CatalogStrings.trim(x.id));
            if (st != null) {
                x.catalogPercentile = st.percentile;
                x.catalogHeat = st.heat;
            }
        }
    }
}
