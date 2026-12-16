// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.versions;

/**
 * A build of the game, of the server or of the client, with the game versions it is a build of (prot/lip-sdk.3.scd,
 * "Game versions"; {@link Versions#parseGame}): its release {@code a.b.c} and, when it has one, its patch
 * {@code a.b.c-patch.d}. Immutable; equal when the builds, the build hints and whether they are previews are.
 */
public final class GameVersion {
    private GameVersion() { throw new UnsupportedOperationException(); }

    /** The build as its list writes it, such as "1.21.50.07". */
    public String build() { throw new UnsupportedOperationException(); }

    /** The release a.b.c, the numbers without leading zeros. */
    public String release() { throw new UnsupportedOperationException(); }

    /** The patch a.b.c-patch.d; null when the build has none. */
    public String patch() { throw new UnsupportedOperationException(); }

    /**
     * Its build hint (prot/lip-package.7.scd, "The game"): "windows" or "linux" for a build of the server, "" for the
     * client and from {@link Versions#parseGame}.
     */
    public String buildHint() { throw new UnsupportedOperationException(); }

    /** Whether its list names it a preview (a beta). */
    public boolean preview() { throw new UnsupportedOperationException(); }

    /** This build, named a preview or not. */
    public GameVersion withPreview(boolean preview) { throw new UnsupportedOperationException(); }

    /** This build with a build hint. */
    public GameVersion withBuildHint(String buildHint) { throw new UnsupportedOperationException(); }
}
