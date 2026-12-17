// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip;

/**
 * The checked failure of the SDK (prot/lip-sdk.3.scd, "Errors"): {@link #code()} is one of the {@code ERR_*} codes of
 * the code table, the same in every SDK, each an {@code ERR_*} constant of this class, and the message an English detail
 * for the log.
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

    /** Another process holds the workspace lock. */
    public static final String ERR_PKG_WORKSPACE_LOCKED = "ERR_PKG_WORKSPACE_LOCKED";

    /** Recovering an interrupted operation fails, and .lip/journal is kept. */
    public static final String ERR_PKG_INTERRUPTED = "ERR_PKG_INTERRUPTED";

    /** An argument of the operation is not valid. */
    public static final String ERR_PKG_INVALID_ARGUMENT = "ERR_PKG_INVALID_ARGUMENT";

    /** A package file or package archive is not valid. */
    public static final String ERR_PKG_INVALID_PACKAGE = "ERR_PKG_INVALID_PACKAGE";

    /** The state of the workspace cannot be read or is of another environment. */
    public static final String ERR_PKG_INVALID_STATE = "ERR_PKG_INVALID_STATE";

    /** A TOML file is not valid TOML. */
    public static final String ERR_TOML_PARSE = "ERR_TOML_PARSE";

    /** A JSON file is not valid JSON. */
    public static final String ERR_JSON_PARSE = "ERR_JSON_PARSE";

    /** A package is already explicitly installed. */
    public static final String ERR_PKG_ALREADY_INSTALLED = "ERR_PKG_ALREADY_INSTALLED";

    /** A package is not installed, or not explicitly. */
    public static final String ERR_PKG_NOT_INSTALLED = "ERR_PKG_NOT_INSTALLED";

    /** The requests cannot be resolved to a set of packages. */
    public static final String ERR_PKG_UNRESOLVED = "ERR_PKG_UNRESOLVED";

    /** A file cannot be downloaded. */
    public static final String ERR_PKG_DOWNLOAD_FAILED = "ERR_PKG_DOWNLOAD_FAILED";

    /** A file of a package is a file of another package, or of no package. */
    public static final String ERR_PKG_FILE_CONFLICT = "ERR_PKG_FILE_CONFLICT";

    /** A hook command fails, or cannot run. */
    public static final String ERR_PKG_HOOK_FAILED = "ERR_PKG_HOOK_FAILED";

    /** A failure that no other code names. */
    public static final String ERR_PKG_OPERATION_FAILED = "ERR_PKG_OPERATION_FAILED";

    public LipException(String code, String message) { throw new UnsupportedOperationException(); }

    public LipException(String code, String message, Throwable cause) { throw new UnsupportedOperationException(); }

    /** The {@code ERR_*} code of the failure. */
    public final String code() { throw new UnsupportedOperationException(); }
}
