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

using CliWrap;
using Flurl.Http;
using Flurl;
using Lip.Sdk.Git;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO.Abstractions;
using System.Net;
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
/// Without it, the request goes through Flurl, with the proxy of the current invocation. timeout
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

/// <summary>
/// Starts programs for lip run (prot/lip-run.1.scd).
/// </summary>
public interface IProgramStarter {
  /// <summary>
  /// Starts the program, or throws when it cannot be started.
  /// </summary>
  IStartedProgram Start(ProgramStartInfo start);
}

/// <summary>
/// A program that lip started and whose standard input it writes; its standard output and
/// standard error are those of lip.
/// </summary>
public interface IStartedProgram : IDisposable {
  /// <summary>
  /// The standard input of the program.
  /// </summary>
  Stream StandardInput { get; }

  /// <summary>
  /// Completes with the exit code of the program when it exits.
  /// </summary>
  Task<int> WaitForExit();

  /// <summary>
  /// Ends the program at once (prot/lip-run.1.scd, "Stopping"): on Windows with
  /// TerminateProcess, elsewhere with SIGKILL to the process that lip started. Does nothing when
  /// it has exited.
  /// </summary>
  void Kill();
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
  /// By default, each bar is shown through RunWithProgress, as Message, with its Percentage.
  /// </summary>
  Task ReportProgress(Progress progress) => throw null!;

  /// <summary>
  /// Asks the user for a value and returns the answer. Throws CannotAskException when the user
  /// cannot be asked (e.g. standard input is not a terminal).
  /// </summary>
  Task<string> Ask(string question);
}

/// <summary>
/// The invocation of lip that a command is carried out for: its working directory, environment
/// variables, standard streams and process ID, and what asks its operations to stop, to detach
/// or to cancel. It is the process itself, unless the program carries the command out for
/// another one, as the daemon of the lip CLI does for a client (prot/lip-daemon.1.scd, "Carrying
/// out a command"), in which case everything here is the client's. Current flows with the
/// asynchronous work of the command, so that the commands of several clients run side by side in
/// one process. How the signals of a process map to stopping, detaching and cancelling is the
/// program's to decide (RequestStop, RequestDetach, RequestCancellation).
/// </summary>
public sealed class Invocation {
  /// <summary>
  /// A client's invocation (prot/lip-daemon.1.scd): workingDirectory is absolute, and environment
  /// holds every environment variable of the client.
  /// </summary>
  public Invocation(
      string workingDirectory,
      IReadOnlyDictionary<string, string> environment) => throw null!;

  /// <summary>
  /// The invocation of this process.
  /// </summary>
  public static Invocation Process { get; }

  /// <summary>
  /// The invocation that the running command is carried out for.
  /// </summary>
  public static Invocation Current => throw null!;

  /// <summary>
  /// Makes invocation the current one for the rest of the calling asynchronous flow.
  /// </summary>
  public static void Use(Invocation invocation) => throw null!;

  /// <summary>
  /// The absolute working directory, the workspace of the command (prot/lip.1.scd, "Working
  /// directory").
  /// </summary>
  public string WorkingDirectory => throw null!;

  /// <summary>
  /// The environment variables, or null when they are those of this process.
  /// </summary>
  public IReadOnlyDictionary<string, string>? EnvironmentVariables => throw null!;

  public int ProcessId { get; init; }

  public bool IsInputRedirected { get; init; }

  public bool IsOutputRedirected { get; init; }

  public bool IsErrorRedirected { get; init; }

  /// <summary>
  /// Standard input is an interactive Windows console, a read of which may return nothing though
  /// it has not ended.
  /// </summary>
  public bool InputIsConsole { get; init; }

  /// <summary>
  /// The programs that lip runs write to the standard output and the standard error of this
  /// process itself; otherwise lip passes on what they write.
  /// </summary>
  public bool InheritsStandardStreams { get; init; }

  public required Func<Stream> OpenStandardInput { get; init; }

  public required Func<Stream> OpenStandardOutput { get; init; }

  public required Func<Stream> OpenStandardError { get; init; }

  /// <summary>
  /// Standard output as text.
  /// </summary>
  public TextWriter Out => throw null!;

  /// <summary>
  /// Standard error as text.
  /// </summary>
  public TextWriter Error => throw null!;

  public TextWriter? OutWriter { init => throw null!; }

  public TextWriter? ErrorWriter { init => throw null!; }

  /// <summary>
  /// What lip did for this invocation (RunTrace).
  /// </summary>
  public TraceLog Trace { get; }

  /// <summary>
  /// Cancelled when the user interrupts a workspace operation that changes the workspace, or when
  /// the command is abandoned (prot/lip-daemon.1.scd).
  /// </summary>
  public CancellationToken Cancellation => throw null!;

  public bool IsCancellationRequested => throw null!;

  /// <summary>
  /// Whether an operation of this invocation changes a workspace (WorkspaceTransaction).
  /// </summary>
  public bool AnyTransactionOpen => throw null!;

  public string? GetEnvironmentVariable(string name) => throw null!;

