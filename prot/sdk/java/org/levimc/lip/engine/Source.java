// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.engine;

/**
 * A source (package 2): a remote repository {@code repo[#variant][@ref]}, a URL
 * {@code https://...[#variant]} or a local path {@code path[#variant]}. Local paths are absolute paths
 * or {@code file:} URIs (the app passes nothing else); a local source is written as the {@code file:}
 * URI of its absolute path (cli 3).
 */
public final class Source {
    private Source() { throw new UnsupportedOperationException(); }

    /** Where a name without a path prefix lives: bare names are repositories of LiteLDev (prot/lip.toml.5.scd, "deps"). */
    public static final String BARE_PREFIX = "github.com/LiteLDev/";

    /**
     * A dependency key or identifier with a bare name expanded: one whose location (before '#' and '@') has no '/'
     * ("LeviLamina", "bds#x", "minecraft") is {@code github.com/LiteLDev/<name>}; any other is returned as it is.
     */
    public static String expandBare(String key) { throw new UnsupportedOperationException(); }

    /** Null when {@code s} is a valid source, else an English reason (for input dialogs). */
    public static String check(String s) { throw new UnsupportedOperationException(); }

    /** Whether {@code s} is a variant other than "" (package 1). */
    public static boolean isVariant(String s) { throw new UnsupportedOperationException(); }
}
