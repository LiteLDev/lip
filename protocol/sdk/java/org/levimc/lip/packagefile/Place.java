// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.packagefile;

/** One placement mapping of an asset (protocol/lip.toml.5.scd, "Places"). */
public final class Place {
    public Place(String src, String dest) { throw new UnsupportedOperationException(); }

    public String src() { throw new UnsupportedOperationException(); }

    public String dest() { throw new UnsupportedOperationException(); }
}
