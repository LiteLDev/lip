using Lip.Sdk;
using Lip.Sdk.PackageFile;

namespace Lip.Cli;

/// The error codes of lip itself, the host of the SDK, beside the SDK's ErrorCodes (lip-sdk(3),
/// "Errors": a failure of the host's own interfaces keeps the host's code).
public static class HostErrorCodes {
  /// lip needs an answer from the user, but cannot ask for one.
  public const string CannotAsk = "ERR_CANNOT_ASK";

  /// Another process runs the server of the workspace.
  public const string ServerRunning = "ERR_PKG_SERVER_RUNNING";

  /// The code of a failure for lip: ServerRunning for ServerRunningException, which the SDK gives
  /// ERR_PKG_OPERATION_FAILED; the code of any other LipException; otherwise none.
  public static string? Of(Exception exception) => exception switch {
    ServerRunningException => ServerRunning,
    LipException lip => lip.Code,
    _ => null,
  };
}
