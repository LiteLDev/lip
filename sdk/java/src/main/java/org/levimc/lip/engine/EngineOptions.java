package org.levimc.lip.engine;

/**
 * The environment of the operations of an engine (lip-sdk(3), {@code EngineOptions}; lip-workspace(7), "Environment and
 * layout"): its side, its platform, the GitHub proxy, whether role variants are read as an instance reads them, and the
 * directories of the Bedrock content of an instance. The side is "client" by default; the platform has no default.
 */
public final class EngineOptions {
    private String side = Engine.SIDE, platform, githubProxy;
    private boolean legacyRoleVariants;
    private BedrockLayout bedrockLayout;

    public EngineOptions() {
    }

    /** {@code "client"} or {@code "server"}; returns this. */
    public EngineOptions side(String side) {
        Engine.checkSide(side);
        this.side = side;
        return this;
    }

    /** The platform of the workspace, such as {@code "android-arm64"} or {@code "linux-x64"}; returns this. */
    public EngineOptions platform(String platform) {
        this.platform = platform;
        return this;
    }

    /** The GitHub proxy that applies when config.toml sets no {@code github_proxy}, or null; returns this. */
    public EngineOptions githubProxy(String githubProxy) {
        this.githubProxy = githubProxy;
        return this;
    }

    /** Reads role variants as an instance does (lip-workspace(7), "Role variants"); returns this. */
    public EngineOptions legacyRoleVariants(boolean on) {
        this.legacyRoleVariants = on;
        return this;
    }

    /** The directories of the Bedrock content of an instance, or null (by the side); returns this. */
    public EngineOptions bedrockLayout(BedrockLayout bedrockLayout) {
        this.bedrockLayout = bedrockLayout;
        return this;
    }

    public String side() {
        return side;
    }

    public String platform() {
        return platform;
    }

    public String githubProxy() {
        return githubProxy;
    }

    public boolean legacyRoleVariants() {
        return legacyRoleVariants;
    }

    public BedrockLayout bedrockLayout() {
        return bedrockLayout;
    }
}
