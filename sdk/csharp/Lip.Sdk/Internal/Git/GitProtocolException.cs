namespace Lip.Sdk.Internal.Git;

/// Thrown when a git remote misbehaves, reports an error, or sends malformed data.
internal class GitProtocolException(string message, Exception? innerException = null)
    : LipException(ErrorCodes.PkgDownloadFailed, message, innerException);

/// Thrown when the content of a repository is something lip cannot handle (a file name that is
/// not valid, an object that is too large, an object of the wrong type). Unlike other protocol
/// failures, trying again or using another server does not help. The message is the reason, in
/// plain words, without a final period.
internal sealed class UnusableRepositoryException(string reason) : GitProtocolException(reason);
