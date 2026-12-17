// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Infrastructure.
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

using Flurl.Http;
using Flurl;
using Lip.Sdk.Git;
using Lip.Sdk.Host;
using System.IO.Abstractions;
using System.Text;

namespace Lip.Sdk.Infrastructure;

/// <summary>
/// Thrown when lip needs an answer from the user but cannot ask for it.
/// </summary>
public class CannotAskException(string message, string code = ErrorCodes.PkgOperationFailed)
    : LipException(code, message) {
}

/// <summary>
/// Thrown when a hook command cannot be started or exits with a non-zero code.
/// </summary>
public class CommandFailedException : LipException {
  // No public constructor.
  internal CommandFailedException() => throw null!;
}

/// <summary>
/// Failures of the network or of the server are HttpRequestExceptions naming the URL, with the
/// HTTP status code when the server answered; failures of writing the file are IOExceptions or
/// UnauthorizedAccessExceptions naming the file. With one address, its failure is thrown as it
/// is; with the proxy and GitHub, an HttpRequestException naming both, with both failures.
///
/// githubProxy: the value of github_proxy as a URL; null when it is not set or empty.
///
/// A body of at least segmentedFrom bytes from a server that accepts byte ranges is downloaded
/// as Segments ranges at once, each over a connection of its own, since servers such as that of
/// GitHub releases send each connection far slower than they send several; when a range is not
/// given as asked, the body is downloaded again whole.
/// </summary>
public class FileDownloader(
    IUserInteraction userInteraction,
    Url? githubProxy = null,
    long segmentedFrom = 8 << 20) : IFileDownloader {
  /// <summary>
  /// How many ranges a large body is downloaded as.
  /// </summary>
  public const int Segments = 8;

  public Task DownloadFile(
      Url url,
      IFileInfo destination,
      Action<Url>? validate = null) => throw null!;

  public Task<byte[]> Download(
      Url url,
      Action<byte[], Url>? validate = null,
      bool direct = false) => throw null!;
}

public static class FileSystemExtensions {
  /// <summary>
  /// The directory with a separator at its end, so that exactly the paths below it start with
  /// the result: a root such as C:\ or / already ends in one and is kept as it is.
  /// </summary>
  public static string WithTrailingSeparator(this IPath path, string directory) => throw null!;

  /// <summary>
  /// Whether an exception is a failure of the file system: a file that cannot be found, read,
  /// written or accessed.
  /// </summary>
  public static bool IsFileError(Exception ex) => throw null!;

  /// <summary>
  /// A file system failure with a message saying what lip was doing, of the same kind as the
  /// failure (UnauthorizedAccessException or IOException), which is kept as the inner exception.
  /// </summary>
  public static Exception WrapFileError(string message, Exception inner) => throw null!;
}

/// <summary>
/// The reachability check of GitHub (prot/lip-tui.1.scd, "GitHub reachability"): an HTTPS GET of
/// the references of the repository of lip, directly or through a GitHub proxy, which succeeds
/// when a response of status 2xx arrives in time.
///
/// send sends a GET of a URL, following redirects, and returns the status of the response once
/// its headers arrive; it throws when no response arrives, and stops when the token is cancelled.
/// Without it, the request goes through Flurl, with the proxy of the current environment (Host.HostProxy). timeout
/// is how long the check waits for the response: Timeout when not given.
/// </summary>
public sealed class GithubProbe(
    Func<Url, CancellationToken, Task<int>>? send = null,
    TimeSpan? timeout = null) {
  /// <summary>
  /// The URL of the request of the check.
  /// </summary>
  public const string ProbeUrl = "https://github.com/LiteLDev/lip.git/info/refs?service=git-upload-pack";

  /// <summary>
  /// How long the check waits for the response (prot/lip-tui.1.scd, "GitHub reachability").
  /// </summary>
  public static readonly TimeSpan Timeout;

  /// <summary>
  /// Checks that GitHub is reached, directly when proxy is null or empty, otherwise through the
  /// proxy, a URI prefix as github_proxy is (prot/config.toml.5.scd). Returns null when it is,
  /// otherwise why it is not. Throws OperationCanceledException when the token is cancelled.
  /// </summary>
  public Task<string?> Check(
      string? proxy,
      CancellationToken cancellationToken = default) => throw null!;
}

