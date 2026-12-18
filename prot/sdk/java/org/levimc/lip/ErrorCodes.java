// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip;

/**
 * The 38 stable error codes of the SDK (prot/lip-sdk.3.scd, "Errors"; conformance/sdk/errors.json).
 */
public final class ErrorCodes {
    private ErrorCodes() { throw new UnsupportedOperationException(); }

    public static final String ERR_PKG_TASK_CANCELLED = "ERR_PKG_TASK_CANCELLED";
    public static final String ERR_PKG_INDEX_TIMEOUT = "ERR_PKG_INDEX_TIMEOUT";
    public static final String ERR_PKG_INDEX_UNAVAILABLE = "ERR_PKG_INDEX_UNAVAILABLE";
    public static final String ERR_PKG_NOT_FOUND = "ERR_PKG_NOT_FOUND";
    public static final String ERR_PKG_VERSION_NOT_FOUND = "ERR_PKG_VERSION_NOT_FOUND";
    public static final String ERR_PKG_QUERY_FAILED = "ERR_PKG_QUERY_FAILED";
    public static final String ERR_FETCH_LL_DB = "ERR_FETCH_LL_DB";
    public static final String ERR_PKG_GAME_VERSION_UNSUPPORTED = "ERR_PKG_GAME_VERSION_UNSUPPORTED";
    public static final String ERR_LL_NO_COMPATIBLE_VERSION = "ERR_LL_NO_COMPATIBLE_VERSION";
    public static final String ERR_LL_VERSION_UNSUPPORTED = "ERR_LL_VERSION_UNSUPPORTED";
    public static final String ERR_PKG_NO_ANDROID_BUILD = "ERR_PKG_NO_ANDROID_BUILD";
    public static final String ERR_PKG_LOCAL_NOT_FOUND = "ERR_PKG_LOCAL_NOT_FOUND";
    public static final String ERR_PKG_LOCAL_NOT_A_PACKAGE = "ERR_PKG_LOCAL_NOT_A_PACKAGE";
    public static final String ERR_NOT_A_MODPACK = "ERR_NOT_A_MODPACK";
    public static final String ERR_PKG_INVALID_GITHUB_PROXY = "ERR_PKG_INVALID_GITHUB_PROXY";
    public static final String ERR_PKG_WORKSPACE_LOCKED = "ERR_PKG_WORKSPACE_LOCKED";
    public static final String ERR_PKG_INTERRUPTED = "ERR_PKG_INTERRUPTED";
    public static final String ERR_PKG_INVALID_ARGUMENT = "ERR_PKG_INVALID_ARGUMENT";
    public static final String ERR_PKG_INVALID_PACKAGE = "ERR_PKG_INVALID_PACKAGE";
    public static final String ERR_PKG_INVALID_STATE = "ERR_PKG_INVALID_STATE";
    public static final String ERR_TOML_PARSE = "ERR_TOML_PARSE";
    public static final String ERR_JSON_PARSE = "ERR_JSON_PARSE";
    public static final String ERR_PKG_ALREADY_INSTALLED = "ERR_PKG_ALREADY_INSTALLED";
    public static final String ERR_PKG_NOT_INSTALLED = "ERR_PKG_NOT_INSTALLED";
    public static final String ERR_PKG_UNRESOLVED = "ERR_PKG_UNRESOLVED";
    public static final String ERR_PKG_CLIENT_VARIANT_IN_TOML = "ERR_PKG_CLIENT_VARIANT_IN_TOML";
    public static final String ERR_PKG_CLIENT_VARIANT_IN_TOOTH = "ERR_PKG_CLIENT_VARIANT_IN_TOOTH";
    public static final String ERR_PKG_CLIENT_BUILD_IN_ROLE = "ERR_PKG_CLIENT_BUILD_IN_ROLE";
    public static final String ERR_PKG_ROLE_BUILD_CLASH = "ERR_PKG_ROLE_BUILD_CLASH";
    public static final String ERR_PKG_DOWNLOAD_FAILED = "ERR_PKG_DOWNLOAD_FAILED";
    public static final String ERR_PKG_FILE_CONFLICT = "ERR_PKG_FILE_CONFLICT";
    public static final String ERR_PKG_HOOK_FAILED = "ERR_PKG_HOOK_FAILED";
    public static final String ERR_PKG_OPERATION_FAILED = "ERR_PKG_OPERATION_FAILED";
    public static final String ERR_MODCFG_PATH = "ERR_MODCFG_PATH";
    public static final String ERR_MODCFG_READ = "ERR_MODCFG_READ";
    public static final String ERR_MODCFG_PARSE = "ERR_MODCFG_PARSE";
    public static final String ERR_MODCFG_VALUE = "ERR_MODCFG_VALUE";
    public static final String ERR_MODCFG_WRITE = "ERR_MODCFG_WRITE";
}
