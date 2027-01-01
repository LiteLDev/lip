using Lip.Cli.Host;
using Lip.Sdk.Internal.Infrastructure;
using Spectre.Console;

namespace Lip.Cli.Tests;

/// Progress bars of downloads that run at once share one display.
public class ConsoleUserInteractionTests {
  private static ConsoleUserInteraction Create(StringWriter output) => new(
      AnsiConsole.Create(new AnsiConsoleSettings {
        Ansi = AnsiSupport.Yes,
        Interactive = InteractionSupport.Yes,
        Out = new AnsiConsoleOutput(output),
        // Without the enrichers, which make the console of a CI system not interactive.
        Enrichment = new ProfileEnrichment { UseDefaultEnrichers = false },
      }),
      Invocation.Process);

  [Fact]
  public async Task RunWithProgress_AtOnce_RunsEveryActionInOneDisplay() {
    // Arrange
    StringWriter output = new();
    ConsoleUserInteraction ui = Create(output);
    TaskCompletionSource bothStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    int started = 0;

    async Task Action(IProgress<double> progress) {
      if (Interlocked.Increment(ref started) == 2) {
        bothStarted.SetResult();
      }

      await bothStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
      progress.Report(100);
    }

    // Act
    await Task.WhenAll(
        ui.RunWithProgress("Downloading a", Action),
        ui.RunWithProgress("Downloading b", Action));
    await ui.RunWithProgress("Downloading c", progress => {
      progress.Report(100);
      return Task.CompletedTask;
    });

    // Assert
    Assert.Equal(2, started);
    Assert.Contains("Downloading a", output.ToString());
    Assert.Contains("Downloading b", output.ToString());
    Assert.Contains("Downloading c", output.ToString());
  }
}
