using Lip.Cli.Commands;
using Lip.Core.Mcmod;
using Semver;

namespace Lip.Cli.Tests;

/// The setup that the options of lip setup ask for (protocol/lip-setup.md, OPTIONS).
public sealed class SetupCommandTests {
  [Theory]
  // Without --loader, no loader, whatever the build; --no-loader says the same.
  [InlineData(null, null, null, false, null, false, null)]
  [InlineData("1.21.0", null, null, false, "1.21.0", false, null)]
  [InlineData("1.21.0", "linux", null, false, "1.21.0", false, null)]
  [InlineData(null, null, null, true, null, false, null)]
  // A loader only when asked for, with or without a game version.
  [InlineData(null, null, "levilamina", false, null, true, null)]
  [InlineData(null, null, "LeviLamina@1.0.0", false, null, true, "1.0.0")]
  [InlineData("1.21.0", null, "levilamina", false, "1.21.0", true, null)]
  public void Request_HasALoaderOnlyWhenAskedFor(
      string? game, string? build, string? loader, bool noLoader,
      string? expectedGame, bool expectedLoader, string? expectedLoaderVersion) {
    SetupCommand.Settings settings = new() {
      Game = game,
      Build = build,
      Loader = loader,
      NoLoader = noLoader,
    };

    SetupRequest request = settings.Request();

    Assert.Equal(expectedGame, request.Game?.ToString());
    Assert.Equal(build == "linux" ? GameBuild.Linux : GameBuild.Windows, request.Build);
    Assert.Equal(expectedLoader, request.Loader);
    Assert.Equal(expectedLoaderVersion, request.LoaderVersion?.ToString());
  }

  [Theory]
  [InlineData("")]
  [InlineData("v1.21.0")]
  public void Request_WithAGameThatIsNoVersion_IsAUsageError(string game) {
    SetupCommand.Settings settings = new() { Game = game };

    Assert.Throws<FormatException>(settings.Request);
  }
}
