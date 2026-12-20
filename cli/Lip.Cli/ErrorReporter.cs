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
using Lip.Cli.Infrastructure;
using Lip.Sdk;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Lip.Cli;

/// Why a command failed: a summary, what the user can do about it, and the failure report
/// (protocol/lip.1.scd) or why it could not be written.
public sealed record Failure(
    string Summary,
    IReadOnlyList<string> Hints,
    string? ReportPath,
    string? ReportError,
    string Details,
    bool Cancelled);

/// Tells the user why a command failed, mapping LipException.Code to CLI-specific hints, and
/// writes everything known about the failure to a failure report below .lip/logs (protocol/lip.1.scd).
public static class ErrorReporter {
  private const string IssuesUrl = "https://github.com/LiteLDev/lip/issues";
  private const int KeptReports = 20;

  public static int Report(Exception exception, string[] args, bool cancelled) =>
      Report(exception, args, cancelled, ConsoleProfile.CreateStandardError());

  public static int Report(
      Exception exception, string[] args, bool cancelled, IAnsiConsole console) {
    TextWriter error = Invocation.Current.Error;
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
      error.WriteLine();
      error.WriteLine($"Could not write a failure report ({failure.ReportError}). Details:");
      error.WriteLine(failure.Details);
    }

    return 1;
  }

  public static Failure Describe(Exception exception, string[] args, bool cancelled) =>
      Describe(exception, args, cancelled, Invocation.Current.WorkingDirectory);

  public static Failure Describe(
      Exception exception, string[] args, bool cancelled, string workspace) =>
      Describe(
          exception, cancelled,
          (summary, hints) => WriteReport(exception, args, summary, hints, workspace));

  public static Failure Describe(
      Exception exception,
      bool cancelled,
      Func<string, IReadOnlyList<string>, string> writeReport) {
    IReadOnlyList<Exception> failures = Unwrap(exception);

    if (cancelled && failures.All(f => Chain(f).Any(
        e => e is OperationCanceledException
            || e is LipException { Code: ErrorCodes.PkgTaskCancelled }))) {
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

  private static List<Exception> Unwrap(Exception exception) => exception switch {
    AggregateException aggregate => [.. aggregate.Flatten().InnerExceptions.SelectMany(Unwrap)],
    TargetInvocationException { InnerException: { } inner } => Unwrap(inner),
    _ => [exception],
  };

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

  private static string OwnMessage(Exception exception) {
    string message = exception.Message;
    if (exception is AggregateException aggregate) {
      foreach (Exception inner in aggregate.InnerExceptions) {
        message = message.Replace($" ({inner.Message})", "", StringComparison.Ordinal);
      }
    }

    return message.Trim();
  }

  public static IReadOnlyList<string> Hints(Exception exception) =>
      [.. Unwrap(exception).SelectMany(FailureHints).Distinct()];

  private static IEnumerable<string> FailureHints(Exception failure) {
    List<Exception> chain = [.. Chain(failure)];
    bool certificate = chain.Any(e => e is AuthenticationException);
    return chain.SelectMany(HintsOf)
        .Where(hint => !(certificate && hint == NetworkHint));
  }

  private static IEnumerable<string> HintsOf(Exception exception) {
    switch (exception) {
      case CannotAskException:
        yield return "Run lip in an interactive terminal.";
        break;
      case LipException { Code: ErrorCodes.PkgWorkspaceLocked }:
        break;
      case LipException { Code: ErrorCodes.PkgHookFailed }:
        yield return "A hook command of a package failed. Check its output above, fix what it"
            + " reports, then try again.";
        break;
      case LipException { Code: ErrorCodes.PkgGameVersionUnsupported }:
        yield return "Set up or change the server game version with 'lip setup --game <version>'"
            + " (see 'lip setup --help').";
        break;
      case LipException { Code: ErrorCodes.LoaderNoCompatibleVersion or ErrorCodes.LoaderVersionUnsupported }:
        yield return "Choose a compatible game and loader version with 'lip setup --game <version>"
            + " --loader levilamina[@<version>]', or omit '--loader' for vanilla.";
        break;
      case LipException { Code: ErrorCodes.FetchLoaderDb }:
        yield return "Try again later, or specify the loader version directly with"
            + " 'lip setup --game <version> --loader levilamina@<version>'.";
        break;
      case LipException { Code: ErrorCodes.PkgNotInstalled }:
        yield return "Run 'lip list' to see the installed packages and their identities, or"
            + " 'lip install <package>' to install a package.";
        break;
      case LipException { Code: ErrorCodes.PkgAlreadyInstalled }:
        yield return "Run 'lip update <package>' to update an installed package, or 'lip setup'"
            + " to change the game or loader.";
        break;
      case LipException { Code: ErrorCodes.PkgInvalidArgument } invalid:
        if (invalid.Message.Contains("names the game", StringComparison.OrdinalIgnoreCase)
            || invalid.Message.Contains("has no game", StringComparison.OrdinalIgnoreCase)) {
          yield return "Use 'lip setup' to install or change the game (see 'lip setup --help').";
        } else if (invalid.Message.Contains("workspace configuration", StringComparison.OrdinalIgnoreCase)) {
          yield return "Run the command without --workspace to change user configuration.";
        }

        break;
      case LipException { Code: ErrorCodes.PkgInvalidGithubProxy }:
        yield return "Set a valid proxy URL with 'lip config set github_proxy <URL>', or remove"
            + " it with 'lip config delete github_proxy'.";
        break;
      case LipException { Code: ErrorCodes.PkgUnresolved }:
        yield return "Request other versions of the packages named above, install fewer of them"
            + " together, or change the game/loader with 'lip setup'.";
        break;
      case LipException { Code: ErrorCodes.PkgDownloadFailed }:
        yield return "Check your network connection or try clearing the cache with"
            + " 'lip cache clean'.";
        break;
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
    }
  }

  private const string NetworkHint = "lip could not reach the server. Check your network"
      + " connection. If GitHub is slow or blocked where you are, set a GitHub proxy with"
      + " 'lip config set github_proxy <URL>'.";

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

  private static bool IsDiskFull(IOException exception) =>
      OperatingSystem.IsWindows()
          ? (exception.HResult & 0xFFFF) is 0x70 or 0x27
          : exception.HResult == 28;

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
