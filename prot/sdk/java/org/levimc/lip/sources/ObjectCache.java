// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.sources;

/** In-memory cache of git objects fetched by {@link GitRemote}; writes no file (prot/lip-sdk.3.scd, "sources"). */
public final class ObjectCache {
    public ObjectCache() { throw new UnsupportedOperationException(); }
}
