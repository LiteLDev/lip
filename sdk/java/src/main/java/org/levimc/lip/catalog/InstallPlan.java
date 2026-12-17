package org.levimc.lip.catalog;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/**
 * Install decision returned by {@link Catalog#decide} (prot/lip-catalog.7.scd, "Installing from the catalogue"):
 * {@link #action()} is "install", "upgrade", "downgrade", "mark" or "reinstall", and {@link #blocker()} is an
 * {@code ErrorCodes} constant or null.
 */
public final class InstallPlan {
    private final String version;
    private final boolean needsLoader;
    private final List<String> loaderChoices;
    private final String loaderVersion;
    private final boolean loaderDowngrade;
    private final String action;
    private final String blocker;

    public InstallPlan(String version, boolean needsLoader, List<String> loaderChoices, String loaderVersion,
            boolean loaderDowngrade, String action, String blocker) {
        this.version = version;
        this.needsLoader = needsLoader;
        this.loaderChoices = loaderChoices == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(loaderChoices));
        this.loaderVersion = loaderVersion;
        this.loaderDowngrade = loaderDowngrade;
        this.action = action == null ? "" : action;
        this.blocker = blocker;
    }

    public String version() { return version; }
    public boolean needsLoader() { return needsLoader; }
    public List<String> loaderChoices() { return loaderChoices; }
    public String loaderVersion() { return loaderVersion; }
    public boolean loaderDowngrade() { return loaderDowngrade; }
    public String action() { return action; }
    public String blocker() { return blocker; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof InstallPlan)) return false;
        InstallPlan p = (InstallPlan) o;
        return needsLoader == p.needsLoader && loaderDowngrade == p.loaderDowngrade
                && Objects.equals(version, p.version) && loaderChoices.equals(p.loaderChoices)
                && Objects.equals(loaderVersion, p.loaderVersion) && action.equals(p.action)
                && Objects.equals(blocker, p.blocker);
    }

    @Override
    public int hashCode() {
        return Objects.hash(version, needsLoader, loaderChoices, loaderVersion, loaderDowngrade, action, blocker);
    }
}
