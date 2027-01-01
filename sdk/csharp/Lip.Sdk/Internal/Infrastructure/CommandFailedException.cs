namespace Lip.Sdk.Internal.Infrastructure;

/// Thrown when a hook command cannot be started or exits with a non-zero code.
internal class CommandFailedException(string message, Exception? inner = null)
    : LipException(ErrorCodes.PkgHookFailed, message, inner);
