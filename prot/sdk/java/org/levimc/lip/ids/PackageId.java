// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.ids;

/** Package ids (prot/lip-package.7.scd, "Package ids") and the ids that the SDK knows by name. */
public final class PackageId {
    private PackageId() { throw new UnsupportedOperationException(); }

    /** The owner of the short keys and of the packages whose versions the catalogue lists (prot/lip-sdk.3.scd, "Version lists"). */
    public static final String LITELDEV_PREFIX = "github.com/LiteLDev/";

    /** The game, the canonical virtual dependency. */
    public static final String MINECRAFT = "github.com/LiteLDev/minecraft";

    /** The legacy alias of {@link #MINECRAFT}. */
    public static final String BDS = "github.com/LiteLDev/bds";

    /** LeviLamina, the loader. */
    public static final String LEVILAMINA = "github.com/LiteLDev/LeviLamina";

    /** Whether s is a package id: a valid Go module path (prot/lip-package.7.scd, "Package ids"). */
    public static boolean isValid(String s) { throw new UnsupportedOperationException(); }

    /** Null when s is a package id, else an English reason. */
    public static String check(String s) { throw new UnsupportedOperationException(); }

    /** Whether id (without a variant) is under {@link #LITELDEV_PREFIX}, compared ASCII case-insensitively. */
    public static boolean isLiteLDev(String id) { throw new UnsupportedOperationException(); }

    /** Whether id (without a variant) names the game: {@link #MINECRAFT} or {@link #BDS}, compared ASCII case-insensitively. */
    public static boolean isGame(String id) { throw new UnsupportedOperationException(); }

    /**
     * A key with a short name expanded: a key whose id (before '#') has no '/' becomes {@code github.com/LiteLDev/<key>},
     * its variant kept; {@code @modpack}, and any other key, is returned as it is.
     */
    public static String expandShort(String key) { throw new UnsupportedOperationException(); }
}
