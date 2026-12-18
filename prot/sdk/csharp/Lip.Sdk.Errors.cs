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
/// The stable error codes of the SDK, the table of lip-sdk(3), "Errors" and of
/// conformance/sdk/errors.json, in its order: the same strings in the SDKs of every language. They
/// keep their meaning in every release of a major version. A failure that no other code names has
/// PkgOperationFailed; a failure of the host's own interfaces keeps the host's code.
/// </summary>
public static class ErrorCodes {
  /// <summary>
  /// The operation was cancelled.
  /// </summary>
  public const string PkgTaskCancelled = "ERR_PKG_TASK_CANCELLED";

  /// <summary>
  /// index.json of the catalogue was not received in time.
  /// </summary>
  public const string PkgIndexTimeout = "ERR_PKG_INDEX_TIMEOUT";

  /// <summary>
  /// index.json of the catalogue cannot be read, and the cache has none.
  /// </summary>
  public const string PkgIndexUnavailable = "ERR_PKG_INDEX_UNAVAILABLE";

  /// <summary>
  /// The catalogue has no file for that id, or no mod of it.
  /// </summary>
  public const string PkgNotFound = "ERR_PKG_NOT_FOUND";

  /// <summary>
  /// The version asked for is not a version of the package.
  /// </summary>
  public const string PkgVersionNotFound = "ERR_PKG_VERSION_NOT_FOUND";

  /// <summary>
  /// Whether the loader is installed cannot be told.
  /// </summary>
  public const string PkgQueryFailed = "ERR_PKG_QUERY_FAILED";

  /// <summary>
  /// The loader list cannot be read.
  /// </summary>
  public const string FetchLoaderDb = "ERR_FETCH_LL_DB";

  /// <summary>
  /// The version does not run on the game of the workspace, or a game that an operation needs
  /// cannot be had.
  /// </summary>
  public const string PkgGameVersionUnsupported = "ERR_PKG_GAME_VERSION_UNSUPPORTED";

  /// <summary>
  /// No loader choice exists.
  /// </summary>
  public const string LoaderNoCompatibleVersion = "ERR_LL_NO_COMPATIBLE_VERSION";

  /// <summary>
  /// The loader that was asked for is not a loader choice.
  /// </summary>
  public const string LoaderVersionUnsupported = "ERR_LL_VERSION_UNSUPPORTED";

  /// <summary>
  /// The version has no client entry for the platform of the instance, an Android platform.
  /// </summary>
  public const string PkgNoAndroidBuild = "ERR_PKG_NO_ANDROID_BUILD";

  /// <summary>
  /// A local path names nothing.
  /// </summary>
  public const string PkgLocalNotFound = "ERR_PKG_LOCAL_NOT_FOUND";

  /// <summary>
  /// A local path names no package.
  /// </summary>
  public const string PkgLocalNotAPackage = "ERR_PKG_LOCAL_NOT_A_PACKAGE";

  /// <summary>
  /// A modpack file is not that of a modpack with a game dependency.
  /// </summary>
  public const string NotAModpack = "ERR_NOT_A_MODPACK";

  /// <summary>
  /// A value of github_proxy is not valid.
  /// </summary>
  public const string PkgInvalidGithubProxy = "ERR_PKG_INVALID_GITHUB_PROXY";

  /// <summary>
  /// Another process holds the workspace lock.
  /// </summary>
  public const string PkgWorkspaceLocked = "ERR_PKG_WORKSPACE_LOCKED";

  /// <summary>
  /// Recovering an interrupted operation fails, and .lip/journal is kept.
  /// </summary>
  public const string PkgInterrupted = "ERR_PKG_INTERRUPTED";

  /// <summary>
  /// A package argument or a request is not valid.
  /// </summary>
  public const string PkgInvalidArgument = "ERR_PKG_INVALID_ARGUMENT";

