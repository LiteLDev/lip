// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip;

/**
 * A failure of the SDK with a machine-readable error code ({@link #code()}), one of the {@code ERR_*} constants of this
 * class, the table that every SDK of lip shares (prot/lip-sdk.3.scd, "Errors"); its message is "code: detail".
 */
public class LipException extends Exception {
    /** The loader list (the file of LeviLamina) cannot be read. */
    public static final String ERR_FETCH_LL_DB = "ERR_FETCH_LL_DB";

    /** No version of LeviLamina fits the game and the loader ranges. */
    public static final String ERR_LL_NO_COMPATIBLE_VERSION = "ERR_LL_NO_COMPATIBLE_VERSION";

    /** The version needs the loader, and no version of LeviLamina is chosen. */
    public static final String ERR_LL_VERSION_UNSUPPORTED = "ERR_LL_VERSION_UNSUPPORTED";

    /** A configuration file of a mod is not valid JSON or TOML. */
    public static final String ERR_MODCFG_PARSE = "ERR_MODCFG_PARSE";

    /** A path does not name a configuration file inside the directory of the mod. */
    public static final String ERR_MODCFG_PATH = "ERR_MODCFG_PATH";

    /** A configuration file of a mod cannot be read. */
    public static final String ERR_MODCFG_READ = "ERR_MODCFG_READ";

    /** A value set in a configuration file of a mod is not valid. */
    public static final String ERR_MODCFG_VALUE = "ERR_MODCFG_VALUE";

    /** A configuration file of a mod cannot be written. */
    public static final String ERR_MODCFG_WRITE = "ERR_MODCFG_WRITE";

    /** A modpack file (.mcmodpack) is not a modpack. */
    public static final String ERR_NOT_A_MODPACK = "ERR_NOT_A_MODPACK";

    /** The game of the workspace is not one that the package runs on. */
    public static final String ERR_PKG_GAME_VERSION_UNSUPPORTED = "ERR_PKG_GAME_VERSION_UNSUPPORTED";

    /** The catalogue did not respond in time. */
    public static final String ERR_PKG_INDEX_TIMEOUT = "ERR_PKG_INDEX_TIMEOUT";

    /** The catalogue cannot be read. */
    public static final String ERR_PKG_INDEX_UNAVAILABLE = "ERR_PKG_INDEX_UNAVAILABLE";

    /** A GitHub proxy is not valid. */
    public static final String ERR_PKG_INVALID_GITHUB_PROXY = "ERR_PKG_INVALID_GITHUB_PROXY";

    /** A local file or directory is not a package. */
    public static final String ERR_PKG_LOCAL_NOT_A_PACKAGE = "ERR_PKG_LOCAL_NOT_A_PACKAGE";

    /** A local path names nothing. */
    public static final String ERR_PKG_LOCAL_NOT_FOUND = "ERR_PKG_LOCAL_NOT_FOUND";

    /** A package is not in the catalogue. */
    public static final String ERR_PKG_NOT_FOUND = "ERR_PKG_NOT_FOUND";

    /** A version has client entries, but none for the platform of the instance. */
    public static final String ERR_PKG_NO_ANDROID_BUILD = "ERR_PKG_NO_ANDROID_BUILD";

    /** The installed state of a package in the workspace cannot be read. */
    public static final String ERR_PKG_QUERY_FAILED = "ERR_PKG_QUERY_FAILED";

    /** The operation was cancelled. */
    public static final String ERR_PKG_TASK_CANCELLED = "ERR_PKG_TASK_CANCELLED";

    /** A package has no such version, or no versions. */
    public static final String ERR_PKG_VERSION_NOT_FOUND = "ERR_PKG_VERSION_NOT_FOUND";

    /** A failure with code (an {@code ERR_*} constant) and an English detail (null or "": none). */
    public LipException(String code, String detail, Throwable cause) { throw new UnsupportedOperationException(); }

    /** The error code: one of the {@code ERR_*} constants. */
    public final String code() { throw new UnsupportedOperationException(); }
}
