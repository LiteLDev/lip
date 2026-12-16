package org.levimc.lip.versions;

/**
 * A build of the game, of the server or of the client, with the game versions it is a build of (lip-sdk(3), "Game
 * versions"; {@link Versions#parseGame}): its release {@code a.b.c} and, when it has one, its patch
 * {@code a.b.c-patch.d}. Immutable.
 */
public final class GameVersion {
    final String build;
    /** The build as its list writes it, such as "1.21.50.07". */
    public String build() {
        return build;
    }
    final String release;
    /** The release a.b.c, the numbers without leading zeros. */
    public String release() {
        return release;
    }
    final String patch;
    /** The patch a.b.c-patch.d; null when the build has none. */
    public String patch() {
        return patch;
    }
    final String buildHint;
    /**
     * Its build hint (lip-package(7), "The game"): "windows" or "linux" for a build of the server, "" for the client
     * and from {@link Versions#parseGame}.
     */
    public String buildHint() {
        return buildHint;
    }
    final boolean preview;
    /** Whether its list names it a preview (a beta). */
    public boolean preview() {
        return preview;
    }

    GameVersion(String build, String release, String patch, String buildHint, boolean preview) {
        this.build = build;
        this.release = release;
        this.patch = patch;
        this.buildHint = buildHint == null ? "" : buildHint;
        this.preview = preview;
    }

    /** This build, named a preview or not. */
    public GameVersion withPreview(boolean preview) {
        return preview == this.preview ? this : new GameVersion(build, release, patch, buildHint, preview);
    }

    /** This build with a build hint. */
    public GameVersion withBuildHint(String buildHint) {
        String h = buildHint == null ? "" : buildHint;
        return h.equals(this.buildHint) ? this : new GameVersion(build, release, patch, h, preview);
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof GameVersion)) return false;
        GameVersion g = (GameVersion) o;
        return build.equals(g.build) && buildHint.equals(g.buildHint) && preview == g.preview;
    }

    @Override
    public int hashCode() {
        return (build.hashCode() * 31 + buildHint.hashCode()) * 31 + (preview ? 1 : 0);
    }

    @Override
    public String toString() {
        return build + (buildHint.isEmpty() ? "" : " " + buildHint) + (preview ? " (preview)" : "");
    }
}
