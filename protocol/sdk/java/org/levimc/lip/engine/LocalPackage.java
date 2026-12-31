// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.engine;

/** A content package read from a local path by {@link EngineFactory#readLocal}. */
public final class LocalPackage {
    public LocalPackage(String id, String version, String name, String type, byte[] manifest) { throw new UnsupportedOperationException(); }

    public String id() { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    public String name() { throw new UnsupportedOperationException(); }

    public String type() { throw new UnsupportedOperationException(); }

    public byte[] manifest() { throw new UnsupportedOperationException(); }
}
