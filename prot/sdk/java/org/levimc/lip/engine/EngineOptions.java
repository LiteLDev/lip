// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.engine;

/**
 * The environment of the operations of an engine (prot/lip-sdk.3.scd, {@code EngineOptions}; prot/lip-workspace.7.scd,
 * "Environment and layout"): its side, its platform, the GitHub proxy, whether role variants are read as an instance
 * reads them, and the directories of the Bedrock content of an instance. The side is "client" by default; the platform
 * has no default.
 */
public final class EngineOptions {
    public EngineOptions() { throw new UnsupportedOperationException(); }

    /** {@code "client"} or {@code "server"}; returns this. */
    public EngineOptions side(String side) { throw new UnsupportedOperationException(); }

    /** The platform of the workspace, such as {@code "android-arm64"} or {@code "linux-x64"}; returns this. */
    public EngineOptions platform(String platform) { throw new UnsupportedOperationException(); }

    /** The GitHub proxy that applies when config.toml sets no {@code github_proxy}, or null; returns this. */
    public EngineOptions githubProxy(String githubProxy) { throw new UnsupportedOperationException(); }

    /** Reads role variants as an instance does (prot/lip-workspace.7.scd, "Role variants"); returns this. */
    public EngineOptions legacyRoleVariants(boolean on) { throw new UnsupportedOperationException(); }

    /** The directories of the Bedrock content of an instance, or null (by the side); returns this. */
    public EngineOptions bedrockLayout(BedrockLayout bedrockLayout) { throw new UnsupportedOperationException(); }

    public String side() { throw new UnsupportedOperationException(); }

    public String platform() { throw new UnsupportedOperationException(); }

    public String githubProxy() { throw new UnsupportedOperationException(); }

    public boolean legacyRoleVariants() { throw new UnsupportedOperationException(); }

    public BedrockLayout bedrockLayout() { throw new UnsupportedOperationException(); }
}
