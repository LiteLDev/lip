// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.catalog;

import org.levimc.lip.LipException;

/**
 * A failure of the catalogue: its {@link #code()} is {@code ERR_PKG_INDEX_UNAVAILABLE}, {@code ERR_PKG_INDEX_TIMEOUT},
 * {@code ERR_PKG_NOT_FOUND}, {@code ERR_PKG_VERSION_NOT_FOUND}, {@code ERR_PKG_TASK_CANCELLED} or
 * {@code ERR_FETCH_LL_DB} ({@link LipException}); the message is "code: detail".
 */
public final class CatalogException extends LipException {
    public CatalogException(String code, String detail, Throwable cause) { super(code, detail, cause); throw new UnsupportedOperationException(); }

    public static CatalogException unavailable(String detail, Throwable cause) { throw new UnsupportedOperationException(); }

    public static CatalogException timeout(String detail, Throwable cause) { throw new UnsupportedOperationException(); }

    public static CatalogException notFound(String detail) { throw new UnsupportedOperationException(); }

    public static CatalogException cancelled() { throw new UnsupportedOperationException(); }
}
