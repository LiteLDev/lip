// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.engine;

/** Environment options for {@link EngineFactory#open} (prot/lip-sdk.3.scd, "engine"): {@link #side()} is "server" or "client". */
public final class EngineOptions {
    public EngineOptions(String side, String platform, String githubProxy,
            boolean legacyRoleVariants, BedrockLayout bedrockLayout) { throw new UnsupportedOperationException(); }

    public EngineOptions(String side, String platform, String githubProxy,
            boolean legacyRoleVariants, BedrockLayout bedrockLayout, String curseForgeApiKey) { throw new UnsupportedOperationException(); }

    public String side() { throw new UnsupportedOperationException(); }

    public String platform() { throw new UnsupportedOperationException(); }

    public String githubProxy() { throw new UnsupportedOperationException(); }

    public boolean legacyRoleVariants() { throw new UnsupportedOperationException(); }

    public BedrockLayout bedrockLayout() { throw new UnsupportedOperationException(); }

    public String curseForgeApiKey() { throw new UnsupportedOperationException(); }
}
