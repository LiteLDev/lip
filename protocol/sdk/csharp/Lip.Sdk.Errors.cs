// The declarations of the lip SDK for C#. What they do is defined by protocol/lip-sdk.3.scd.

namespace Lip.Sdk;

/// <summary>
/// The one failure type of the SDK: every exception that the SDK defines is a LipException, and its
/// Code is one of ErrorCodes (lip-sdk(3), "Errors"). The message is an English detail for the user
/// or the log; match the code, never the message.
/// </summary>
public class LipException(string code, string message, Exception? inner = null)
    : Exception(message, inner) {
  /// <summary>The stable error code, one of ErrorCodes.</summary>
  public string Code { get; }
}

/// <summary>
/// The 30 stable error codes of the SDK, the table of lip-sdk(3), "Errors" and of
/// tests/sdk/conformance/sdk/errors.json, in its order: the same strings in the SDKs of every
/// language. They keep their meaning in every release of a major version. A failure that no other
/// code names has PkgOperationFailed; a failure of the host's own interfaces keeps the host's code.
/// </summary>
public static class ErrorCodes {
  public const string PkgTaskCancelled = "ERR_PKG_TASK_CANCELLED";
  public const string PkgNotFound = "ERR_PKG_NOT_FOUND";
  public const string PkgVersionNotFound = "ERR_PKG_VERSION_NOT_FOUND";
  public const string FetchLoaderDb = "ERR_FETCH_LL_DB";
  public const string PkgGameVersionUnsupported = "ERR_PKG_GAME_VERSION_UNSUPPORTED";
  public const string LoaderNoCompatibleVersion = "ERR_LL_NO_COMPATIBLE_VERSION";
  public const string LoaderVersionUnsupported = "ERR_LL_VERSION_UNSUPPORTED";
  public const string PkgLocalNotFound = "ERR_PKG_LOCAL_NOT_FOUND";
  public const string PkgLocalNotAPackage = "ERR_PKG_LOCAL_NOT_A_PACKAGE";
  public const string NotAModpack = "ERR_NOT_A_MODPACK";
  public const string PkgInvalidGithubProxy = "ERR_PKG_INVALID_GITHUB_PROXY";
  public const string PkgWorkspaceLocked = "ERR_PKG_WORKSPACE_LOCKED";
  public const string PkgInterrupted = "ERR_PKG_INTERRUPTED";
  public const string PkgInvalidArgument = "ERR_PKG_INVALID_ARGUMENT";
  public const string PkgInvalidPackage = "ERR_PKG_INVALID_PACKAGE";
  public const string PkgInvalidState = "ERR_PKG_INVALID_STATE";
  public const string TomlParse = "ERR_TOML_PARSE";
  public const string JsonParse = "ERR_JSON_PARSE";
  public const string PkgAlreadyInstalled = "ERR_PKG_ALREADY_INSTALLED";
  public const string PkgNotInstalled = "ERR_PKG_NOT_INSTALLED";
  public const string PkgUnresolved = "ERR_PKG_UNRESOLVED";
  public const string PkgClientVariantInToml = "ERR_PKG_CLIENT_VARIANT_IN_TOML";
  public const string PkgClientVariantInTooth = "ERR_PKG_CLIENT_VARIANT_IN_TOOTH";
  public const string PkgClientBuildInRole = "ERR_PKG_CLIENT_BUILD_IN_ROLE";
  public const string PkgRoleBuildClash = "ERR_PKG_ROLE_BUILD_CLASH";
  public const string PkgDownloadFailed = "ERR_PKG_DOWNLOAD_FAILED";
  public const string PkgFileConflict = "ERR_PKG_FILE_CONFLICT";
  public const string PkgHookFailed = "ERR_PKG_HOOK_FAILED";
  public const string PkgUnsupportedAsset = "ERR_PKG_UNSUPPORTED_ASSET";
  public const string PkgOperationFailed = "ERR_PKG_OPERATION_FAILED";
}
