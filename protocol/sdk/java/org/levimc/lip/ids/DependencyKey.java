// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.ids;

/**
 * A classified key of {@code deps}: {@link #kind()} is "fake", "ignored", "virtual" or "normal"; field {@code short} is
 * spelled {@link #isShort()} in Java.
 */
public final class DependencyKey {
    public DependencyKey(String key, String kind, boolean isShort, String expanded,
            String id, String variant, String buildHint, String canonical) { throw new UnsupportedOperationException(); }

    public String key() { throw new UnsupportedOperationException(); }

    public String kind() { throw new UnsupportedOperationException(); }

    public boolean isShort() { throw new UnsupportedOperationException(); }

    public String expanded() { throw new UnsupportedOperationException(); }

    public String id() { throw new UnsupportedOperationException(); }

    public String variant() { throw new UnsupportedOperationException(); }

    public String buildHint() { throw new UnsupportedOperationException(); }

    public String canonical() { throw new UnsupportedOperationException(); }
}
