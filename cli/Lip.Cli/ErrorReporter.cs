using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;
using Flurl.Http;
using Lip.Cli.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Install;
using Lip.Sdk.PackageFile;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Lip.Cli;

/// Why a command failed: a summary, what the user can do about it, and the failure report
/// (prot/lip.1.scd) or why it could not be written. Cancelled: the user cancelled the command,
/// and nothing else is known or written.
public sealed record Failure(
    string Summary,
    IReadOnlyList<string> Hints,
    string? ReportPath,
    string? ReportError,
    string Details,
    bool Cancelled);

/// Tells the user why a command failed, in plain words with what to do about it, and writes
/// everything known about the failure to a failure report below .lip/logs (prot/lip.1.scd).
public static class ErrorReporter {
  private const string IssuesUrl = "https://github.com/LiteLDev/lip/issues";
  private const int KeptReports = 20;

  /// Reports the failure on the standard error of this process and returns the exit code.
  public static int Report(Exception exception, string[] args, bool cancelled) =>
      Report(exception, args, cancelled, ConsoleProfile.CreateStandardError());

  /// Reports the failure of a command of the current invocation (Invocation) through console, its
  /// standard error, and returns the exit code.
  public static int Report(
      Exception exception, string[] args, bool cancelled, IAnsiConsole console) {
    TextWriter error = Invocation.Current.Error;
    // A usage error is fully described by its message; there is nothing to analyze.
    if (exception is CommandAppException or UsageException) {
      if (exception is CommandAppException { Pretty: { } pretty }) {
        console.Write(pretty);
      } else {
        console.MarkupLine($"[bold red]error:[/] {Markup.Escape(exception.Message)}");
      }
      console.MarkupLine("Run [blue]lip --help[/] to see how to use lip.");
      return 1;
    }

    Failure failure = Describe(exception, args, cancelled);
    if (failure.Cancelled) {
      console.MarkupLine("[bold red]Cancelled.[/] Any changes to the workspace were undone.");
      return 1;
    }

    // Written without the console's line wrapping, which would break URLs and paths apart.
    console.Markup("[bold red]error:[/] ");
    error.WriteLine(failure.Summary);
    foreach (string hint in failure.Hints) {
      console.Markup("[yellow]hint:[/] ");
      error.WriteLine(hint);
    }

    if (failure.ReportPath is { } path) {
      console.WriteLine();
      console.MarkupLine($"Full report: [blue]{Markup.Escape(path)}[/]");
    } else {
      // The report is lost; show its most important part instead.
      error.WriteLine();
      error.WriteLine($"Could not write a failure report ({failure.ReportError}). Details:");
      error.WriteLine(failure.Details);
    }

    return 1;
  }

  /// Works out why a command failed, and writes the failure report, without telling the user:
  /// for Report, and for the interface (prot/lip-tui.1.scd), which shows it itself.
  public static Failure Describe(Exception exception, string[] args, bool cancelled) =>
      Describe(exception, args, cancelled, Invocation.Current.WorkingDirectory);

  /// As Describe, with the failure report below workspace instead of the working directory of
  /// the current invocation: for the interface, whose commands are those of the selected
  /// workspace. The path of the report is relative to workspace.
  public static Failure Describe(
      Exception exception, string[] args, bool cancelled, string workspace) =>
      Describe(
          exception, cancelled,
          (summary, hints) => WriteReport(exception, args, summary, hints, workspace));

  /// As Describe, with the failure report written by writeReport, which gets the summary and
  /// the hints and returns the path of the report: for whoever shows failures as lip does
  /// without writing where lip writes, as the screenshots of the documentation do.
  public static Failure Describe(
      Exception exception,
      bool cancelled,
      Func<string, IReadOnlyList<string>, string> writeReport) {
    IReadOnlyList<Exception> failures = Unwrap(exception);

    if (cancelled && failures.All(f => Chain(f).Any(e => e is OperationCanceledException))) {
      return new Failure("Cancelled.", [], null, null, "", Cancelled: true);
    }

    string summary = Redact(Summarize(failures));
    List<string> hints = [.. Hints(exception)];
    bool bug = failures.Any(f => Chain(f).Any(IsBug));
    if (bug) {
      hints.Add($"This looks like a bug in lip. Please report it at {IssuesUrl} and attach the"
          + " full report.");
    }

    string details = Redact(exception.ToString());
    try {
      return new Failure(
          summary, hints, writeReport(summary, hints), null, details, Cancelled: false);
    }
    catch (Exception reportException) {
      return new Failure(
          summary, hints, null, reportException.Message, details, Cancelled: false);
    }
  }

