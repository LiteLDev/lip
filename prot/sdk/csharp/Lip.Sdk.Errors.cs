// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk (errors).
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: the public types and
// members that carry out what the clients of the SDK need (the lip command-line program, and the
// capabilities that the launchers LeviLauncher and LeviLauncher-Android need of all SDKs of lip),
// with every public type that their signatures reach. A public type or member of Lip.Sdk that
// these files do not declare is not part of the API (prot/lip-protocol.7.scd). What the SDK does
// is defined by the other pages of prot/; the doc comments name them.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task or ValueTask is asynchronous). Of the attributes, only those that change how the API is
// called (nullability, [Flags], [Obsolete]) are kept. A type lists its public properties and
// fields, but of its methods and constructors only those that are part of the API; a class
// none of whose constructors is part of the API lists an internal one, so that it gets no
// default one.

namespace Lip.Sdk;

/// <summary>
/// The one failure type of the SDK: every exception that the SDK defines is a LipException, and
/// its Code is one of ErrorCodes (lip-sdk(3), "Errors"). The message is an English detail for the
/// user or the log; match the code, never the message.
/// </summary>
public class LipException(string code, string message, Exception? inner = null)
    : Exception(message, inner) {
  /// <summary>
  /// The stable error code, one of ErrorCodes.
  /// </summary>
  public string Code { get; }
}

/// <summary>
/// The stable error codes of the SDK (lip-sdk(3), "Errors"): the same strings in the SDKs of every
/// language. They keep their meaning in every release of a major version. The codes of the table
/// of conformance/sdk/errors.json come first; the codes after "The package engine" are those of
/// the exceptions of the SDK that the table has no code for.
/// </summary>
public static class ErrorCodes {
  // The table of conformance/sdk/errors.json.

  /// <summary>
  /// The catalogue did not respond in time.
  /// </summary>
  public const string PkgIndexTimeout = "ERR_PKG_INDEX_TIMEOUT";

  /// <summary>
  /// The catalogue cannot be read.
  /// </summary>
  public const string PkgIndexUnavailable = "ERR_PKG_INDEX_UNAVAILABLE";

  /// <summary>
  /// A package is not in the catalogue.
  /// </summary>
  public const string PkgNotFound = "ERR_PKG_NOT_FOUND";

  /// <summary>
  /// A package has no such version, or no versions.
  /// </summary>
  public const string PkgVersionNotFound = "ERR_PKG_VERSION_NOT_FOUND";

  /// <summary>
  /// The installed state of a package in the workspace cannot be read.
  /// </summary>
  public const string PkgQueryFailed = "ERR_PKG_QUERY_FAILED";

  /// <summary>
  /// The game of the workspace is not one that the package runs on.
  /// </summary>
  public const string PkgGameVersionUnsupported = "ERR_PKG_GAME_VERSION_UNSUPPORTED";

  /// <summary>
  /// A version has client entries, but none for the platform of the instance.
  /// </summary>
  public const string PkgNoAndroidBuild = "ERR_PKG_NO_ANDROID_BUILD";

  /// <summary>
  /// The loader list (the file of LeviLamina) cannot be read.
  /// </summary>
  public const string FetchLoaderDb = "ERR_FETCH_LL_DB";

  /// <summary>
  /// No version of LeviLamina fits the game and the loader ranges.
  /// </summary>
  public const string LoaderNoCompatibleVersion = "ERR_LL_NO_COMPATIBLE_VERSION";

  /// <summary>
  /// The version needs the loader, and no version of LeviLamina is chosen.
  /// </summary>
  public const string LoaderVersionUnsupported = "ERR_LL_VERSION_UNSUPPORTED";

  /// <summary>
  /// A local path names nothing.
  /// </summary>
  public const string PkgLocalNotFound = "ERR_PKG_LOCAL_NOT_FOUND";

  /// <summary>
  /// A local file or directory is not a package.
  /// </summary>
  public const string PkgLocalNotAPackage = "ERR_PKG_LOCAL_NOT_A_PACKAGE";

  /// <summary>
  /// A modpack file (.mcmodpack) is not a modpack.
  /// </summary>
  public const string NotAModpack = "ERR_NOT_A_MODPACK";

  /// <summary>
  /// A GitHub proxy is not valid.
  /// </summary>
  public const string PkgInvalidGithubProxy = "ERR_PKG_INVALID_GITHUB_PROXY";

  /// <summary>
  /// A path does not name a configuration file inside the directory of the mod.
  /// </summary>
  public const string ModConfigPath = "ERR_MODCFG_PATH";

  /// <summary>
  /// A configuration file of a mod cannot be read.
  /// </summary>
  public const string ModConfigRead = "ERR_MODCFG_READ";

