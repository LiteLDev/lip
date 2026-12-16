using System.Text.Json;
using Lip.Sdk.Git;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Json;
using Lip.Sdk.Mcmod;
using Lip.Sdk.PackageFile;

namespace Lip.Sdk.Tests;

/// The error codes and the progress record of the SDK (lip-sdk(3), "Errors", "Progress").
public class ProgressTests {
  [Fact]
  public void Progress_Json_UsesTheNamesOfTheProtocol() {
    Progress progress = new(
        "a", ProgressStage.GitFetch, "github.com/o/p@1.0.0", ProgressUnit.Objects, 3, 0, false,
        "Fetching");

    string json = JsonSerializer.Serialize(progress);

    Assert.Equal(
        """{"id":"a","stage":"git_fetch","package":"github.com/o/p@1.0.0","unit":"objects","""
        + """ "current":3,"total":0,"done":false}""".TrimStart(),
        json);
    Assert.Equal(progress with { Message = "" }, JsonSerializer.Deserialize<Progress>(json));
  }

  [Theory]
  [InlineData(ProgressStage.Task, "\"task\"")]
  [InlineData(ProgressStage.CacheClean, "\"cache_clean\"")]
  public void ProgressStage_Json_IsSnakeCase(ProgressStage stage, string json) {
    Assert.Equal(json, JsonSerializer.Serialize(stage));
  }

  [Theory]
  [InlineData(ProgressUnit.Files, "\"files\"")]
  [InlineData(ProgressUnit.Commands, "\"commands\"")]
  public void ProgressUnit_Json_IsLowercase(ProgressUnit unit, string json) {
    Assert.Equal(json, JsonSerializer.Serialize(unit));
  }

  [Fact]
  public void ErrorCodes_AreTheTableOfTheConformanceFixture() {
    string? path = Conformance("sdk/errors.json");
    if (path is null) {
      return;
    }

    HashSet<string> declared = [
      .. typeof(ErrorCodes).GetFields().Select(f => (string)f.GetRawConstantValue()!),
    ];
    using JsonDocument table = JsonDocument.Parse(File.ReadAllText(path));
    HashSet<string> codes = [
      .. table.RootElement.GetProperty("codes").EnumerateArray()
          .Select(c => c.GetProperty("code").GetString()!),
    ];
    Assert.Equal(codes.Order(), declared.Order());
    Assert.Contains(table.RootElement.GetProperty("fallback").GetString()!, declared);
  }

  // The path of a file of conformance/, or null when this checkout has none.
  private static string? Conformance(string name) {
    for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent) {
      string path = Path.Join(d.FullName, "conformance", name);
      if (File.Exists(path)) {
        return path;
      }
    }

