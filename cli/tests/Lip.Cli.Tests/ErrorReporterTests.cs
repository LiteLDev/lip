using System.Net;
using System.Security.Authentication;
using Lip.Sdk;

namespace Lip.Cli.Tests;

/// What lip tells the user to do about a failure (protocol/lip.1.scd, EXIT STATUS).
public class ErrorReporterTests {
  [Fact]
  public void Hints_PkgUnresolved_SuggestsOtherVersions() {
    // Act
    IReadOnlyList<string> hints = ErrorReporter.Hints(
        new LipException(ErrorCodes.PkgUnresolved, "Cannot resolve dependencies."));

    // Assert
    Assert.Contains(
        "Request other versions of the packages named above, install fewer of them together,"
        + " or change the game/loader with 'lip setup'.",
        hints);
  }

  [Fact]
  public void Hints_PkgGameVersionUnsupported_SuggestsLipSetup() {
    // Act
    IReadOnlyList<string> hints = ErrorReporter.Hints(
        new LipException(ErrorCodes.PkgGameVersionUnsupported, "Unsupported game version."));

    // Assert
    Assert.Contains(
        "Set up or change the server game version with 'lip setup --game <version>'"
        + " (see 'lip setup --help').",
        hints);
  }

  [Fact]
  public void Hints_CertificateNotVerified_SaysSoInsteadOfTheNetwork() {
    // Arrange: as without CA certificates, in a minimal Docker image.
    HttpRequestException tls = new(
        "The SSL connection could not be established, see inner exception.",
        new AuthenticationException(
            "The remote certificate is invalid because of errors in the certificate chain:"
            + " PartialChain"));

    // Act
    IReadOnlyList<string> hints = ErrorReporter.Hints(
        new LipException(ErrorCodes.PkgDownloadFailed, "Could not download.", tls));

    // Assert
    Assert.Contains(hints, h => h.StartsWith(
        "lip could not verify the certificate of the server.", StringComparison.Ordinal));
    Assert.Equal(
        OperatingSystem.IsLinux(),
        hints.Any(h => h.Contains("ca-certificates", StringComparison.Ordinal)));
  }

  [Fact]
  public void Hints_RepositoryNotFound_SuggestsCheckingTheName() {
    // Arrange
    HttpRequestException notFound = new("404", null, HttpStatusCode.NotFound);

    // Act
    IReadOnlyList<string> hints = ErrorReporter.Hints(
        new LipException(ErrorCodes.PkgDownloadFailed, "Could not download.", notFound));

    // Assert
    Assert.Contains(hints, h => h.Contains("Check the package name", StringComparison.Ordinal));
  }

  /// A failure report holds the journal of the workspace, which says what an operation was
  /// doing, and names the other entries of .lip without their content: the protocol defines
  /// no file there whose name starts with "workspace." (protocol/lip-workspace.7.scd, "The .lip
  /// directory").
  [Fact]
  public void Describe_TheReport_HoldsTheJournal_AndNoOtherFileOfTheLipDirectory() {
    // Arrange
    string workspace = Directory.CreateTempSubdirectory("lip-report-test-").FullName;
    try {
      Directory.CreateDirectory(Path.Join(workspace, ".lip"));
      File.WriteAllText(Path.Join(workspace, ".lip", "journal"), "JOURNAL-MARK");
      File.WriteAllText(Path.Join(workspace, ".lip", "workspace.json"), "LEFTOVER-MARK");
      File.WriteAllText(Path.Join(workspace, ".lip", "state.json"), "STATE-MARK");

      // Act
      Failure failure = ErrorReporter.Describe(
          new InvalidOperationException("It broke."), ["install", "x"], cancelled: false,
          workspace);

      // Assert
      string report = File.ReadAllText(Path.Join(workspace, failure.ReportPath));
      Assert.Contains("--- journal ---", report);
      Assert.Contains("JOURNAL-MARK", report);
      Assert.Contains("workspace.json (13 bytes)", report);
      Assert.DoesNotContain("--- workspace.json ---", report);
      Assert.DoesNotContain("LEFTOVER-MARK", report);
      Assert.DoesNotContain("STATE-MARK", report);
    }
    finally {
      Directory.Delete(workspace, recursive: true);
    }
  }

  /// A failure is described the same way whoever writes its report: the message of the
  /// failure, then those of its causes, the hints, and the path that the writer gives. A
  /// command that the user cancelled has no report.
  [Fact]
  public void Describe_WithAWriterOfTheReport_SummarizesTheCauses_AndWritesNothingItself() {
    // Arrange
    InvalidOperationException failure = new(
        "Cannot migrate tooth.json.",
        new FormatException("The version is missing.", new IOException("Disk error.")));
    List<(string Summary, IReadOnlyList<string> Hints)> written = [];

    // Act
    Failure described = ErrorReporter.Describe(failure, cancelled: false, (summary, hints) => {
      written.Add((summary, hints));
      return "report.log";
    });
    Failure cancelled = ErrorReporter.Describe(
        new OperationCanceledException(), cancelled: true, (_, _) => {
          written.Add(("", []));
          return "never.log";
        });

    // Assert
    Assert.Equal(
        "Cannot migrate tooth.json.\n  caused by: The version is missing."
            + "\n  caused by: Disk error.",
        described.Summary);
    Assert.Equal(
        ("report.log", null, false),
        (described.ReportPath, described.ReportError, described.Cancelled));
    (string summary, IReadOnlyList<string> hints) = Assert.Single(written);
    Assert.Equal((described.Summary, described.Hints), (summary, hints));
    Assert.True(cancelled.Cancelled);
    Assert.Null(cancelled.ReportPath);
  }

  /// The interface reports the failure of a command below the workspace that is selected in
  /// it, not below the directory that lip was started in.
  [Fact]
  public void Describe_WithAWorkspace_WritesTheReportBelowIt() {
    // Arrange
    string workspace = Directory.CreateTempSubdirectory("lip-report-test-").FullName;
    try {
      // Act
      Failure failure = ErrorReporter.Describe(
          new InvalidOperationException("It broke."), ["(interface)", "Install"],
          cancelled: false, workspace);

      // Assert
      Assert.Contains("It broke.", failure.Summary);
      Assert.Null(failure.ReportError);
      Assert.StartsWith(Path.Join(".lip", "logs") + Path.DirectorySeparatorChar, failure.ReportPath);
      string report = File.ReadAllText(Path.Join(workspace, failure.ReportPath));
      Assert.Contains("Install", report);
      Assert.Contains(workspace, report);
      Assert.False(Directory.Exists(Path.Join(Environment.CurrentDirectory, ".lip", "logs"))
          && Directory.GetFiles(Path.Join(Environment.CurrentDirectory, ".lip", "logs"))
              .Any(f => Path.GetFileName(f) == Path.GetFileName(failure.ReportPath)));
    }
    finally {
      Directory.Delete(workspace, recursive: true);
    }
  }
}
