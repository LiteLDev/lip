// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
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
