package org.levimc.lip.catalog;

import java.util.Objects;

import org.levimc.lip.versions.GameVersion;

/**
 * Input to {@link Catalog#decide} (prot/lip-catalog.7.scd, "Installing from the catalogue"): field {@code package} is
 * spelled {@link #pkg()} in Java.
 */
public final class PlanInput {
    private final Variant variant;
    private final String version;
    private final GameVersion game;
    private final LoaderList loaders;
    private final InstallState loader;
    private final InstallState pkg;
    private final String loaderVersion;

    public PlanInput(Variant variant, String version, GameVersion game, LoaderList loaders,
            InstallState loader, InstallState pkg, String loaderVersion) {
        this.variant = variant;
        this.version = version;
        this.game = game;
        this.loaders = loaders;
        this.loader = loader;
        this.pkg = pkg;
        this.loaderVersion = loaderVersion;
    }

    public Variant variant() { return variant; }
    public String version() { return version; }
    public GameVersion game() { return game; }
    public LoaderList loaders() { return loaders; }
    public InstallState loader() { return loader; }
    public InstallState pkg() { return pkg; }
    public String loaderVersion() { return loaderVersion; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof PlanInput)) return false;
        PlanInput p = (PlanInput) o;
        return Objects.equals(variant, p.variant) && Objects.equals(version, p.version)
                && Objects.equals(game, p.game) && Objects.equals(loaders, p.loaders)
                && Objects.equals(loader, p.loader) && Objects.equals(pkg, p.pkg)
                && Objects.equals(loaderVersion, p.loaderVersion);
    }

    @Override
    public int hashCode() {
        return Objects.hash(variant, version, game, loaders, loader, pkg, loaderVersion);
    }
}
