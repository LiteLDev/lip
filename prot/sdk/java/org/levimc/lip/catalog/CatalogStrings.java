// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.catalog;

import org.levimc.lip.engine.Cancel;

/** Pure-Java string, identifier, cancellation, and error-formatting helpers for the catalogue SDK. */
public final class CatalogStrings {
    private CatalogStrings() { throw new UnsupportedOperationException(); }

    public static final String LEVILAMINA_PACKAGE_ID = "github.com/LiteLDev/LeviLamina";

    /** {@code s} trimmed; "" for null. */
    public static String trim(String s) { throw new UnsupportedOperationException(); }

    /** ASCII-lowercase key of an id or identity. */
    public static String key(String id) { throw new UnsupportedOperationException(); }

    /** Whether an id or identifier ("owner/repo", "#variant" allowed) names LeviLamina. */
    public static boolean isLeviLamina(String packageId) { throw new UnsupportedOperationException(); }

    /** Fails with {@link CatalogException#ERR_PKG_TASK_CANCELLED} once {@code c} (or null: never) is cancelled. */
    public static void check(Cancel c) throws CatalogException { throw new UnsupportedOperationException(); }

    /** A token cancelled with {@code parent} (null: none) or after {@code millis}. */
    public static Cancel child(Cancel parent, long millis) { throw new UnsupportedOperationException(); }

    /**
     * The detail of a failure for logs and UI: its message, then each cause that adds one, with internal content
     * package prefixes stripped via {@link LegacyVariants#displayText}.
     */
    public static String message(Throwable t) { throw new UnsupportedOperationException(); }
}