  /// <summary>
  /// An archive is not a package, or its package file, or a key of its deps, is not valid.
  /// </summary>
  public const string PkgInvalidPackage = "ERR_PKG_INVALID_PACKAGE";

  /// <summary>
  /// The state file, or the journal, cannot be read.
  /// </summary>
  public const string PkgInvalidState = "ERR_PKG_INVALID_STATE";

  /// <summary>
  /// A TOML file cannot be parsed.
  /// </summary>
  public const string TomlParse = "ERR_TOML_PARSE";

  /// <summary>
  /// A JSON file cannot be parsed.
  /// </summary>
  public const string JsonParse = "ERR_JSON_PARSE";

  /// <summary>
  /// A requested package is already explicitly installed, or two requests name the same
  /// identity.
  /// </summary>
  public const string PkgAlreadyInstalled = "ERR_PKG_ALREADY_INSTALLED";

  /// <summary>
  /// A request of an update or an uninstallation names no installed package.
  /// </summary>
  public const string PkgNotInstalled = "ERR_PKG_NOT_INSTALLED";

  /// <summary>
  /// A request or a dependency has no candidate, or no set of packages is a valid state.
  /// </summary>
  public const string PkgUnresolved = "ERR_PKG_UNRESOLVED";

  /// <summary>
  /// With legacyRoleVariants, a request for a legacy client variant found only lip.toml releases
  /// without that variant.
  /// </summary>
  public const string PkgClientVariantInToml = "ERR_PKG_CLIENT_VARIANT_IN_TOML";

  /// <summary>
  /// With legacyRoleVariants, a request for a legacy client variant found only tooth.json releases
  /// without that label.
  /// </summary>
  public const string PkgClientVariantInTooth = "ERR_PKG_CLIENT_VARIANT_IN_TOOTH";

  /// <summary>
  /// With legacyRoleVariants, a request for "X" over an installed lip.toml "X" resolved to a
  /// tooth.json release whose client build is in "X#client".
  /// </summary>
  public const string PkgClientBuildInRole = "ERR_PKG_CLIENT_BUILD_IN_ROLE";

  /// <summary>
  /// With legacyRoleVariants, resolution failed solely because a tooth.json "X#client" and a
  /// lip.toml "X" cannot both be installed.
  /// </summary>
  public const string PkgRoleBuildClash = "ERR_PKG_ROLE_BUILD_CLASH";

  /// <summary>
  /// An archive, an asset or a repository cannot be obtained.
  /// </summary>
  public const string PkgDownloadFailed = "ERR_PKG_DOWNLOAD_FAILED";

  /// <summary>
  /// A file to write is owned by another package that it may not override, is below .lip, or
  /// has a path that the platform forbids.
  /// </summary>
  public const string PkgFileConflict = "ERR_PKG_FILE_CONFLICT";

  /// <summary>
  /// A hook command exits with a code other than 0, or cannot be started.
  /// </summary>
  public const string PkgHookFailed = "ERR_PKG_HOOK_FAILED";

  /// <summary>
  /// Any other failure; the code of a failure that no other code names.
  /// </summary>
  public const string PkgOperationFailed = "ERR_PKG_OPERATION_FAILED";

  /// <summary>
  /// A configuration file of a mod: its path is not one of the mod.
  /// </summary>
  public const string ModConfigPath = "ERR_MODCFG_PATH";

  /// <summary>
  /// A configuration file of a mod: it cannot be read.
  /// </summary>
  public const string ModConfigRead = "ERR_MODCFG_READ";

  /// <summary>
  /// A configuration file of a mod: it cannot be parsed.
  /// </summary>
  public const string ModConfigParse = "ERR_MODCFG_PARSE";

  /// <summary>
  /// A configuration file of a mod: a value is not valid.
  /// </summary>
  public const string ModConfigValue = "ERR_MODCFG_VALUE";

  /// <summary>
  /// A configuration file of a mod: it cannot be written.
  /// </summary>
  public const string ModConfigWrite = "ERR_MODCFG_WRITE";
}
