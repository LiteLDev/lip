package org.levimc.lip.versions;

import java.util.Objects;

/** A build of the game (protocol/lip-sdk.3.scd, "Game versions"; protocol/lip-package.7.scd, "Game versions"). */
public final class GameVersion {
    private final String build;
    private final String release;
    private final String patch;
    private final String buildHint;
    private final boolean preview;

    public GameVersion(String build, String release, String patch, String buildHint, boolean preview) {
        this.build = build;
        this.release = release;
        this.patch = patch;
        this.buildHint = buildHint == null ? "" : buildHint;
        this.preview = preview;
    }

    public String build() {
        return build;
    }

    public String release() {
        return release;
    }

    public String patch() {
        return patch;
    }

    public String buildHint() {
        return buildHint;
    }

    public boolean preview() {
        return preview;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof GameVersion)) return false;
        GameVersion g = (GameVersion) o;
        return Objects.equals(build, g.build)
                && Objects.equals(release, g.release)
                && Objects.equals(patch, g.patch)
                && Objects.equals(buildHint, g.buildHint)
                && preview == g.preview;
    }

    @Override
    public int hashCode() {
        return Objects.hash(build, release, patch, buildHint, preview);
    }

    @Override
    public String toString() {
        return build + (buildHint.isEmpty() ? "" : " " + buildHint) + (preview ? " (preview)" : "");
    }
}