  /// <summary>
  /// A configuration file of a mod is not valid JSON or TOML.
  /// </summary>
  public const string ModConfigParse = "ERR_MODCFG_PARSE";

  /// <summary>
  /// A value set in a configuration file of a mod is not valid.
  /// </summary>
  public const string ModConfigValue = "ERR_MODCFG_VALUE";

  /// <summary>
  /// A configuration file of a mod cannot be written.
  /// </summary>
  public const string ModConfigWrite = "ERR_MODCFG_WRITE";

  /// <summary>
  /// The operation was cancelled.
  /// </summary>
  public const string PkgTaskCancelled = "ERR_PKG_TASK_CANCELLED";

  // The package engine.

  /// <summary>
  /// A configuration file of lip, or the schema of a configuration file of a mod, cannot be used.
  /// </summary>
  public const string ConfigInvalid = "ERR_CONFIG_INVALID";

  /// <summary>
  /// A TOML file is not a TOML document that represents a JSON value.
  /// </summary>
  public const string TomlParse = "ERR_TOML_PARSE";

  /// <summary>
  /// A package file, an entry of one, or a tooth.json is not valid.
  /// </summary>
  public const string PkgInvalidPackage = "ERR_PKG_INVALID_PACKAGE";

  /// <summary>
  /// A package file is of a format newer than the SDK knows.
  /// </summary>
  public const string PkgNewerFormat = "ERR_PKG_NEWER_FORMAT";

  /// <summary>
  /// The state file, or the layout of the workspace, is not valid.
  /// </summary>
  public const string PkgInvalidWorkspace = "ERR_PKG_INVALID_WORKSPACE";

  /// <summary>
  /// No archive of a source is a package, or none can be obtained.
  /// </summary>
  public const string PkgNoPackageFound = "ERR_PKG_NO_PACKAGE_FOUND";

  /// <summary>
  /// A source names packages, but none has an entry for the environment.
  /// </summary>
  public const string PkgNoEntryForEnvironment = "ERR_PKG_NO_ENTRY_FOR_ENVIRONMENT";

  /// <summary>
  /// Installing or uninstalling a package failed for another reason that this table names.
  /// </summary>
  public const string PkgInstallFailed = "ERR_PKG_INSTALL_FAILED";

  /// <summary>
  /// An install requests a package that is already explicitly installed.
  /// </summary>
  public const string PkgAlreadyExplicitlyInstalled = "ERR_PKG_ALREADY_EXPLICITLY_INSTALLED";

  /// <summary>
  /// A package is not installed.
  /// </summary>
  public const string PkgNotInstalled = "ERR_PKG_NOT_INSTALLED";

  /// <summary>
  /// A package is installed, but not explicitly.
  /// </summary>
  public const string PkgNotExplicit = "ERR_PKG_NOT_EXPLICIT";

  /// <summary>
  /// No valid set of packages satisfies the requests.
  /// </summary>
  public const string PkgUnsatisfiable = "ERR_PKG_UNSATISFIABLE";

  /// <summary>
  /// A file owned by another package, a duplicate identity or a duplicate name.
  /// </summary>
  public const string PkgConflict = "ERR_PKG_CONFLICT";

  /// <summary>
  /// An argument of an operation is not valid.
  /// </summary>
  public const string PkgInvalidArgument = "ERR_PKG_INVALID_ARGUMENT";

  /// <summary>
  /// The state file records another environment.
  /// </summary>
  public const string PkgEnvMismatch = "ERR_PKG_ENV_MISMATCH";

  /// <summary>
  /// Another process is changing the workspace.
  /// </summary>
  public const string PkgWorkspaceLocked = "ERR_PKG_WORKSPACE_LOCKED";

  /// <summary>
  /// Another process runs the server of the workspace.
  /// </summary>
  public const string PkgServerRunning = "ERR_PKG_SERVER_RUNNING";

  /// <summary>
  /// A network request failed, or a server sent what cannot be used.
  /// </summary>
  public const string PkgNetwork = "ERR_PKG_NETWORK";

  /// <summary>
  /// A hook command failed.
  /// </summary>
  public const string PkgHookFailed = "ERR_PKG_HOOK_FAILED";

  /// <summary>
  /// Reading or writing a file failed.
  /// </summary>
  public const string PkgIo = "ERR_PKG_IO";

  /// <summary>
  /// An interrupted operation cannot be recovered.
  /// </summary>
  public const string PkgRecoveryFailed = "ERR_PKG_RECOVERY_FAILED";

  /// <summary>
  /// The operation did not finish in time.
  /// </summary>
  public const string PkgTimeout = "ERR_PKG_TIMEOUT";

  /// <summary>
  /// The SDK needs an answer from the user, but the host cannot ask for one.
  /// </summary>
  public const string CannotAsk = "ERR_CANNOT_ASK";
}
