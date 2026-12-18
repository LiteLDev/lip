// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.engine;

import java.util.List;

/** Directories of Bedrock content in a workspace (prot/lip-workspace.7.scd, "Bedrock content"). */
public final class BedrockLayout {
    public BedrockLayout(String behaviorPacks, String resourcePacks, String worlds,
            boolean activatesLevel, String unavailableReason) { throw new UnsupportedOperationException(); }

    public BedrockLayout(String behaviorPacks, String resourcePacks, String skinPacks, String worlds,
            String worldsUnavailableReason, List<String> targetWorlds,
            boolean activatesLevel, String unavailableReason) { throw new UnsupportedOperationException(); }

    public String behaviorPacks() { throw new UnsupportedOperationException(); }

    public String resourcePacks() { throw new UnsupportedOperationException(); }

    public String skinPacks() { throw new UnsupportedOperationException(); }

    public String worlds() { throw new UnsupportedOperationException(); }

    public String worldsUnavailableReason() { throw new UnsupportedOperationException(); }

    public List<String> targetWorlds() { throw new UnsupportedOperationException(); }

    public boolean activatesLevel() { throw new UnsupportedOperationException(); }

    public String unavailableReason() { throw new UnsupportedOperationException(); }
}
