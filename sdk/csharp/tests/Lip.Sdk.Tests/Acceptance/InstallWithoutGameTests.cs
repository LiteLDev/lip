using Lip.Sdk.Mcmod;

namespace Lip.Sdk.Tests.Acceptance;

/// lip install and the game (prot/lip-install.1.scd, "The game and the loader", as #537
/// defines it): in a workspace without a game, lip install installs only a modpack, whose
/// install is carried out as a setup. A mod, LeviLamina, a package that declares a dependency on
/// the game or on the loader, or any other package fails before anything changes, with a message
/// that names lip setup. A package argument naming the game, minecraft or bds, always fails so.
public sealed class InstallWithoutGameTests : IDisposable {
  private const string PendingSetup =
      "pending #550 and #538: in a workspace without a game lip install installs only a modpack"
      + " (lip-install(1)); on main it sets the game up from server or loader arguments and from"
      + " a declared game, and installs other packages without a game";

  private const string PendingGameArgument =
      "pending #550 and #538: a package argument naming the game always fails, naming lip setup"
      + " (lip-install(1)); on main bds is a package that lip install sets up, and minecraft"
      + " fails as the client game without naming lip setup";

  private readonly RecordingNetwork _net = new();
  private readonly AcceptanceWorkspace _ws = new();

  public InstallWithoutGameTests() =>
      _net.ServeServerBuilds(File.ReadAllText(Conformance.PathOf("server", "bds-versions.json")));

  public void Dispose() => _net.Dispose();

  /// Every file of the workspace with its content, but the lock of the workspace, which any
  /// operation may create (prot/lip-workspace.7.scd, "The .lip directory").
  private SortedDictionary<string, string> Snapshot() => new(
      _ws.Fs.AllFiles
          .Where(f => f.StartsWith(_ws.Root, StringComparison.Ordinal)
              && f != _ws.Path(".lip/lock"))
          .ToDictionary(f => f, f => _ws.Fs.File.ReadAllText(f)),
      StringComparer.Ordinal);

  /// Installs the arguments, as a dry run or not, with the license of the game accepted and
  /// the plan confirmed, so that only the rule of lip install can make it fail; asserts that it
  /// fails, changes nothing, downloads no game and names lip setup.
  private async Task AssertFailsNamingLipSetup(string[] arguments, bool dryRun) {
    SortedDictionary<string, string> before = Snapshot();

    Exception error = await Assert.ThrowsAnyAsync<Exception>(() => _ws.Client.Install(
        arguments,
        dryRun,
        cancellationToken: TestContext.Current.CancellationToken,
        acceptEula: true,
        confirmed: true,
        assumeYes: true));

    Assert.Equal(before, Snapshot());
    Assert.Contains("lip setup", error.Message + "\n" + string.Join("\n", _ws.Messages));
    Assert.DoesNotContain(
        _net.Urls,
        url => url.StartsWith("https://www.minecraft.net/", StringComparison.OrdinalIgnoreCase));
    foreach (string repository in RecordingNetwork.GameRepositories) {
      Assert.False(_net.Contacted(repository), string.Join("\n", _net.Requests));
    }
  }

  /// A package with no dependency, a mod, in a workspace without a game.
  [Theory(Skip = PendingSetup)]
  [InlineData(true)]
  [InlineData(false)]
  public Task Install_Mod_WithoutAGame_Fails(bool dryRun) =>
      AssertFailsNamingLipSetup([_ws.AddPackage("pkg", "example.com/mod", "{}")], dryRun);

  /// A package that declares a dependency on the game or on the loader.
  [Theory(Skip = PendingSetup)]
  [InlineData("""{ "bds": "1.21.0" }""")]
  [InlineData("""{ "github.com/LiteLDev/bds#linux": "1.21.0" }""")]
  [InlineData("""{ "minecraft": "1.21.0" }""")]
  [InlineData("""{ "LeviLamina": "*" }""")]
  [InlineData("""{ "github.com/LiteLDev/LeviLamina": "*", "bds": "1.21.0" }""")]
  public Task Install_PackageDeclaringTheGameOrTheLoader_WithoutAGame_Fails(string deps) =>
      AssertFailsNamingLipSetup([_ws.AddPackage("pkg", "example.com/mod", deps)], dryRun: true);

  /// A package that depends on a package that declares the game: the game is not set up from
  /// what a dependency declares either.
  [Fact(Skip = PendingSetup)]
  public Task Install_PackageInheritingTheGame_WithoutAGame_Fails() {
    _ws.AddPackage("dep", "example.com/dep", """{ "bds": "1.21.0" }""");
    return AssertFailsNamingLipSetup(
        [_ws.AddPackage("pkg", "example.com/mod", """{ "example.com/dep": "*" }"""), "./dep"],
        dryRun: true);
  }

  /// LeviLamina, the loader, by its short name.
  [Fact]
  public Task Install_Loader_WithoutAGame_Fails() =>
      AssertFailsNamingLipSetup(["LeviLamina"], dryRun: true);

  /// LeviLamina by its id at a version, for which main finds the game to set up.
  [Fact(Skip = PendingSetup)]
  public Task Install_LoaderAtAVersion_WithoutAGame_Fails() =>
      AssertFailsNamingLipSetup(["github.com/LiteLDev/LeviLamina@26.60.14"], dryRun: true);

  /// The game named as a package argument, by either name, fails whether or not the workspace
  /// has a game.
  [Theory(Skip = PendingGameArgument)]
  [InlineData("bds@1.21.0", false)]
  [InlineData("github.com/LiteLDev/bds#linux@1.21.0", false)]
  [InlineData("minecraft@1.21.0", false)]
  [InlineData("bds@1.21.0", true)]
  [InlineData("minecraft@1.21.0", true)]
  [InlineData("github.com/LiteLDev/minecraft", true)]
  public Task Install_TheGame_Fails(string argument, bool withGame) {
    if (withGame) {
      _ws.AddGame("1.21.0");
    }

    return AssertFailsNamingLipSetup([argument], dryRun: true);
  }

  /// A modpack whose game the workspace does not have is not refused by the rule: its install
  /// is a setup. Without the builds of the game on the test network the setup itself fails,
  /// but not because the workspace has no game.
  [Fact]
  public async Task Install_Modpack_WithoutAGame_IsASetup() {
    // Arrange
    string pack = _ws.AddPackage(
        "pack", "example.com/pack", """{ "@modpack": "*", "bds": "1.21.0" }""");

    // Act
    Exception? error = await Record.ExceptionAsync(() => _ws.Client.Install(
        [pack],
        dryRun: true,
        cancellationToken: TestContext.Current.CancellationToken,
        acceptEula: true));

    // Assert
    Assert.DoesNotContain("installing a modpack", error?.Message ?? "", StringComparison.Ordinal);
    Assert.True(_net.Asked(RecordingNetwork.ServerBuilds), string.Join("\n", _net.Requests));
  }
}
