// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.ids;

/**
 * A classified key of {@code deps} (protocol/lip-sdk.3.scd, "Dependency kinds"): {@link #kind()} is "fake", "ignored",
 * "virtual" or "normal"; field {@code short} is spelled {@link #isShort()} in Java.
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
