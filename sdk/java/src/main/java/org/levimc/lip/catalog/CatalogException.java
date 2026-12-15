package org.levimc.lip.catalog;

/** A catalogue operation failure with a machine-readable error code; the message is "code: detail". */
public final class CatalogException extends Exception {
    public static final String ERR_PKG_INDEX_UNAVAILABLE = "ERR_PKG_INDEX_UNAVAILABLE";
    public static final String ERR_PKG_INDEX_TIMEOUT = "ERR_PKG_INDEX_TIMEOUT";
    public static final String ERR_PACKAGE_NOT_FOUND = "ERR_PACKAGE_NOT_FOUND";
    public static final String ERR_PKG_TASK_CANCELLED = "ERR_PKG_TASK_CANCELLED";
    /** The loader list ({@link LoaderDb}) could not be read: the file of LeviLamina of the catalogue could not. */
    public static final String ERR_FETCH_LL_DB = "ERR_FETCH_LL_DB";

    public final String code;

    public CatalogException(String code, String detail, Throwable cause) {
        super(detail == null || detail.isEmpty() ? code : code + ": " + detail, cause);
        this.code = code;
    }

    public static CatalogException unavailable(String detail, Throwable cause) {
        return new CatalogException(ERR_PKG_INDEX_UNAVAILABLE, detail, cause);
    }

    public static CatalogException timeout(String detail, Throwable cause) {
        return new CatalogException(ERR_PKG_INDEX_TIMEOUT, detail, cause);
    }

    public static CatalogException notFound(String detail) {
        return new CatalogException(ERR_PACKAGE_NOT_FOUND, detail, null);
    }

    public static CatalogException cancelled() {
        return new CatalogException(ERR_PKG_TASK_CANCELLED, "cancelled", null);
    }
}