/// <summary>
/// Downloads the body of a successful response to an HTTPS GET of a URL, following redirects
/// (prot/lip-package.7.scd, "URLs", prot/lip-userspace.7.scd, "Cache"). A request to GitHub is
/// sent through github_proxy first when one is set, then directly when that fails
/// (prot/config.toml.5.scd, "User configuration"), so that every download of lip honours it.
///
/// validate, when given, checks what an address gave, named by the URL it was downloaded from,
/// and throws when it is not what was asked for (e.g. a proxy's error page, or a file whose
/// SHA-256 differs): the next address is then tried, as when the request fails.
/// </summary>
public interface IFileDownloader {
  /// <summary>
  /// Downloads url to the file destination, which each address writes over.
  /// </summary>
  Task DownloadFile(Url url, IFileInfo destination, Action<Url>? validate = null);

  /// <summary>
  /// Downloads url into memory. direct: the request is sent to url only, never through
  /// github_proxy.
  /// </summary>
  Task<byte[]> Download(Url url, Action<byte[], Url>? validate = null, bool direct = false);
}

public interface IUserInteraction {
  Task PrintInfo(string message);

  Task PrintSuccess(string message);

  Task PrintWarning(string message);

  Task PrintError(string message);

  Task RunWithProgress(string message, Func<IProgress<double>, Task> action);

  /// <summary>
  /// Reports one progress update (lip-sdk(3), "Progress"); the SDK reports its progress so. The
  /// task completes once the update is shown; for the update that is Done, once its bar is gone.
  /// message describes the bar in English, e.g. "Downloading &lt;url&gt;", for a host that shows
  /// it. By default, each bar is shown through RunWithProgress, as message, with its percentage.
  /// </summary>
  Task ReportProgress(Progress progress, string message) => throw null!;

  /// <summary>
  /// Asks the user for a value and returns the answer. Throws CannotAskException when the user
  /// cannot be asked (e.g. standard input is not a terminal).
  /// </summary>
  Task<string> Ask(string question);
}

/// <summary>
/// Whether the user is in mainland China (prot/config.toml.5.scd, "Region"), so that lip sends
/// the GitHub requests through the automatic proxy when github_proxy is not configured.
/// LeviLauncher and LeviLauncher for Android decide the same way.
/// </summary>
public static class MainlandChina {
  /// <summary>
  /// The proxy that lip uses when github_proxy is not configured and the user is in mainland
  /// China.
  /// </summary>
  public const string AutomaticProxy = "https://gh-proxy.org/https://github.com";

  /// <summary>
  /// Whether a time zone or one of the locales says that the user is in mainland China.
  /// </summary>
  public static bool Detect(string? timeZoneId, IEnumerable<string?> locales) => throw null!;

  /// <summary>
  /// Whether the user of an environment is in mainland China: by its time zone and its locales
  /// (Host.IEnvironment), which the host reads of the system.
  /// </summary>
  public static bool Of(Lip.Sdk.Host.IEnvironment environment) => throw null!;
}

/// <summary>
/// The trace of the work that runs: the TraceLog that Use made current for the calling
/// asynchronous flow, otherwise that of the process. A host that carries out the commands of
/// several users side by side in one process, as the daemon of lip does, gives each its own.
/// </summary>
public static class RunTrace {
  /// <summary>
  /// The trace of the process.
  /// </summary>
  public static TraceLog Process { get; }

  /// <summary>
  /// The current trace.
  /// </summary>
  public static TraceLog Current => throw null!;

  /// <summary>
  /// Makes trace the current one for the rest of the calling asynchronous flow.
  /// </summary>
  public static void Use(TraceLog trace) => throw null!;

  public static void Write(string category, string message) => throw null!;

  /// <summary>
  /// Every line written so far to the current trace, oldest first.
  /// </summary>
  public static string Dump() => throw null!;
}

/// <summary>
/// A user interaction that shows nothing and cannot ask: for what runs in the background, such
/// as the cache of the catalogue.
/// </summary>
public sealed class SilentUserInteraction : IUserInteraction {
  public Task PrintInfo(string message) => throw null!;

  public Task PrintSuccess(string message) => throw null!;

  public Task PrintWarning(string message) => throw null!;

  public Task PrintError(string message) => throw null!;

  public Task RunWithProgress(string message, Func<IProgress<double>, Task> action) => throw null!;

  public Task ReportProgress(Progress progress, string message) => throw null!;

  public Task<string> Ask(string question) => throw null!;
}

/// <summary>
/// What lip did for one invocation, in order: network requests, hook commands and their output,
/// messages shown to the user. It is kept in memory and written to the failure report when a
/// command fails (prot/lip.1.scd), so that the report shows how lip got to the failure.
/// </summary>
public sealed class TraceLog {
}

