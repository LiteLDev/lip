namespace Lip.Sdk;

/// The one failure type of the SDK: every exception that the SDK defines is a LipException, and
/// its Code is one of ErrorCodes (lip-sdk(3), "Errors"). The message is an English detail for the
/// user or the log; match the code, never the message.
public class LipException(string code, string message, Exception? inner = null)
    : Exception(message, inner) {
  /// The stable error code, one of ErrorCodes.
  public string Code { get; } = code;
}

/// The stable error codes of the SDK, the table of lip-sdk(3), "Errors" and of
/// conformance/sdk/errors.json, in its order: the same strings in the SDKs of every language. They
/// keep their meaning in every release of a major version. A failure that no other code names has
/// PkgOperationFailed; a failure of the host's own interfaces keeps the host's code.
public static class ErrorCodes {
  /// The operation was cancelled.
  public const string PkgTaskCancelled = "ERR_PKG_TASK_CANCELLED";

  /// index.json of the catalogue was not received in time.
  public const string PkgIndexTimeout = "ERR_PKG_INDEX_TIMEOUT";

  /// index.json of the catalogue cannot be read, and the cache has none.
  public const string PkgIndexUnavailable = "ERR_PKG_INDEX_UNAVAILABLE";

  /// The catalogue has no file for that id, or no mod of it.
  public const string PkgNotFound = "ERR_PKG_NOT_FOUND";

  /// The version asked for is not a version of the package.
  public const string PkgVersionNotFound = "ERR_PKG_VERSION_NOT_FOUND";

  /// Whether the loader is installed cannot be told.
  public const string PkgQueryFailed = "ERR_PKG_QUERY_FAILED";

  /// The loader list cannot be read.
  public const string FetchLoaderDb = "ERR_FETCH_LL_DB";

  /// The version does not run on the game of the workspace, or a game that an operation needs
  /// cannot be had.
  public const string PkgGameVersionUnsupported = "ERR_PKG_GAME_VERSION_UNSUPPORTED";

  /// No loader choice exists.
  public const string LoaderNoCompatibleVersion = "ERR_LL_NO_COMPATIBLE_VERSION";

  /// The loader that was asked for is not a loader choice.
  public const string LoaderVersionUnsupported = "ERR_LL_VERSION_UNSUPPORTED";

  /// The version has no client entry for the platform of the instance, an Android platform.
  public const string PkgNoAndroidBuild = "ERR_PKG_NO_ANDROID_BUILD";

  /// A local path names nothing.
  public const string PkgLocalNotFound = "ERR_PKG_LOCAL_NOT_FOUND";

  /// A local path names no package.
  public const string PkgLocalNotAPackage = "ERR_PKG_LOCAL_NOT_A_PACKAGE";

  /// A modpack file is not that of a modpack with a game dependency.
  public const string NotAModpack = "ERR_NOT_A_MODPACK";

  /// A value of github_proxy is not valid.
  public const string PkgInvalidGithubProxy = "ERR_PKG_INVALID_GITHUB_PROXY";

  /// Another process holds the workspace lock.
  public const string PkgWorkspaceLocked = "ERR_PKG_WORKSPACE_LOCKED";

  /// Recovering an interrupted operation fails, and .lip/journal is kept.
  public const string PkgInterrupted = "ERR_PKG_INTERRUPTED";

  /// A package argument or a request is not valid.
  public const string PkgInvalidArgument = "ERR_PKG_INVALID_ARGUMENT";

  /// An archive is not a package, or its package file, or a key of its deps, is not valid.
  public const string PkgInvalidPackage = "ERR_PKG_INVALID_PACKAGE";

  /// The state file, or the journal, cannot be read.
  public const string PkgInvalidState = "ERR_PKG_INVALID_STATE";

  /// A TOML file cannot be parsed.
  public const string TomlParse = "ERR_TOML_PARSE";

  /// A JSON file cannot be parsed.
  public const string JsonParse = "ERR_JSON_PARSE";

  /// A requested package is already explicitly installed, or two requests name the same
  /// identity.
  public const string PkgAlreadyInstalled = "ERR_PKG_ALREADY_INSTALLED";

  /// A request of an update or an uninstallation names no installed package.
  public const string PkgNotInstalled = "ERR_PKG_NOT_INSTALLED";

  /// A request or a dependency has no candidate, or no set of packages is a valid state.
  public const string PkgUnresolved = "ERR_PKG_UNRESOLVED";

  /// With legacyRoleVariants, a request for a legacy client variant found only lip.toml releases
  /// without that variant.
  public const string PkgClientVariantInToml = "ERR_PKG_CLIENT_VARIANT_IN_TOML";

  /// With legacyRoleVariants, a request for a legacy client variant found only tooth.json releases
  /// without that label.
  public const string PkgClientVariantInTooth = "ERR_PKG_CLIENT_VARIANT_IN_TOOTH";

  /// With legacyRoleVariants, a request for "X" over an installed lip.toml "X" resolved to a
  /// tooth.json release whose client build is in "X#client".
  public const string PkgClientBuildInRole = "ERR_PKG_CLIENT_BUILD_IN_ROLE";

  /// With legacyRoleVariants, resolution failed solely because a tooth.json "X#client" and a
  /// lip.toml "X" cannot both be installed.
  public const string PkgRoleBuildClash = "ERR_PKG_ROLE_BUILD_CLASH";

  /// An archive, an asset or a repository cannot be obtained.
  public const string PkgDownloadFailed = "ERR_PKG_DOWNLOAD_FAILED";

  /// A file to write is owned by another package that it may not override, is below .lip, or
  /// has a path that the platform forbids.
  public const string PkgFileConflict = "ERR_PKG_FILE_CONFLICT";

  /// A hook command exits with a code other than 0, or cannot be started.
  public const string PkgHookFailed = "ERR_PKG_HOOK_FAILED";

  /// Any other failure; the code of a failure that no other code names.
  public const string PkgOperationFailed = "ERR_PKG_OPERATION_FAILED";

  /// A configuration file of a mod: its path is not one of the mod.
  public const string ModConfigPath = "ERR_MODCFG_PATH";

  /// A configuration file of a mod: it cannot be read.
  public const string ModConfigRead = "ERR_MODCFG_READ";

  /// A configuration file of a mod: it cannot be parsed.
  public const string ModConfigParse = "ERR_MODCFG_PARSE";

  /// A configuration file of a mod: a value is not valid.
  public const string ModConfigValue = "ERR_MODCFG_VALUE";

  /// A configuration file of a mod: it cannot be written.
  public const string ModConfigWrite = "ERR_MODCFG_WRITE";
}
