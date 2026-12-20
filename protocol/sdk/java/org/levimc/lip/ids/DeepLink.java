// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.ids;

/** A parsed {@code levimc:} link (protocol/lip-uri.7.scd; protocol/lip-sdk.3.scd, "ids"). */
public final class DeepLink {
    public DeepLink(String action, String modulePath, String version, String variant, String side) { throw new UnsupportedOperationException(); }

    public String action() { throw new UnsupportedOperationException(); }

    public String modulePath() { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    public String variant() { throw new UnsupportedOperationException(); }

    public String side() { throw new UnsupportedOperationException(); }

    public String packageArgument() { throw new UnsupportedOperationException(); }
}