  /// The failures of the command: the exceptions inside aggregate and reflection wrappers.
  private static List<Exception> Unwrap(Exception exception) {
    return exception switch {
      AggregateException aggregate => [.. aggregate.Flatten().InnerExceptions.SelectMany(Unwrap)],
      TargetInvocationException { InnerException: { } inner } => Unwrap(inner),
      _ => [exception],
    };
  }

  /// An exception and its inner exceptions, outermost first.
  private static IEnumerable<Exception> Chain(Exception exception) {
    for (Exception? current = exception; current is not null; current = current.InnerException) {
      if (current is AggregateException aggregate) {
        yield return aggregate;
        foreach (Exception inner in aggregate.Flatten().InnerExceptions.SelectMany(Chain)) {
          yield return inner;
        }
        yield break;
      }
      yield return current;
    }
  }

  /// The message of each failure, followed by the messages of its causes that add something.
  private static string Summarize(IReadOnlyList<Exception> failures) {
    StringBuilder builder = new();
    foreach (Exception failure in failures) {
      if (failures.Count > 1) {
        builder.Append(builder.Length == 0 ? "" : "\n").Append("• ");
      }

      string shown = "";
      foreach (Exception cause in Chain(failure)) {
        string message = OwnMessage(cause);
        if (message.Length == 0 || shown.Contains(message, StringComparison.Ordinal)) {
          continue;
        }

        builder.Append(shown.Length == 0 ? message : $"\n  caused by: {message}");
        shown += message;
      }
    }
    return builder.ToString();
  }

  /// The message of an exception without the messages of its inner exceptions, which
  /// AggregateException appends in parentheses.
  private static string OwnMessage(Exception exception) {
    string message = exception.Message;
    if (exception is AggregateException aggregate) {
      foreach (Exception inner in aggregate.InnerExceptions) {
        message = message.Replace($" ({inner.Message})", "", StringComparison.Ordinal);
      }
    }
    return message.Trim();
  }

  /// What the user can do about the failures of a command, without the advice to report a bug:
  /// the hints of the exceptions of each failure and its causes, once each.
  public static IReadOnlyList<string> Hints(Exception exception) =>
      [.. Unwrap(exception).SelectMany(FailureHints).Distinct()];

  /// What the user can do about a failure: the hints of the exceptions of its chain. A file of a
  /// package that is missing where its package file says is a problem of the package, so the
  /// advice for a mistyped name does not apply then.
  private static IEnumerable<string> FailureHints(Exception failure) {
    List<Exception> chain = [.. Chain(failure)];
    // The missing files of packages: the 404 answers behind each asset that was not obtained.
    HashSet<Exception> missingFiles = new(ReferenceEqualityComparer.Instance);
    foreach (AssetUnavailableException asset in chain.OfType<AssetUnavailableException>()) {
      missingFiles.UnionWith(Chain(asset).Where(IsMissingFile));
    }

    // A certificate that could not be verified is not a problem of the network, which carried
    // the answer.
    bool certificate = chain.Any(e => e is AuthenticationException);
    return chain.SelectMany(e => HintsOf(e, e switch {
      AssetUnavailableException asset => Chain(asset).Any(IsMissingFile),
      _ => missingFiles.Contains(e),
    })).Where(hint => !(certificate && hint == NetworkHint));
  }

  private static bool IsMissingFile(Exception exception) => exception is HttpRequestException {
    StatusCode: HttpStatusCode.NotFound or HttpStatusCode.Gone
  };

  /// What the user can do about an exception. assetMissing: whether it is (or is behind) a file
  /// of a package that the server does not have.
  private static IEnumerable<string> HintsOf(Exception exception, bool assetMissing) {
    switch (exception) {
      case AssetUnavailableException asset when assetMissing:
        yield return $"A file that {asset.Name} {asset.Version} publishes is missing from where"
            + " its package file says it is, so this version cannot be installed. This is a"
            + " problem of the package, not of your setup: report it to its author"
            + (asset.IssuesUrl is { } issues ? $" at {issues}" : "")
            + $", or request another version, such as '{asset.Name}@<version>'.";
        break;
      case HttpRequestException { StatusCode: HttpStatusCode.NotFound or HttpStatusCode.Gone }
          when assetMissing:
        break;
      // GitHub answers 401 for a repository that does not exist or is private.
      case HttpRequestException { StatusCode: HttpStatusCode.NotFound or HttpStatusCode.Unauthorized }:
        yield return "The repository or file does not exist, or is private. Check the package"
            + " name and version for typos, and that the repository is public.";
        break;
      case HttpRequestException { StatusCode: HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests }:
        yield return "The server refused the request, possibly because too many requests were"
            + " sent. Wait a while and try again, or set a GitHub proxy with"
            + " 'lip config set github_proxy <URL>'.";
        break;
      case HttpRequestException { StatusCode: >= HttpStatusCode.InternalServerError }:
        yield return "The server had a problem. Try again later.";
        break;
      case AuthenticationException:
        yield return CertificateHint;
        break;
      case HttpRequestException or FlurlHttpException or SocketException or TimeoutException:
        yield return NetworkHint;
        break;
      case TaskCanceledException { InnerException: TimeoutException }:
        yield return NetworkHint;
        break;
      case UnauthorizedAccessException:
        yield return "lip is not allowed to access a file. Check that it is not read-only and"
            + " that you may write to the workspace.";
        break;
      case IOException io when IsSharingViolation(io):
        yield return "A file is in use by another program. Stop the server and other programs"
            + " that use the workspace, then try again.";
        break;
      case IOException io when IsDiskFull(io):
        yield return "The disk is full. Free some space, then try again.";
        break;
      case CommandFailedException:
        yield return "A hook command of a package failed. Check its output above, fix what it"
            + " reports, then try again.";
        break;
      case CannotAskException:
        yield return "Run lip in an interactive terminal.";
        break;
      case DependencyResolutionException { Hints.Count: > 0 } resolution:
        foreach (string hint in resolution.Hints) {
          yield return hint;
        }

        break;
      case DependencyResolutionException:
        yield return "Request other versions of the packages named above, or install fewer of"
            + " them together.";
        break;
      case WorkspaceBusyException:
        break;
    }
  }

