namespace Lip.Sdk;

/// The one failure type of the SDK: every exception that the SDK defines is a LipException, and
/// its Code is one of ErrorCodes (lip-sdk(3), "Errors"). The message is an English detail for the
/// user or the log; match the code, never the message.
public class LipException(string code, string message, Exception? inner = null)
    : Exception(message, inner) {
  /// The stable error code, one of ErrorCodes.
  public string Code { get; } = code;
}

/// The stable error codes of the SDK (lip-sdk(3), "Errors"): the same strings in the SDKs of every
/// language. They keep their meaning in every release of a major version. The codes of the table
/// of conformance/sdk/errors.json come first; the codes after "The package engine" are those of
/// the exceptions of the SDK that the table has no code for.
public static class ErrorCodes {
  // The table of conformance/sdk/errors.json.

  /// The catalogue did not respond in time.
  public const string PkgIndexTimeout = "ERR_PKG_INDEX_TIMEOUT";

  /// The catalogue cannot be read.
  public const string PkgIndexUnavailable = "ERR_PKG_INDEX_UNAVAILABLE";

  /// A package is not in the catalogue.
  public const string PkgNotFound = "ERR_PKG_NOT_FOUND";

  /// A package has no such version, or no versions.
  public const string PkgVersionNotFound = "ERR_PKG_VERSION_NOT_FOUND";

  /// The installed state of a package in the workspace cannot be read.
  public const string PkgQueryFailed = "ERR_PKG_QUERY_FAILED";

  /// The game of the workspace is not one that the package runs on.
  public const string PkgGameVersionUnsupported = "ERR_PKG_GAME_VERSION_UNSUPPORTED";

  /// A version has client entries, but none for the platform of the instance.
  public const string PkgNoAndroidBuild = "ERR_PKG_NO_ANDROID_BUILD";

  /// The loader list (the file of LeviLamina) cannot be read.
  public const string FetchLoaderDb = "ERR_FETCH_LL_DB";

  /// No version of LeviLamina fits the game and the loader ranges.
  public const string LoaderNoCompatibleVersion = "ERR_LL_NO_COMPATIBLE_VERSION";

  /// The version needs the loader, and no version of LeviLamina is chosen.
  public const string LoaderVersionUnsupported = "ERR_LL_VERSION_UNSUPPORTED";

  /// A local path names nothing.
  public const string PkgLocalNotFound = "ERR_PKG_LOCAL_NOT_FOUND";

  /// A local file or directory is not a package.
  public const string PkgLocalNotAPackage = "ERR_PKG_LOCAL_NOT_A_PACKAGE";

  /// A modpack file (.mcmodpack) is not a modpack.
  public const string NotAModpack = "ERR_NOT_A_MODPACK";

  /// A GitHub proxy is not valid.
  public const string PkgInvalidGithubProxy = "ERR_PKG_INVALID_GITHUB_PROXY";

  /// A path does not name a configuration file inside the directory of the mod.
  public const string ModConfigPath = "ERR_MODCFG_PATH";

  /// A configuration file of a mod cannot be read.
  public const string ModConfigRead = "ERR_MODCFG_READ";

  /// A configuration file of a mod is not valid JSON or TOML.
  public const string ModConfigParse = "ERR_MODCFG_PARSE";

  /// A value set in a configuration file of a mod is not valid.
  public const string ModConfigValue = "ERR_MODCFG_VALUE";

  /// A configuration file of a mod cannot be written.
  public const string ModConfigWrite = "ERR_MODCFG_WRITE";

  /// The operation was cancelled.
  public const string PkgTaskCancelled = "ERR_PKG_TASK_CANCELLED";

  // The package engine.

  /// A configuration file of lip, or the schema of a configuration file of a mod, cannot be used.
  public const string ConfigInvalid = "ERR_CONFIG_INVALID";

  /// A TOML file is not a TOML document that represents a JSON value.
  public const string TomlParse = "ERR_TOML_PARSE";

  /// A package file, an entry of one, or a tooth.json is not valid.
  public const string PkgInvalidPackage = "ERR_PKG_INVALID_PACKAGE";

  /// A package file is of a format newer than the SDK knows.
  public const string PkgNewerFormat = "ERR_PKG_NEWER_FORMAT";

  /// The state file, or the layout of the workspace, is not valid.
  public const string PkgInvalidWorkspace = "ERR_PKG_INVALID_WORKSPACE";

  /// No archive of a source is a package, or none can be obtained.
  public const string PkgNoPackageFound = "ERR_PKG_NO_PACKAGE_FOUND";

  /// A source names packages, but none has an entry for the environment.
  public const string PkgNoEntryForEnvironment = "ERR_PKG_NO_ENTRY_FOR_ENVIRONMENT";

  /// Installing or uninstalling a package failed for another reason that this table names.
  public const string PkgInstallFailed = "ERR_PKG_INSTALL_FAILED";

  /// An install requests a package that is already explicitly installed.
  public const string PkgAlreadyExplicitlyInstalled = "ERR_PKG_ALREADY_EXPLICITLY_INSTALLED";

  /// A package is not installed.
  public const string PkgNotInstalled = "ERR_PKG_NOT_INSTALLED";

  /// A package is installed, but not explicitly.
  public const string PkgNotExplicit = "ERR_PKG_NOT_EXPLICIT";

  /// No valid set of packages satisfies the requests.
  public const string PkgUnsatisfiable = "ERR_PKG_UNSATISFIABLE";

  /// A file owned by another package, a duplicate identity or a duplicate name.
  public const string PkgConflict = "ERR_PKG_CONFLICT";

  /// An argument of an operation is not valid.
  public const string PkgInvalidArgument = "ERR_PKG_INVALID_ARGUMENT";

  /// The state file records another environment.
  public const string PkgEnvMismatch = "ERR_PKG_ENV_MISMATCH";

  /// Another process is changing the workspace.
  public const string PkgWorkspaceLocked = "ERR_PKG_WORKSPACE_LOCKED";

  /// Another process runs the server of the workspace.
  public const string PkgServerRunning = "ERR_PKG_SERVER_RUNNING";

  /// A network request failed, or a server sent what cannot be used.
  public const string PkgNetwork = "ERR_PKG_NETWORK";

  /// A hook command failed.
  public const string PkgHookFailed = "ERR_PKG_HOOK_FAILED";

  /// Reading or writing a file failed.
  public const string PkgIo = "ERR_PKG_IO";

  /// An interrupted operation cannot be recovered.
  public const string PkgRecoveryFailed = "ERR_PKG_RECOVERY_FAILED";

  /// The operation did not finish in time.
  public const string PkgTimeout = "ERR_PKG_TIMEOUT";

  /// The SDK needs an answer from the user, but the host cannot ask for one.
  public const string CannotAsk = "ERR_CANNOT_ASK";
}
