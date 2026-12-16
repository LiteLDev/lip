package org.levimc.lip.catalog;

import org.levimc.lip.LipException;

/**
 * A failure of the catalogue: its {@link #code()} is {@code ERR_PKG_INDEX_UNAVAILABLE}, {@code ERR_PKG_INDEX_TIMEOUT},
 * {@code ERR_PKG_NOT_FOUND}, {@code ERR_PKG_VERSION_NOT_FOUND}, {@code ERR_PKG_TASK_CANCELLED} or
 * {@code ERR_FETCH_LL_DB} ({@link LipException}); the message is "code: detail".
 */
public final class CatalogException extends LipException {
    public CatalogException(String code, String detail, Throwable cause) {
        super(code, detail, cause);
    }

    public static CatalogException unavailable(String detail, Throwable cause) {
        return new CatalogException(ERR_PKG_INDEX_UNAVAILABLE, detail, cause);
    }

    public static CatalogException timeout(String detail, Throwable cause) {
        return new CatalogException(ERR_PKG_INDEX_TIMEOUT, detail, cause);
    }

    public static CatalogException notFound(String detail) {
        return new CatalogException(ERR_PKG_NOT_FOUND, detail, null);
    }

    public static CatalogException cancelled() {
        return new CatalogException(ERR_PKG_TASK_CANCELLED, "cancelled", null);
    }
}
