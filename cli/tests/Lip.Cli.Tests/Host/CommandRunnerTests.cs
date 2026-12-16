using Lip.Cli.Host;
using Lip.Sdk.Infrastructure;
using Moq;

namespace Lip.Cli.Tests.Host;

public class CommandRunnerTests {
  // A platform whose hook commands run without Wine wherever the test runs
  // (prot/lip-workspace.7.scd, "Running programs").
  private static readonly string _hostPlatform =
      OperatingSystem.IsWindows() ? "win-x64" : "linux-x64";

  // Runs the command as the SDK does, and checks that it exits with code 0.
  private static async Task Run(CommandRunner runner, string command, string directory) =>
      Assert.Equal(0, await runner.RunAsync(
          directory, command, new Dictionary<string, string>(), output: null,
          TestContext.Current.CancellationToken));

  [Fact]
  public async Task Run_SuccessfulCommand_DoesNotThrow() {
    CommandRunner runner = new(platform: _hostPlatform);

    await Run(runner, "echo hello", Path.GetTempPath());
  }

  [Fact]
  public async Task Run_InWorkingDirectory_RunsThere() {
    CommandRunner runner = new(platform: _hostPlatform);
    string directory = Directory.CreateTempSubdirectory().FullName;

    try {
      await Run(runner, OperatingSystem.IsWindows() ? "echo x> marker" : "echo x > marker", directory);

      Assert.True(File.Exists(Path.Join(directory, "marker")));
    }
    finally {
      Directory.Delete(directory, recursive: true);
    }
  }

  [Fact]
  public async Task Run_QuotedPaths_ReachShellAsWritten() {
    CommandRunner runner = new(platform: _hostPlatform);
    string directory = Directory.CreateTempSubdirectory().FullName;

    try {
      await File.WriteAllTextAsync(Path.Join(directory, "a b.txt"), "content", TestContext.Current.CancellationToken);

      await Run(
          runner,
          OperatingSystem.IsWindows() ? "copy \"a b.txt\" \"c d.txt\"" : "cp \"a b.txt\" \"c d.txt\"",
          directory);

      Assert.Equal("content", await File.ReadAllTextAsync(Path.Join(directory, "c d.txt"), TestContext.Current.CancellationToken));
    }
    finally {
      Directory.Delete(directory, recursive: true);
    }
  }

  [Fact]
  public async Task Run_QuotedArgument_KeepsQuotes() {
    CommandRunner runner = new(platform: _hostPlatform);
    string directory = Directory.CreateTempSubdirectory().FullName;

    try {
      await Run(
          runner,
          OperatingSystem.IsWindows() ? "echo \"hello\"> out.txt" : "echo '\"hello\"' > out.txt",
          directory);

      Assert.Equal("\"hello\"", (await File.ReadAllTextAsync(Path.Join(directory, "out.txt"), TestContext.Current.CancellationToken)).Trim());
    }
    finally {
      Directory.Delete(directory, recursive: true);
    }
  }

  [Fact]
  public async Task Run_CommandStartingAndEndingWithQuotes_KeepsQuotes() {
    CommandRunner runner = new(platform: _hostPlatform);
    string directory = Directory.CreateTempSubdirectory().FullName;

    try {
      await File.WriteAllTextAsync(Path.Join(directory, "a b.txt"), "content", TestContext.Current.CancellationToken);

      string program = OperatingSystem.IsWindows()
          ? Path.Join(Environment.SystemDirectory, "findstr.exe") + "\" \"content"
          : "cat";
      await Run(runner, $"\"{program}\" \"a b.txt\"> \"c d.txt\"", directory);

      Assert.Equal("content", (await File.ReadAllTextAsync(Path.Join(directory, "c d.txt"), TestContext.Current.CancellationToken)).Trim());
    }
    finally {
      Directory.Delete(directory, recursive: true);
    }
  }

  [Fact]
  public async Task Run_WithSystemPreparer_PreparesOnceBeforeTheFirstCommand() {
    // Arrange (prot/lip-workspace.7.scd, "Carrying out an operation", step 5).
    string directory = Directory.CreateTempSubdirectory().FullName;
    List<string> events = [];
    Mock<ISystemPreparer> preparer = new();
    preparer
        .Setup(p => p.Prepare(
            _hostPlatform, directory, true, It.IsAny<CancellationToken>()))
        .Callback(() => events.Add(
            "prepare" + (File.Exists(Path.Join(directory, "marker")) ? " after" : "")))
        .Returns(Task.CompletedTask);
    CommandRunner runner = new(systemPreparer: preparer.Object, platform: _hostPlatform) {
      AcceptRosettaLicense = true,
    };

    try {
      // Act
      await Run(runner, OperatingSystem.IsWindows() ? "echo x> marker" : "echo x > marker", directory);
      await Run(runner, "echo again", directory);

      // Assert
      Assert.Equal(["prepare"], events);
      preparer.Verify(
          p => p.Prepare(_hostPlatform, directory, true, It.IsAny<CancellationToken>()),
          Times.Once);
    }
    finally {
      Directory.Delete(directory, recursive: true);
    }
  }

  [Fact]
  public async Task Run_PreparingFails_RunsNoCommandAndTriesAgainNextTime() {
    // Arrange
    string directory = Directory.CreateTempSubdirectory().FullName;
    Mock<ISystemPreparer> preparer = new();
    preparer
        .SetupSequence(p => p.Prepare(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(),
            It.IsAny<CancellationToken>()))
        .ThrowsAsync(new InvalidOperationException("no Wine"))
        .Returns(Task.CompletedTask);
    CommandRunner runner = new(systemPreparer: preparer.Object, platform: _hostPlatform);
    string command = OperatingSystem.IsWindows() ? "echo x> marker" : "echo x > marker";

    try {
      // Act
      InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(
          () => Run(runner, command, directory));
      bool ranFirst = File.Exists(Path.Join(directory, "marker"));
      await Run(runner, command, directory);

      // Assert
      Assert.Equal("no Wine", error.Message);
      Assert.False(ranFirst);
      Assert.True(File.Exists(Path.Join(directory, "marker")));
    }
    finally {
      Directory.Delete(directory, recursive: true);
    }
  }
}
