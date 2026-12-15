package org.levimc.lip.catalog;

/**
 * A build of the game that a launcher can set up an instance with ({@link InstallPlanner#setupTarget}). The launcher
 * implements it over its own list of builds; {@link GameReleases} has the helpers the SDK reads it with.
 */
public interface GameRelease {
    /** The version of the game, such as "1.21.132.1"; null when unknown. */
    String versionName();

    /** The build number; a larger one is newer among builds of the same version. */
    long versionCode();

    /** Whether the launcher lists it as a beta or preview build ({@link GameReleases#channelOf} apart). */
    boolean isBeta();
}
