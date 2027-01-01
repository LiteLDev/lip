package org.levimc.lip;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** The environment of the workspaces of the host (protocol/lip-sdk.3.scd, "Host"): {@link #side()} is "server" or "client". */
public final class Profile {
    private final String side;
    private final String platform;
    private final boolean legacyRoleVariants;
    private final List<String> protectedDirs;
    private final boolean concurrent;

    public Profile(String side, String platform) {
        this(side, platform, false, null, false);
    }

    public Profile(String side, String platform, boolean legacyRoleVariants, List<String> protectedDirs,
            boolean concurrent) {
        this.side = side == null ? "" : side;
        this.platform = platform == null ? "" : platform;
        this.legacyRoleVariants = legacyRoleVariants;
        this.concurrent = concurrent;
        List<String> dirs = new ArrayList<>();
        if (protectedDirs != null) {
            for (String d : protectedDirs) {
                if (d == null) continue;
                String s = d.trim();
                while (s.startsWith("/")) s = s.substring(1);
                while (s.endsWith("/")) s = s.substring(0, s.length() - 1);
                if (!s.isEmpty() && !dirs.contains(s)) dirs.add(s);
            }
        }
        this.protectedDirs = Collections.unmodifiableList(dirs);
    }

    public String side() { return side; }

    public String platform() { return platform; }

    /** Whether role variants are read as an instance does (protocol/lip-workspace.7.scd, "Role variants"). */
    public boolean legacyRoleVariants() { return legacyRoleVariants; }

    /** The workspace-relative root directories that are never deleted, without the slashes around them. */
    public List<String> protectedDirs() { return protectedDirs; }

    /** Whether operations on one workspace may overlap (protocol/lip-sdk.3.scd, "Concurrent operations"). */
    public boolean concurrent() { return concurrent; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof Profile)) return false;
        Profile p = (Profile) o;
        return side.equals(p.side) && platform.equals(p.platform) && legacyRoleVariants == p.legacyRoleVariants
                && protectedDirs.equals(p.protectedDirs) && concurrent == p.concurrent;
    }

    @Override
    public int hashCode() {
        return Objects.hash(side, platform, legacyRoleVariants, protectedDirs, concurrent);
    }
}