  /// <summary>
  /// Listens for lip being asked to stop (prot/lip-run.1.scd, "Stopping"; RequestStop): calls
  /// stop each time, until the returned registration is disposed. A StopListener.
  /// When the command was abandoned before, stop is called at once, unless a detach listener is
  /// registered (ListenForDetach).
  /// </summary>
  public IDisposable ListenForStop(Action stop) => throw null!;

  /// <summary>
  /// Listens for the client detaching from a managed server (prot/lip-run.1.scd, "Attaching"):
  /// until the returned registration is disposed, a request to detach (RequestDetach; for the
  /// lip CLI, SIGHUP and SIGTERM) and the command being abandoned call detach, and ask lip to
  /// stop no more. When the command was abandoned before, detach is called at once.
  /// </summary>
  public IDisposable ListenForDetach(Action detach) => throw null!;

  /// <summary>
  /// Asks the operations of this invocation to detach (ListenForDetach): calls every detach
  /// listener, once reason is written to the run trace; false when none is registered, and
  /// nothing is done.
  /// </summary>
  public bool RequestDetach(string reason) => throw null!;

  /// <summary>
  /// Asks the operations of this invocation to stop (ListenForStop): calls every stop listener,
  /// once reason is written to the run trace; false when none is registered, and nothing is
  /// done.
  /// </summary>
  public bool RequestStop(string reason) => throw null!;

  /// <summary>
  /// Cancels the operations of this invocation (Cancellation), calling announce first, while no
  /// other request to cancel can; false when they were cancelled before, and nothing is done.
  /// </summary>
  public bool RequestCancellation(Action? announce = null) => throw null!;

  /// <summary>
  /// The command is abandoned (prot/lip-daemon.1.scd, "Carrying out a command"): a client
  /// attached to a managed server detaches, the server of lip run is asked to stop, and anything
  /// else is cancelled.
  /// </summary>
  public void Abandon() => throw null!;
}

/// <summary>
/// lip's per-user directories (prot/lip-userspace.7.scd, "Directories"), following the platform
/// conventions: the known folders on Windows, the XDG Base Directory specification elsewhere, with
/// the environment variables of the current invocation (Invocation).
/// </summary>
public static class LipDirectories {
  /// <summary>
  /// User-editable configuration: %APPDATA%\lip on Windows, $XDG_CONFIG_HOME/lip (default
  /// ~/.config/lip) elsewhere.
  /// </summary>
  public static string Config => throw null!;

  /// <summary>
  /// Data that can be deleted without losing anything: %LOCALAPPDATA%\lip\Cache on Windows, which
  /// has no cache folder of its own, and $XDG_CACHE_HOME/lip (default ~/.cache/lip) elsewhere.
  /// </summary>
  public static string Cache => throw null!;

  /// <summary>
  /// What lip installs to run programs, the Wine of lip among it (prot/lip-userspace.7.scd,
  /// "Data directory"): %LOCALAPPDATA%\lip\Data on Windows, $XDG_DATA_HOME/lip (default
  /// ~/.local/share/lip) elsewhere, macOS included.
  /// </summary>
  public static string Data => throw null!;

  /// <summary>
  /// The files of the daemon (prot/lip-userspace.7.scd): %LOCALAPPDATA%\lip\State on Windows,
  /// $XDG_STATE_HOME/lip (default ~/.local/state/lip) elsewhere.
  /// </summary>
  public static string State => throw null!;

  /// <summary>
  /// The daemon directory, elsewhere than on Windows (prot/lip-daemon.1.scd, "Terms"):
  /// $XDG_RUNTIME_DIR/lip when XDG_RUNTIME_DIR is an absolute path, otherwise the state directory.
  /// </summary>
  public static string Daemon => throw null!;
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
  /// Whether the user of the current invocation is in mainland China: by the time zone of the
  /// system, and, on Windows, the display language and the format locale of the user, elsewhere
  /// LC_ALL, LC_MESSAGES and LANG of the client.
  /// </summary>
  public static bool OfThisInvocation() => throw null!;
}

/// <summary>
/// Starts a process whose standard output and standard error lip reads: every chunk read from its
/// standard output goes to output, and from its standard error to error, one at a time. For the
/// interface (prot/lip-tui.1.scd, "Server"), both go to one output; for the daemon
/// (prot/lip-daemon.1.scd, "Carrying out a command"), to those of the client. On Windows the
/// process gets a console of its own, without a window, so that nothing it does to its console
/// reaches the terminal of lip.
/// </summary>
public sealed class PipedProgramStarter(
    Action<byte[]> output,
    Action<byte[]> error) : IProgramStarter {
  public IStartedProgram Start(ProgramStartInfo start) => throw null!;
}

