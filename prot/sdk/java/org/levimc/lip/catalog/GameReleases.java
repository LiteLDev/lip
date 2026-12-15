// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.catalog;

/** Helpers over {@link GameRelease}: its channel and its order. */
public final class GameReleases {
    private GameReleases() { throw new UnsupportedOperationException(); }

    public static final String CHANNEL_RELEASE = "Release";

    public static final String CHANNEL_BETA = "Beta";

    /**
     * The channel a version name says: Bedrock numbers its builds major.minor.patch.build and gives preview (beta)
     * builds a build number of 20 or more, such as 1.21.60.21; release builds stay below it, such as 1.21.51.02.
     */
    public static String channelOf(String versionName) { throw new UnsupportedOperationException(); }

    /** Whether a build is a release: neither listed as a beta nor named as one ({@link #channelOf}). */
    public static boolean isRelease(GameRelease r) { throw new UnsupportedOperationException(); }

    /** Orders by version name numerically, the newest first, then by the build number, the largest first. */
    public static int compareNewestFirst(GameRelease a, GameRelease b) { throw new UnsupportedOperationException(); }
}
