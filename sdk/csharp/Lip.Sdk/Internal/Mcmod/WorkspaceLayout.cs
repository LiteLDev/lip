using System.IO.Abstractions;

namespace Lip.Sdk.Internal.Mcmod;

/// Helpers for messages about files of the workspace.
internal static class WorkspaceErrors {
  /// An exception of the type of a file system exception (IOException or
  /// UnauthorizedAccessException), with a message saying what lip was doing and the exception as
  /// its cause, so that the type-based hints still apply.
  public static Exception Wrap(Exception ex, string message) => ex switch {
    UnauthorizedAccessException => new UnauthorizedAccessException(message, ex),
    IOException => new IOException(message, ex),
    _ => new InvalidOperationException(message, ex),
  };

  /// The message of an exception as a sentence, for messages that cannot keep the exception.
  public static string Reason(Exception ex) {
    string message = ex.Message.Trim();
    return message.Length == 0 || message.EndsWith('.') || message.EndsWith('!')
        || message.EndsWith('?')
            ? message
            : message + ".";
  }

  /// A path as the user knows it: relative to the workspace root and '/'-separated when it is in
  /// the workspace, else as it is.
  public static string Show(IFileSystem fs, string root, string path) {
    string relative = fs.Path.GetRelativePath(root, path);
    return relative == ".." || relative.StartsWith(".." + fs.Path.DirectorySeparatorChar,
        StringComparison.Ordinal) || fs.Path.IsPathRooted(relative)
            ? path
            : relative.Replace('\\', '/');
  }
}
