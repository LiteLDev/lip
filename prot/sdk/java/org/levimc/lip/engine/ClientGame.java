// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.engine;

/**
 * The game (prot/lip-package.7.scd, "Dependency kinds"): the source {@code github.com/LiteLDev/minecraft[#v]}, compared
 * ASCII case-insensitively, and its legacy alias {@code github.com/LiteLDev/bds[#v]}, read as minecraft with the same
 * variant, name the game of a workspace, {@code v} being "", "windows" or "linux" (the build of the server; the client
 * takes only ""). It is a virtual package: no archive is read for it and nothing is installed by the engine; the host
 * satisfies a dependency on it with the game of the workspace, whose version must satisfy the range. The versions of
 * the game are written as the versions of the server are: a build a.b.c.d is the versions a.b.c and a.b.c-patch.d.
 */
public final class ClientGame {
    private ClientGame() { throw new UnsupportedOperationException(); }

    /** The location of the client game. */
    public static final String ID = "github.com/LiteLDev/minecraft";

    /** Whether {@code location} (a module path) names the client game. */
    public static boolean is(String location) { throw new UnsupportedOperationException(); }

    /**
     * Whether the key of "deps" ({@code id} or {@code id#variant}) names the game, minecraft or its alias bds, whatever
     * its variant (one other than "", "windows" and "linux" makes the key invalid).
     */
    public static boolean isDependency(String key) { throw new UnsupportedOperationException(); }

    /** Whether the key of "deps" is the game dependency of the client: the game (minecraft or bds) without a variant. */
    public static boolean isGameDependency(String key) { throw new UnsupportedOperationException(); }

    /** Whether {@code variant} is a variant of the game: "", "windows" or "linux". */
    public static boolean isGameVariant(String variant) { throw new UnsupportedOperationException(); }

    /**
     * The key of "deps" that names the game, written canonically: {@code github.com/LiteLDev/minecraft[#v]}, for
     * minecraft or bds with the same variant; null when the key does not name the game.
     */
    public static String canonicalDependency(String key) { throw new UnsupportedOperationException(); }

    /**
     * Whether the game version {@code game} satisfies {@code range} (a lip version range): its release does, or the
     * range contains "-patch" and its patch does; its patch is compared with no other range (prot/lip-catalog.7.scd,
     * "Compatibility of the client"). False for a range lip rejects or a game that is no version.
     */
    public static boolean satisfies(String game, String range) { throw new UnsupportedOperationException(); }
}