  private const string NetworkHint = "lip could not reach the server. Check your network"
      + " connection. If GitHub is slow or blocked where you are, set a GitHub proxy with"
      + " 'lip config set github_proxy <URL>'.";

  /// What to do when the certificate of a server could not be verified: on Linux, minimal
  /// systems such as the images of Docker have no certificates of certificate authorities until
  /// the package ca-certificates is installed.
  private static string CertificateHint =>
      "lip could not verify the certificate of the server."
      + (OperatingSystem.IsLinux()
          ? " When this system has no certificates of certificate authorities, install them: the"
            + " package ca-certificates of the distribution, e.g. with 'apt-get install"
            + " ca-certificates' or 'dnf install ca-certificates' as root."
          : "")
      + " When a proxy or a security program inspects HTTPS connections, make the system trust"
      + " its certificate.";

  private static bool IsSharingViolation(IOException exception) =>
      OperatingSystem.IsWindows() && (exception.HResult & 0xFFFF) is 32 or 33;

  // ERROR_DISK_FULL and ERROR_HANDLE_DISK_FULL on Windows, ENOSPC elsewhere.
  private static bool IsDiskFull(IOException exception) =>
      OperatingSystem.IsWindows()
          ? (exception.HResult & 0xFFFF) is 0x70 or 0x27
          : exception.HResult == 28;

  /// Exceptions that only a mistake in lip itself throws.
  private static bool IsBug(Exception exception) =>
      exception is NullReferenceException
          or IndexOutOfRangeException
          or InvalidCastException
          or KeyNotFoundException
          or NotImplementedException
          or ArgumentNullException
          or ArgumentOutOfRangeException
          or ObjectDisposedException
          or DivideByZeroException;

  /// Writes the failure report below workspace and returns its path relative to it.
  private static string WriteReport(
      Exception exception,
      string[] args,
      string summary,
      IReadOnlyList<string> hints,
      string workspace) {
    Invocation invocation = Invocation.Current;
    string lipDirectory = Path.Join(workspace, ".lip");
    bool created = !Directory.Exists(lipDirectory);
    string logs = Directory.CreateDirectory(Path.Join(lipDirectory, "logs")).FullName;
    if (created && OperatingSystem.IsWindows()) {
      File.SetAttributes(lipDirectory, File.GetAttributes(lipDirectory) | FileAttributes.Hidden);
    }

    DateTimeOffset now = DateTimeOffset.UtcNow;
    string name = string.Create(
        CultureInfo.InvariantCulture,
        $"{now:yyyyMMdd'T'HHmmss'Z'}-{invocation.ProcessId}.log");

    using (StreamWriter writer = new(
        new FileStream(Path.Join(logs, name), FileMode.CreateNew, FileAccess.Write),
        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))) {
      writer.NewLine = "\n";
      writer.Write(Redact(Render(exception, args, summary, hints, now, invocation, workspace)));
    }

