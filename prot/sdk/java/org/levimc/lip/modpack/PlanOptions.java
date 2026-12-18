// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.modpack;

/** Directory overrides for {@link Modpack#plan} (prot/lip-sdk.3.scd, "modpack"). */
public final class PlanOptions {
    public PlanOptions(String behaviorPacks, String resourcePacks, String skinPacks, String worlds) { throw new UnsupportedOperationException(); }

    public String behaviorPacks() { throw new UnsupportedOperationException(); }

    public String resourcePacks() { throw new UnsupportedOperationException(); }

    public String skinPacks() { throw new UnsupportedOperationException(); }

    public String worlds() { throw new UnsupportedOperationException(); }
}
