// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.engine;

/** A content package read from a local path by {@link EngineFactory#readLocal} (protocol/lip-sdk.3.scd, "engine"). */
public final class LocalPackage {
    public LocalPackage(String id, String version, String name, String type, byte[] manifest) { throw new UnsupportedOperationException(); }

    public String id() { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    public String name() { throw new UnsupportedOperationException(); }

    public String type() { throw new UnsupportedOperationException(); }

    public byte[] manifest() { throw new UnsupportedOperationException(); }
}
