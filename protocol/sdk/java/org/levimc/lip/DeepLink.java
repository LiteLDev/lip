// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip;

/** A parsed {@code levimc:} link. */
public final class DeepLink {
    public DeepLink(String action, String modulePath, String version, String variant, String side) { throw new UnsupportedOperationException(); }

    public String action() { throw new UnsupportedOperationException(); }

    public String modulePath() { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    public String variant() { throw new UnsupportedOperationException(); }

    public String side() { throw new UnsupportedOperationException(); }

    public String packageArgument() { throw new UnsupportedOperationException(); }

    /** Fails with ERR_PKG_INVALID_ARGUMENT if the canonical link is invalid or changes the fields. */
    public String format() throws LipException { throw new UnsupportedOperationException(); }
}
