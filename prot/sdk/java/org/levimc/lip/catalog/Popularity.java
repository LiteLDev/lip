// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.catalog;

import java.util.List;
import java.util.Map;

/**
 * The popularity of the packages of the catalogue (prot/lip-catalog.7.scd, "Popularity"), which every client computes
 * the same way over the whole catalogue index: for a package, k is the larger of how many packages have more stars and
 * how many have more downloads, its percentile k / N, and its heat round(sqrt((S[k] + 1) * (D[k] + 1))) - 1, S and D
 * the stars and downloads sorted from the most.
 */
public final class Popularity {
    private Popularity() { throw new UnsupportedOperationException(); }

    /** One entry of the index: its id as given, its stars and its downloads, each read as {@link #count}. */
    public static final class Entry {
        public String id() { throw new UnsupportedOperationException(); }

        public double stars() { throw new UnsupportedOperationException(); }

        public double downloads() { throw new UnsupportedOperationException(); }

        public Entry(String id, double stars, double downloads) { throw new UnsupportedOperationException(); }
    }

    /** The rank of a package. */
    public static final class Stat {
        private Stat() { throw new UnsupportedOperationException(); }

        public int k() { throw new UnsupportedOperationException(); }

        public double percentile() { throw new UnsupportedOperationException(); }

        public long heat() { throw new UnsupportedOperationException(); }
    }

    /**
     * A count of the catalogue (stars, downloads) as prot/lip-catalog.7.scd, "Members", reads it: a non-negative
     * integer; a negative value, a value with a fraction and NaN are 0.
     */
    public static double count(double v) { throw new UnsupportedOperationException(); }

    /**
     * The rank of every entry, by id, in the order of the entries left in: an entry whose id is missing or empty, or
     * equal ASCII case-insensitively to the id of an entry before it, is left out before ranking.
     */
    public static Map<String, Stat> compute(List<Entry> entries) { throw new UnsupportedOperationException(); }
}
