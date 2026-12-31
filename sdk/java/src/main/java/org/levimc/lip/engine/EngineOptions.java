package org.levimc.lip.engine;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** Environment options for {@link EngineFactory#open} (protocol/lip-sdk.3.scd, "engine"): {@link #side()} is "server" or "client". */
public final class EngineOptions {
    private final String side;
    private final String platform;
    private final String githubProxy;
    private final boolean legacyRoleVariants;
    private final List<String> protectedDirs;
    private final boolean concurrent;

    public EngineOptions(String side, String platform, String githubProxy,
            boolean legacyRoleVariants) {
        this(side, platform, githubProxy, legacyRoleVariants, null);
    }

    public EngineOptions(String side, String platform, String githubProxy,
            boolean legacyRoleVariants, List<String> protectedDirs) {
        this(side, platform, githubProxy, legacyRoleVariants, protectedDirs, false);
    }

    /** {@code concurrent} lets operations on one workspace overlap (protocol/lip-sdk.3.scd, "Concurrent operations"). */
    public EngineOptions(String side, String platform, String githubProxy,
            boolean legacyRoleVariants, List<String> protectedDirs, boolean concurrent) {
        this.concurrent = concurrent;
        this.side = side == null ? "" : side;
        this.platform = platform == null ? "" : platform;
        this.githubProxy = githubProxy;
        this.legacyRoleVariants = legacyRoleVariants;
        if (protectedDirs == null || protectedDirs.isEmpty()) {
            this.protectedDirs = Collections.emptyList();
        } else {
            List<String> norm = new ArrayList<>();
            for (String d : protectedDirs) {
                if (d == null) continue;
                String s = d.trim();
                while (s.startsWith("/")) s = s.substring(1);
                while (s.endsWith("/")) s = s.substring(0, s.length() - 1);
                if (!s.isEmpty() && !norm.contains(s)) norm.add(s);
            }
            this.protectedDirs = Collections.unmodifiableList(norm);
        }
    }

    public String side() { return side; }

    public String platform() { return platform; }

    public String githubProxy() { return githubProxy; }

    public boolean legacyRoleVariants() { return legacyRoleVariants; }

    public List<String> protectedDirs() { return protectedDirs; }

    public boolean concurrent() { return concurrent; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof EngineOptions)) return false;
        EngineOptions e = (EngineOptions) o;
        return concurrent == e.concurrent && legacyRoleVariants == e.legacyRoleVariants && side.equals(e.side) && platform.equals(e.platform)
                && Objects.equals(githubProxy, e.githubProxy) && protectedDirs.equals(e.protectedDirs);
    }

    @Override
    public int hashCode() {
        return Objects.hash(side, platform, githubProxy, legacyRoleVariants, protectedDirs, concurrent);
    }
}