/// <summary>
/// How to start a program: the file to run, its arguments, and the environment variables to set
/// on top of those of lip. With VerbatimArguments, the arguments are joined with spaces as they
/// are, for a program that parses its command line itself (Windows only); otherwise each argument
/// reaches the program as one argument.
/// </summary>
public sealed record ProgramStartInfo(
    string FileName,
    IReadOnlyList<string> Arguments,
    bool VerbatimArguments,
    string WorkingDirectory,
    IReadOnlyDictionary<string, string> EnvironmentOverrides) {
  /// <summary>
  /// The arguments as one Windows command line, for VerbatimArguments.
  /// </summary>
  public string JoinedArguments => throw null!;
}

/// <summary>
/// How lip run restarts a server that failed (prot/lip-run.1.scd, "Restarting"): after Delay, at
/// most Limit times within Window, by the clock of Time.
/// </summary>
public sealed record RestartPolicy(int Limit, TimeSpan Window, TimeSpan Delay, TimeProvider Time) {
  /// <summary>
  /// The policy of prot/lip-run.1.scd, "Restarting": 5 seconds, at most 5 times within 10
  /// minutes.
  /// </summary>
  public static RestartPolicy Default { get; }
}

/// <summary>
/// The trace of the current invocation (Invocation.Current).
/// </summary>
public static class RunTrace {
  public static void Write(string category, string message) => throw null!;

  /// <summary>
  /// Traces every HTTP request made through Flurl: its method, URL, status and duration, or the
  /// error it failed with; and sends it through the proxy that the environment variables of the
  /// invocation name (InvocationProxy). Before each, checks that .NET can load OpenSSL
  /// (OpenSsl.EnsureLoadable). Requests ask for HTTP/2 and fall back to HTTP/1.1 where the server
  /// or proxy does not offer it, so that concurrent requests to one host share a connection
  /// instead of each opening its own.
  /// </summary>
  public static void TraceHttp() => throw null!;

  /// <summary>
  /// Every line written so far for the current invocation, oldest first.
  /// </summary>
  public static string Dump() => throw null!;
}

/// <summary>
/// What lip run tells about the servers it runs, besides its messages, for the interface and the
/// managed servers (prot/lip-run.1.scd, "Managed servers").
/// </summary>
public sealed record ServerRunOptions {
  /// <summary>
  /// How a server that failed is restarted.
  /// </summary>
  public RestartPolicy Restart { get; init; }

  /// <summary>
  /// Called each time a server has started.
  /// </summary>
  public Action? Started { get; init; }

  /// <summary>
  /// Called with the exit code of the server when lip waits to restart it.
  /// </summary>
  public Action<int>? Restarting { get; init; }

  /// <summary>
  /// The user accepts the license of Rosetta 2 (--accept-rosetta-license), so that preparing the
  /// system installs it without asking (prot/lip-workspace.7.scd, "System dependencies").
  /// </summary>
  public bool AcceptRosettaLicense { get; init; }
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

  public Task ReportProgress(Progress progress) => throw null!;

  public Task<string> Ask(string question) => throw null!;
}

/// <summary>
/// Listens for lip being asked to stop (prot/lip-run.1.scd, "Stopping"): calls stop each time,
/// until the returned registration is disposed.
/// </summary>
public delegate IDisposable StopListener(Action stop);

/// <summary>
/// What lip did for one invocation, in order: network requests, hook commands and their output,
/// messages shown to the user. It is kept in memory and written to the failure report when a
/// command fails (prot/lip.1.scd), so that the report shows how lip got to the failure.
/// </summary>
public sealed class TraceLog {
}

/// <summary>
/// Running programs in a workspace (prot/lip-workspace.7.scd, "Running programs"): hook commands
/// and the server (prot/lip-run.1.scd).
/// </summary>
public static class WorkspaceProgram {
  /// <summary>
  /// The server of a workspace with a loader, at the workspace root (prot/lip-run.1.scd).
  /// </summary>
  public const string ModServerFileName = "bedrock_server_mod.exe";

  /// <summary>
  /// The Windows server of a workspace without a loader (prot/lip-run.1.scd).
  /// </summary>
  public const string WindowsServerFileName = "bedrock_server.exe";

  /// <summary>
  /// The Linux server (prot/lip-run.1.scd).
  /// </summary>
  public const string LinuxServerFileName = "bedrock_server";

  /// <summary>
  /// Whether lip runs the Linux server here: on Linux on x64 only (prot/lip-run.1.scd).
  /// </summary>
  public static bool RunsLinuxServer => throw null!;

  /// <summary>
  /// The files that hold the certificates of the certificate authorities that the system trusts,
  /// as one PEM file, on the Linux distributions that have one, in the order lip looks for them
  /// (prot/lip-run.1.scd).
  /// </summary>
  public static readonly IReadOnlyList<string> CaCertificateFiles;

  /// <summary>
  /// WINEDLLOVERRIDES unless lip has it: no Wine Mono and Wine Gecko, which Wine would offer to
  /// download in a window that waits for the user when it creates the prefix, and no graphics
  /// driver, which waits forever for a window server that a user not logged in to the desktop of
  /// macOS cannot reach (prot/lip-workspace.7.scd, "Running programs").
  /// </summary>
  public const string WineDllOverrides = "mscoree,mshtml=;winemac.drv,winex11.drv=d";
}
