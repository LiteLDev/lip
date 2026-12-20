// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

/** Synthetic package returned by {@link SourceProvider#readPackage} or {@link SourceProvider#readLocal} (protocol/lip-sdk.3.scd, "Host interfaces"). */
public final class ProvidedPackage {
    public ProvidedPackage(byte[] manifest, ArchiveReader archive, boolean localStore,
            String contentType, String name) { throw new UnsupportedOperationException(); }

    public byte[] manifest() { throw new UnsupportedOperationException(); }

    public ArchiveReader archive() { throw new UnsupportedOperationException(); }

    public boolean localStore() { throw new UnsupportedOperationException(); }

    public String contentType() { throw new UnsupportedOperationException(); }

    public String name() { throw new UnsupportedOperationException(); }
}