    Prune(logs);
    return Path.Join(".lip", "logs", name);
  }

  private static string Render(
      Exception exception,
      string[] args,
      string summary,
      IReadOnlyList<string> hints,
      DateTimeOffset now,
      Invocation invocation,
      string workspace) {
    StringBuilder report = new();
    void Section(string title) => report.Append('\n').Append("== ").Append(title).Append(" ==\n");
    void Field(string name, string? value) =>
        report.Append(CultureInfo.InvariantCulture, $"{name + ":",-20}{value}\n");

    report.Append("lip failure report\n");
    Section("Environment");
    Field("Time (UTC)", now.ToString("O", CultureInfo.InvariantCulture));
    Field("lip version", Assembly.GetEntryAssembly()?
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);
    Field("Command", "lip " + string.Join(' ', args.Select(Quote)));
    Field("Working directory", workspace);
    Field("OS", RuntimeInformation.OSDescription);
    Field("RID lip runs on", RuntimeInformation.RuntimeIdentifier);
    Field("Architecture", $"OS {RuntimeInformation.OSArchitecture}, process {RuntimeInformation.ProcessArchitecture}");
    Field(".NET", RuntimeInformation.FrameworkDescription);
    Field("Config directory", LipDirectories.Config);
    Field("Cache directory", LipDirectories.Cache);
    Field("Terminal", $"stdin {(invocation.IsInputRedirected ? "redirected" : "terminal")},"
        + $" stdout {(invocation.IsOutputRedirected ? "redirected" : "terminal")},"
        + $" stderr {(invocation.IsErrorRedirected ? "redirected" : "terminal")}");
    Field("Daemon", invocation.InheritsStandardStreams
        ? "no"
        : $"process {Environment.ProcessId}");
    foreach (string variable in (string[])["XDG_CONFIG_HOME", "XDG_CACHE_HOME", "HTTPS_PROXY", "HTTP_PROXY", "NO_PROXY"]) {
      if (invocation.GetEnvironmentVariable(variable) is { } value) {
        Field(variable, value);
      }
    }

    Section("Error");
    report.Append(summary).Append('\n');
    foreach (string hint in hints) {
      report.Append("hint: ").Append(hint).Append('\n');
    }

    Section("Exception");
    report.Append(exception).Append('\n');
    foreach (Exception cause in Chain(exception).Where(e => e.Data.Count > 0)) {
      report.Append(CultureInfo.InvariantCulture, $"Data of {cause.GetType().FullName}:\n");
      foreach (System.Collections.DictionaryEntry entry in cause.Data) {
        report.Append(CultureInfo.InvariantCulture, $"  {entry.Key} = {entry.Value}\n");
      }
    }

    Section("Workspace (.lip)");
    try {
      string lipDirectory = Path.Join(workspace, ".lip");
      foreach (string entry in Directory.EnumerateFileSystemEntries(lipDirectory)
          .Order(StringComparer.Ordinal)) {
        string entryName = Path.GetFileName(entry);
        if (entryName == "logs") {
          continue;
        }
        report.Append(Directory.Exists(entry)
            ? $"{entryName}/\n"
            : $"{entryName} ({new FileInfo(entry).Length} bytes)\n");
      }
      foreach (string file in Directory.EnumerateFiles(lipDirectory).Order(StringComparer.Ordinal)) {
        string fileName = Path.GetFileName(file);
        if (fileName == "journal") {
          report.Append(CultureInfo.InvariantCulture, $"\n--- {fileName} ---\n")
              .Append(File.ReadAllText(file)).Append('\n');
        }
      }
    }
    catch (Exception ex) {
      report.Append(CultureInfo.InvariantCulture, $"(cannot read: {ex.Message})\n");
    }

    Section("Trace");
    report.Append(RunTrace.Dump());
    return report.ToString();
  }

  // Credentials in URLs, such as a proxy's, are not written to the report.
  /// Masks credentials in the URLs of a text: the user info (https://user:token@host/) and the
  /// values of query parameters (?token=...), except the harmless git 'service' parameter. A
  /// github_proxy set by the user may carry either.
  private static string Redact(string text) =>
      Regex.Replace(text, @"\b[A-Za-z][A-Za-z0-9+.-]*://[^\s'""<>]+", url => {
        string redacted = Regex.Replace(url.Value, @"^([^:]+://)[^/?#@]+@", "$1***@");
        return Regex.Replace(redacted, @"([?&][^=&#]+)=([^&#]*)", parameter =>
            parameter.Groups[1].Value is "?service" or "&service" || parameter.Groups[2].Length == 0
                ? parameter.Value
                : $"{parameter.Groups[1].Value}=***");
      });

  private static string Quote(string arg) =>
      arg.Length > 0 && !arg.Any(c => char.IsWhiteSpace(c) || c is '"' or '\'')
          ? arg
          : $"\"{arg.Replace("\"", "\\\"", StringComparison.Ordinal)}\"";

  // Report names start with their time, so they sort from oldest to newest.
  private static void Prune(string logs) {
    try {
      foreach (string old in Directory.GetFiles(logs, "*.log")
          .Order(StringComparer.Ordinal)
          .SkipLast(KeptReports)) {
        File.Delete(old);
      }
    }
    catch (IOException) {
    }
    catch (UnauthorizedAccessException) {
    }
  }
}
