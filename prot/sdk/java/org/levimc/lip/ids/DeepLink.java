// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.ids;

/**
 * A link that asks to install a package (prot/lip-uri.7.scd, "Reading a link"):
 * {@code levimc://install/<module path>?variant=<v>&version=<semver>&side=<client|server>}, its parameters in any
 * order.
 * A link without {@code side} names the side of the program that reads it: {@link #SIDE_CLIENT}, as the SDK reads
 * links for the launchers ({@link #namesSide} tells whether the link named it).
 */
public final class DeepLink {
    private DeepLink() { throw new UnsupportedOperationException(); }

    /** Thrown for an invalid link, with the reason. */
    public static final class InvalidException extends Exception {
        private InvalidException() { throw new UnsupportedOperationException(); }
    }

    public static final String SCHEME = "levimc";

    public static final String SIDE_CLIENT = "client";

    public static final String SIDE_SERVER = "server";

    /** The module path, its case kept. */
    public String modulePath() { throw new UnsupportedOperationException(); }

    /** The version, or "" when the link names none. */
    public String version() { throw new UnsupportedOperationException(); }

    /** The variant, or "" for the default variant. */
    public String variant() { throw new UnsupportedOperationException(); }

    /** {@link #SIDE_CLIENT} or {@link #SIDE_SERVER}. */
    public String side() { throw new UnsupportedOperationException(); }

    /** Whether the link names its side; when it does not, {@link #side} is {@link #SIDE_CLIENT}. */
    public boolean namesSide() { throw new UnsupportedOperationException(); }

    /** Whether {@code uri} is of the scheme {@code levimc} (ASCII case-insensitively), valid or not. */
    public static boolean isLink(String uri) { throw new UnsupportedOperationException(); }

    /**
     * The link of a command line: the argument after {@code --uri}, the value of {@code --uri=<link>}, or else the
     * first argument that is a link ({@link #isLink}), as Windows passes it ("%1"); null when there is none. The link
     * is returned as it is given, so that {@link #parse} rejects one with white space around it.
     */
    public static String linkFromArgs(java.util.List<String> args) { throw new UnsupportedOperationException(); }

    /** Reads a link; an invalid one throws with the reason. */
    public static DeepLink parse(String link) throws InvalidException { throw new UnsupportedOperationException(); }

    /** The package argument of the link: the module path, '#' and the variant unless default, '@' and the version. */
    public String packageArgument() { throw new UnsupportedOperationException(); }

    public boolean isServer() { throw new UnsupportedOperationException(); }

    /**
     * Writes a link in its canonical form (prot/lip-uri.7.scd, "Writing a link"):
     * {@code levimc://install/<module path>}, then the parameters {@code variant}, {@code version} and {@code side},
     * in this order, each only when given. Every octet of the UTF-8 of a value other than A-Z, a-z, 0-9, '-', '.',
     * '_' and '~' is percent-encoded with uppercase hex digits; the module path is written as it is, but for such
     * octets other than '/'.
     *
     * @param version null or "" for none
     * @param variant null or "" for the default variant
     * @param side    null for none, else {@link #SIDE_CLIENT} or {@link #SIDE_SERVER}
     */
    public static String format(String modulePath, String version, String variant, String side) { throw new UnsupportedOperationException(); }

    /** This link in its canonical form ({@link #format}): what it names, its side only when it names one. */
    public String format() { throw new UnsupportedOperationException(); }
}