    return null;
  }

  [Theory]
  [InlineData(50, 200, false, 25)]
  [InlineData(5, 0, false, 0)]
  [InlineData(5, 0, true, 100)]
  [InlineData(300, 200, false, 100)]
  public void Percentage_CountsOutOfTotal(long current, long total, bool done, double expected) {
    Progress progress = new("a", ProgressStage.Download, "", ProgressUnit.Bytes, current, total, done);

    Assert.Equal(expected, progress.Percentage);
  }

  [Fact]
  public async Task ReportProgress_ByDefault_ShowsOneBarThroughRunWithProgress() {
    // Arrange
    RecordingUi ui = new();
    IUserInteraction reporter = ui;

    // Act
    await reporter.ReportProgress(Bar(0, false));
    await reporter.ReportProgress(Bar(50, false));
    Task done = reporter.ReportProgress(Bar(100, true));
    await done;

    // Assert
    Assert.Equal(["Downloading x"], ui.Bars);
    Assert.Equal([0, 50, 100], ui.Reports);
    Assert.True(ui.Finished);
  }

  [Fact]
  public async Task ReportProgress_DoneFirst_ShowsNothing() {
    RecordingUi ui = new();

    await ((IUserInteraction)ui).ReportProgress(Bar(100, true));

    Assert.Empty(ui.Bars);
  }

  [Fact]
  public void ErrorCodes_AreThe34CodesOfTheTable() {
    // lip-sdk(3), "Errors": 34 codes, ERR_PKG_OPERATION_FAILED when no other names a failure.
    string[] declared = [
      .. typeof(ErrorCodes).GetFields().Select(f => (string)f.GetRawConstantValue()!),
    ];
    Assert.Equal(34, declared.Distinct().Count());
    Assert.Contains("ERR_PKG_OPERATION_FAILED", declared);
    Assert.DoesNotContain("ERR_CANNOT_ASK", declared);
    Assert.DoesNotContain("ERR_PKG_SERVER_RUNNING", declared);
  }

  [Fact]
  public void Exceptions_CarryTheirCodes() {
    Assert.Equal("ERR_PKG_WORKSPACE_LOCKED", new WorkspaceBusyException("m").Code);
    Assert.Equal("ERR_PKG_OPERATION_FAILED", new ServerRunningException("m").Code);
    Assert.Equal("ERR_PKG_INVALID_STATE", new LockFormatException("m").Code);
    Assert.Equal("ERR_PKG_INVALID_PACKAGE", new PackageFormatException("m").Code);
    Assert.Equal("ERR_PKG_INVALID_PACKAGE", new NewerPackageFormatException("m").Code);
    Assert.Equal("ERR_PKG_INVALID_PACKAGE", new PackageDraftException("m").Code);
    Assert.Equal("ERR_TOML_PARSE", new TomlFormatException("m").Code);
    Assert.Equal("ERR_PKG_UNRESOLVED", new DependencyResolutionException("m").Code);
    Assert.Equal(
        "ERR_PKG_OPERATION_FAILED", new Lip.Sdk.Mcmod.Install.McmodInstallException("m").Code);
    Assert.Equal("ERR_PKG_DOWNLOAD_FAILED", new GitProtocolException("m").Code);
    Assert.Equal("ERR_PKG_DOWNLOAD_FAILED", new ArchiveUnavailableException("m").Code);
    Assert.Equal(
        "ERR_PKG_INVALID_PACKAGE",
        new ArchiveUnavailableException("m", new PackageFormatException("n")).Code);
    Assert.Equal(
        "ERR_PKG_INDEX_UNAVAILABLE", new Lip.Sdk.Catalog.CatalogUnavailableException("m").Code);
    Assert.Equal("ERR_PKG_OPERATION_FAILED", new CannotAskException("m").Code);
    Assert.Equal("ERR_X", new CannotAskException("m", "ERR_X").Code);
    Assert.Equal("ERR_PKG_HOOK_FAILED", new CommandFailedException("m").Code);
    Assert.Equal("ERR_PKG_OPERATION_FAILED", new WorkspaceLayoutException("m").Code);
  }

  private static Progress Bar(long current, bool done) =>
      new("bar", ProgressStage.Download, "", ProgressUnit.Bytes, current, 100, done, "Downloading x");

  private sealed class RecordingUi : IUserInteraction {
    public List<string> Bars { get; } = [];

    public List<double> Reports { get; } = [];

    public bool Finished { get; private set; }

    public Task PrintInfo(string message) => Task.CompletedTask;

    public Task PrintSuccess(string message) => Task.CompletedTask;

    public Task PrintWarning(string message) => Task.CompletedTask;

    public Task PrintError(string message) => Task.CompletedTask;

    public Task<string> Ask(string question) => throw new CannotAskException(question);

    public async Task RunWithProgress(string message, Func<IProgress<double>, Task> action) {
      Bars.Add(message);
      await action(new Recorder(Reports));
      Finished = true;
    }

    private sealed class Recorder(List<double> reports) : IProgress<double> {
      public void Report(double value) => reports.Add(value);
    }
  }
}
