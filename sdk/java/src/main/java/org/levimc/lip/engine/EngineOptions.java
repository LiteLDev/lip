package org.levimc.lip.engine;

import java.util.Objects;

/** Environment options for {@link EngineFactory#open} (prot/lip-sdk.3.scd, "engine"): {@link #side()} is "server" or "client". */
public final class EngineOptions {
    private final String side;
    private final String platform;
    private final String githubProxy;
    private final boolean legacyRoleVariants;
    private final BedrockLayout bedrockLayout;

    public EngineOptions(String side, String platform, String githubProxy,
            boolean legacyRoleVariants, BedrockLayout bedrockLayout) {
        this.side = side == null ? "" : side;
        this.platform = platform == null ? "" : platform;
        this.githubProxy = githubProxy;
        this.legacyRoleVariants = legacyRoleVariants;
        this.bedrockLayout = bedrockLayout;
    }

    public String side() { return side; }
    public String platform() { return platform; }
    public String githubProxy() { return githubProxy; }
    public boolean legacyRoleVariants() { return legacyRoleVariants; }
    public BedrockLayout bedrockLayout() { return bedrockLayout; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof EngineOptions)) return false;
        EngineOptions e = (EngineOptions) o;
        return legacyRoleVariants == e.legacyRoleVariants && side.equals(e.side) && platform.equals(e.platform)
                && Objects.equals(githubProxy, e.githubProxy) && Objects.equals(bedrockLayout, e.bedrockLayout);
    }

    @Override
    public int hashCode() {
        return Objects.hash(side, platform, githubProxy, legacyRoleVariants, bedrockLayout);
    }
}
