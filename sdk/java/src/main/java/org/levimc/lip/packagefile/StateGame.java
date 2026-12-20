package org.levimc.lip.packagefile;

/** The {@code game} of a state file (protocol/state.json.5.scd, "Members"). */
public final class StateGame {
    private final String build;
    private final String buildHint;

    public StateGame(String build, String buildHint) {
        this.build = build;
        this.buildHint = buildHint;
    }

    /** The build of the game. */
    public String build() {
        return build;
    }

    /** "", "windows" or "linux" ({@code build_hint}). */
    public String buildHint() {
        return buildHint;
    }

    @java.lang.Override
    public boolean equals(Object o) {
        if (!(o instanceof StateGame)) return false;
        StateGame other = (StateGame) o;
        return java.util.Objects.equals(build, other.build) && java.util.Objects.equals(buildHint, other.buildHint);
    }

    @java.lang.Override
    public int hashCode() {
        return java.util.Objects.hash(build, buildHint);
    }

    @java.lang.Override
    public String toString() {
        return "StateGame{" + "build=" + build + ", " + "buildHint=" + buildHint + "}";
    }
}
