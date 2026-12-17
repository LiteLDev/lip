// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

/** Popularity statistics of a mod (prot/lip-catalog.7.scd, "Popularity"). */
public final class Stats {
    public Stats(long stars, Long downloads, double percentile, long heat) { throw new UnsupportedOperationException(); }

    public long stars() { throw new UnsupportedOperationException(); }

    public Long downloads() { throw new UnsupportedOperationException(); }

    public double percentile() { throw new UnsupportedOperationException(); }

    public long heat() { throw new UnsupportedOperationException(); }
}
