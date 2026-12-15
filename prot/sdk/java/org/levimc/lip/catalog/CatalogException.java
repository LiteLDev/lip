// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.catalog;

/** A catalogue operation failure with a machine-readable error code; the message is "code: detail". */
public final class CatalogException extends Exception {
    private CatalogException() { throw new UnsupportedOperationException(); }

    public static final String ERR_PKG_INDEX_UNAVAILABLE = "ERR_PKG_INDEX_UNAVAILABLE";

    public static final String ERR_PKG_INDEX_TIMEOUT = "ERR_PKG_INDEX_TIMEOUT";

    public static final String ERR_PACKAGE_NOT_FOUND = "ERR_PACKAGE_NOT_FOUND";

    public static final String ERR_PKG_TASK_CANCELLED = "ERR_PKG_TASK_CANCELLED";

    /** The loader list ({@link LoaderDb}) could not be read: the file of LeviLamina of the catalogue could not. */
    public static final String ERR_FETCH_LL_DB = "ERR_FETCH_LL_DB";

    public final String code;

    public static CatalogException cancelled() { throw new UnsupportedOperationException(); }
}
