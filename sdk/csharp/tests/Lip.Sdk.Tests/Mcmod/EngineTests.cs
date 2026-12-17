using System.Text.Json;
using Lip.Sdk.Mcmod;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Sources;
using Semver;

using GameVersion = Lip.Sdk.Versions.GameVersion;
using PlannedAction = Lip.Sdk.Engine.PlannedActions;
using PlannedPackage = Lip.Sdk.Engine.PlannedPackage;

namespace Lip.Sdk.Tests.Mcmod;

/// The engine of the unified design: the kinds of the keys of "deps", the game as a virtual
/// dependency that the host installs (Lip.Sdk.Host.IGameProvider) once it lets the operation
/// (Lip.Sdk.Host.IConfirmer) and never removes, the repositories of LiteLDev read like any other,
/// and the operations beside install, uninstall, update and list.
public class EngineTests {
  private const string LeviLamina = "github.com/LiteLDev/LeviLamina";
  private const string Pack = "example.com/pack";
  private static readonly OperationOptions _accept = new(AcceptEula: true);

  #region Dependency kinds

  private static PackageEntry ParseDeps(string deps) {
    using JsonDocument file = JsonDocument.Parse($$"""
        { "format": 4, "id": "example.com/a", "version": "1.0.0", "variants": { "": [
          { "side": "server", "platform": "win-x64", "deps": { {{deps}} } } ] } }
        """);
    return Assert.Single(PackageFileParser.Parse(file.RootElement).Variants[""]);
  }

  [Theory]
  [InlineData("minecraft#macos")]
  [InlineData("github.com/LiteLDev/minecraft#server")]
  [InlineData("bds#macos")]
  public void Parse_GameWithAVariantThatIsNoBuildHint_IsInvalid(string key) {
    Assert.Throws<PackageFormatException>(() => ParseDeps($$""" "{{key}}": "*" """));
  }

  [Theory]
  [InlineData("minecraft#linux", "linux")]
  [InlineData("github.com/LiteLDev/minecraft#windows", "windows")]
  [InlineData("bds#linux", "linux")]
  [InlineData("minecraft", "")]
  public void Parse_GameWithABuildHint_IsTheGameOfThatBuildHint(string key, string hint) {
    PackageDependency game = Assert.Single(ParseDeps($$""" "{{key}}": "1.21.130" """).Dependencies);

    Assert.True(VirtualGame.Is(game.Source));
    Assert.Equal(hint, VirtualGame.BuildHint(game.Source));
  }

  [Fact]
  public void Parse_FakeDependencies_LibraryIsAMarkerAndUnknownOnesAreIgnored() {
    PackageEntry entry = ParseDeps(
        """ "@library": "*", "@future": { "any": "value" }, "@later": "1.0.0", "a": "*" """);

    Assert.False(entry.Modpack);
    Assert.Equal(["github.com/LiteLDev/a"], entry.Dependencies.Select(d => d.Source.Target));
  }

  [Theory]
  [InlineData("@library")]
  [InlineData("@modpack")]
  public void Parse_DefinedFakeDependencyWithAnotherValue_IsInvalid(string key) {
    Assert.Throws<PackageFormatException>(() => ParseDeps($$""" "{{key}}": "1" """));
  }

  [Theory]
  [InlineData("1.21.50.07", "1.21.50", "1.21.50-patch.7")]
  [InlineData("v1.21.132.3", "1.21.132", "1.21.132-patch.3")]
  [InlineData("1.21.13001.0", "1.21.130", "1.21.130-patch.1")]
  [InlineData("1.21.13001", "1.21.130", "1.21.130-patch.1")]
  [InlineData("V1.2.3", "1.2.3", null)]
  public void GameVersions_OfABuild_AreItsReleaseAndItsPatch(
      string build, string release, string? patch) {
    (Semver.SemVersion Release, Semver.SemVersion? Patch)? versions = VirtualGame.GameVersions(build);

    Assert.NotNull(versions);
    Assert.Equal(release, versions.Value.Release.ToString());
    Assert.Equal(patch, versions.Value.Patch?.ToString());
  }

  #endregion

  #region The game

  /// A workspace whose server has the game 1.21.130, with LeviLamina 2.0.0 for it and a pack
  /// that depends on the game by depKey and on LeviLamina, which lip install sets up
  /// (prot/lip-install.1.scd, "Setting up").
  private static WorkspaceHarness GameWorkspace(string depKey, bool withLoader = true) {
    WorkspaceHarness ws = new(hostGame: false) {
      ServerBuilds = """{ "server/win-x64": ["1.21.130.4"], "server/linux-x64": ["1.21.130.4"] }""",
    };
    foreach (string directory in (string[])["bin-win", "bin-linux"]) {
      ws.AddDownload(
          $"https://www.minecraft.net/bedrockdedicatedserver/{directory}/bedrock-server-1.21.130.4.zip",
          WorkspaceHarness.Zip(new() { ["bedrock_server.exe"] = "server" }));
    }

    ws.AddTag(LeviLamina, "2.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(LeviLamina, "2.0.0",
          """ "deps": { "github.com/LiteLDev/bds": "1.21.130", "@library": "*" }, """
          + WorkspaceHarness.SelfAsset("loader.exe", "bedrock_server_mod.exe")),
      ["loader.exe"] = "LeviLamina 2.0.0",
    });
    string loader = withLoader ? """, "LeviLamina": "*" """ : "";
    ws.AddTag(Pack, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(Pack, "1.0.0",
          $$""" "deps": { "@modpack": "*", "{{depKey}}": "1.21.130"{{loader}} }, """
          + WorkspaceHarness.SelfAsset("pack.txt", "pack.txt")),
      ["pack.txt"] = "pack",
    });
    return ws;
  }

  [Theory]
  [InlineData("minecraft")]
  [InlineData("github.com/LiteLDev/minecraft")]
  [InlineData("bds")]
  public async Task Install_DryRun_AsksTheHostWhichGameAndPlansItWithoutInstallingIt(string depKey) {
    // Arrange
    WorkspaceHarness ws = GameWorkspace(depKey);

    // Act
    await ws.Service.Install([Pack], new OperationOptions(DryRun: true));

    // Assert: the host was asked which game the workspace has, and installs nothing; the plan
    // names the game and LeviLamina, whose versions are its version tags; no repository of the
    // game is read.
    Assert.True(ws.Games.Queries > 0);
    Assert.Empty(ws.Games.Calls);
    Assert.Empty(ws.Confirmer.Asked);
    Assert.Contains(ws.Infos,
        i => i.StartsWith($"Dry run: would install the game {VirtualGame.Id} 1.21.130"));
    Assert.Contains(ws.Infos, i => i.StartsWith("Dry run: would install LeviLamina 2.0.0"));
    Assert.Contains(ws.Git.ListedRefs, r => r.Contains("/LiteLDev/LeviLamina", StringComparison.Ordinal));
    Assert.DoesNotContain(ws.Git.ListedRefs, r => r.Contains("/minecraft", StringComparison.Ordinal)
        || r.Contains("/bds", StringComparison.Ordinal));
    Assert.False(ws.Fs.File.Exists(ws.LockPath));
  }

  [Fact]
  public async Task Plan_LegacyLinuxGame_IsThePlanOfTheCanonicalLinuxGame() {
    // Arrange
    WorkspaceHarness legacy = GameWorkspace("bds#linux", withLoader: false);
    WorkspaceHarness canonical = GameWorkspace("minecraft#linux", withLoader: false);

    // Act
    IReadOnlyList<PlannedPackage> legacyPlan = await legacy.Service.Plan(false, [Pack], _accept);
    IReadOnlyList<PlannedPackage> canonicalPlan =
        await canonical.Service.Plan(false, [Pack], _accept);

    // Assert
    static IEnumerable<(string, string, string)> Of(IReadOnlyList<PlannedPackage> plan) =>
        plan.Select(p => (p.Identity, p.Version, p.Game?.BuildHint ?? "")).OrderBy(p => p.Identity, StringComparer.Ordinal);
    Assert.Equal(Of(canonicalPlan), Of(legacyPlan));
    Assert.Contains((VirtualGame.Id, "1.21.130", VirtualGame.LinuxBuild), Of(legacyPlan));
  }

  [Theory]
  [InlineData("minecraft", "windows")]
  // What lip pkg migrate writes for github.com/LiteLDev/bds (prot/lip-package.7.scd,
  // "Dependency kinds"): the Windows server on the side server.
  [InlineData("github.com/LiteLDev/minecraft", "windows")]
  [InlineData("minecraft#windows", "windows")]
  [InlineData("minecraft#linux", "linux")]
  [InlineData("bds#linux", "linux")]
  public async Task Install_GameDependency_TheHostInstallsItOnceLetAndTheStateFileRecordsIt(
      string depKey, string hint) {
    // Arrange: LeviLamina is for the Windows server, so the package of the Linux server depends
    // on the game alone.
    WorkspaceHarness ws = GameWorkspace(depKey, withLoader: hint == VirtualGame.WindowsBuild);

    // Act
    await ws.Service.Install([Pack], _accept);

    // Assert: the host was asked once, with the build hint, after the user let it; the state
    // file records the build of the builds list as its "game", not as a package.
    Assert.Equal(["none -> 1.21.130.4"], ws.Confirmer.Asked);
    Assert.Equal([$"install 1.21.130.4 {hint}"], ws.Games.Calls);
    using JsonDocument state = JsonDocument.Parse(ws.Fs.File.ReadAllText(ws.LockPath));
    JsonElement game = state.RootElement.GetProperty("game");
    Assert.Equal("1.21.130.4", game.GetProperty("build").GetString());
    Assert.Equal(hint, game.GetProperty("build_hint").GetString());
    Assert.False(game.TryGetProperty("explicit", out _));
    Assert.DoesNotContain(state.RootElement.GetProperty("packages").EnumerateArray(),
        p => VirtualGame.Is(p.GetProperty("manifest").GetProperty("id").GetString()!));
    Assert.True(ws.Exists("pack.txt"));
  }

  [Fact]
  public async Task Install_TheUserDoesNotLetTheGameBeInstalled_FailsWithItsCodeAndChangesNothing() {
    // Arrange
    WorkspaceHarness ws = GameWorkspace("minecraft");
    ws.Confirmer.Answer = false;

    // Act
    GameVersionUnsupportedException ex = await Assert.ThrowsAsync<GameVersionUnsupportedException>(
        () => ws.Service.Install([Pack], _accept));

    // Assert
    Assert.Equal("ERR_PKG_GAME_VERSION_UNSUPPORTED", ex.Code);
    Assert.Equal(["none -> 1.21.130.4"], ws.Confirmer.Asked);
    Assert.Empty(ws.Games.Calls);
    Assert.False(ws.Exists("pack.txt"));
    Assert.False(ws.Fs.File.Exists(ws.LockPath));
  }

  [Fact]
  public async Task Install_GameOfAnotherBuild_ReplacesTheGameOfTheWorkspace() {
    // Arrange: the Linux server 1.21.0, and a package that needs the game by its canonical id,
    // which on the side server is the Windows server.
    WorkspaceHarness ws = new(hostGame: false) {
      ServerBuilds = """
          { "server/win-x64": ["1.21.130.4", "1.21.0.1"],
            "server/linux-x64": ["1.21.130.4", "1.21.0.1"] }
          """,
    };
    foreach (string build in (string[])["bin-win/bedrock-server-1.21.0.1",
        "bin-linux/bedrock-server-1.21.0.1"]) {
      ws.AddDownload($"https://www.minecraft.net/bedrockdedicatedserver/{build}.zip",
          WorkspaceHarness.Zip(new() { ["bedrock_server"] = "server" }));
    }

    ws.AddTag("example.com/needs", "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml("example.com/needs", "1.0.0",
          """ "deps": { "minecraft#linux": "1.21.0" }, """
          + WorkspaceHarness.SelfAsset("needs.txt", "needs.txt")),
      ["needs.txt"] = "needs",
    });
    SemVersion game = SemVersion.Parse("1.21.0");
    await ws.Service.Setup(new SetupRequest(game, GameBuild.Linux, Loader: false), _accept);

    // Act
    await ws.Service.Install(["example.com/needs"], _accept);
    await ws.Service.Setup(new SetupRequest(game, GameBuild.Windows, Loader: false), _accept);

    // Assert: the Linux server satisfies the package; the Windows server of the same version
    // then replaces it.
    Assert.True(ws.Exists("needs.txt"));
    Assert.Equal(["install 1.21.0.1 linux", "install 1.21.0.1 windows"], ws.Games.Calls);
    Assert.Equal(["none -> 1.21.0.1", "1.21.0.1 -> 1.21.0.1"], ws.Confirmer.Asked);
    Assert.Equal(new LockedGame { Build = "1.21.0.1", BuildHint = VirtualGame.WindowsBuild },
        (await ws.Lock()).Game);
  }

  [Fact]
  public async Task Install_AnotherPatchOfTheReleaseInstalled_ReplacesTheGame() {
    // Arrange: the build 1.21.0.3 is installed.
    WorkspaceHarness ws = new(hostGame: false) {
      ServerBuilds = """{ "server/win-x64": ["1.21.0.5", "1.21.0.3"] }""",
    };
    ws.AddDownload(
        "https://www.minecraft.net/bedrockdedicatedserver/bin-win/bedrock-server-1.21.0.5.zip",
        WorkspaceHarness.Zip(new() { ["bedrock_server.exe"] = "server" }));
    ws.AddFile(".lip/state.json", $$"""
        { "format": 4, "side": "server", "platform": "{{WorkspaceHarness.Platform}}",
          "game": { "build": "1.21.0.3", "build_hint": "windows" }, "packages": [] }
        """);

    // Act
    await ws.Service.Setup(
        new SetupRequest(SemVersion.Parse("1.21.0-patch.5"), GameBuild.Windows, Loader: false),
        _accept);

    // Assert
    Assert.Equal(["install 1.21.0.5 windows"], ws.Games.Calls);
    Assert.Equal(new LockedGame { Build = "1.21.0.5", BuildHint = VirtualGame.WindowsBuild },
        (await ws.Lock()).Game);
  }

  [Fact]
  public async Task Install_HostFailsToInstallTheGame_ChangesNoPackage() {
    // Arrange
    WorkspaceHarness ws = GameWorkspace("minecraft");
    ws.Games.InstallFailure = new IOException("The disk is full.");

    // Act / Assert
    await Assert.ThrowsAsync<IOException>(() => ws.Service.Install([Pack], _accept));
    Assert.False(ws.Exists("pack.txt"));
    Assert.False(ws.Fs.File.Exists(ws.LockPath));
  }

  [Fact]
  public async Task Uninstall_EveryPackage_KeepsTheGameItsFilesAndItsRecord() {
    // Arrange
    WorkspaceHarness ws = GameWorkspace("minecraft");
    await ws.Service.Install([Pack], _accept);
    ws.Games.Calls.Clear();

    // Act
    await ws.Service.Uninstall([Pack], _accept);

    // Assert: the game stays, as does LeviLamina, the loader of the server.
    Assert.Empty(ws.Games.Calls);
    Assert.False(ws.Exists("pack.txt"));
    Assert.True(ws.Exists("bedrock_server.exe"));
    LockFile lockFile = await ws.Lock();
    Assert.Equal(new LockedGame { Build = "1.21.130.4", BuildHint = VirtualGame.WindowsBuild },
        lockFile.Game);
    using JsonDocument state = JsonDocument.Parse(ws.Fs.File.ReadAllText(ws.LockPath));
    Assert.DoesNotContain(state.RootElement.GetProperty("packages").EnumerateArray(),
        p => p.GetProperty("manifest").GetProperty("id").GetString() is Pack or VirtualGame.Id);
    Assert.Equal("1.21.130.4",
        state.RootElement.GetProperty("game").GetProperty("build").GetString());
  }

  [Theory]
  [InlineData("github.com/LiteLDev/minecraft")]
  [InlineData("github.com/LiteLDev/bds")]
  public async Task Uninstall_TheGame_FailsAndChangesNothing(string argument) {
    // Arrange
    WorkspaceHarness ws = GameWorkspace("minecraft");
    await ws.Service.Install([Pack], _accept);
    ws.Games.Calls.Clear();
    string before = ws.Fs.File.ReadAllText(ws.LockPath);

    // Act / Assert
    await Assert.ThrowsAsync<LipException>(
        () => ws.Service.Uninstall([argument], _accept));
    Assert.Empty(ws.Games.Calls);
    Assert.Equal(before, ws.Fs.File.ReadAllText(ws.LockPath));
  }

  [Fact]
  public async Task List_GameTheHostReports_IsTheGameOfTheWorkspace() {
    // Arrange: the state file records 1.21.0, the host has 1.21.130.
    WorkspaceHarness ws = new(withGame: true, hostGame: false);
    await ws.Games.InstallAsync(ws.Root, VirtualGame.Describe("1.21.130", "")!, "", Lip.Sdk.Host.HostEnvironment.NullReporter, TestContext.Current.CancellationToken);

    // Act
    IReadOnlyList<InstalledPackage> packages = await ws.List();

    // Assert
    InstalledPackage game = Assert.Single(packages);
    Assert.Equal((VirtualGame.Id, "1.21.130"), (game.Identity, game.Version));
  }

  [Fact]
  public async Task LockStore_LegacyGamePackage_IsReadAsTheGameAndWrittenAsIt() {
    // Arrange: the package of github.com/LiteLDev/bds that an earlier lip recorded.
    WorkspaceHarness ws = new(withGame: true, hostGame: false);

    // Act
    LockFile read = await ws.Lock();
    LockFile written = LockStore.ToFile(read);

    // Assert
    LockedPackage game = Assert.Single(read.Packages);
    Assert.Equal((VirtualGame.Id, "", WorkspaceHarness.GameVersion),
        (game.Id, game.Variant, game.Version));
    Assert.Empty(game.Files);
    Assert.Empty(written.Packages);
    Assert.Equal(
        new LockedGame { Build = WorkspaceHarness.GameVersion, BuildHint = VirtualGame.WindowsBuild },
        written.Game);
    Assert.Equal(
        read.Packages.Select(p => (p.Id, p.Version, p.Ref, p.Explicit)),
        LockStore.FromFile(written).Packages.Select(p => (p.Id, p.Version, p.Ref, p.Explicit)));
  }

  [Fact]
  public async Task LockStore_GameRecord_IsReadAsThePatchOfItsBuildAndKeptAsItIs() {
    // Arrange
    WorkspaceHarness ws = new(hostGame: false);
    ws.AddFile(".lip/state.json", $$"""
        { "format": 4, "side": "server", "platform": "{{WorkspaceHarness.Platform}}",
          "game": { "build": "v1.21.13203", "build_hint": "linux" }, "packages": [] }
        """);

    // Act
    LockFile read = await ws.Lock();

    // Assert
    LockedPackage game = Assert.Single(read.Packages);
    Assert.Equal(("1.21.132", $"{VirtualGame.Id}#linux"), (game.Version, game.Ref));
    Assert.Equal(new LockedGame { Build = "v1.21.13203", BuildHint = "linux" },
        LockStore.ToFile(read).Game);
  }

  [Theory]
  [InlineData("""{ "build": "1.21", "build_hint": "windows" }""")]
  [InlineData("""{ "build": "1.21.130", "build_hint": "macos" }""")]
  [InlineData("""{ "build_hint": "windows" }""")]
  public async Task LockStore_InvalidGameRecord_IsAnInvalidStateFile(string game) {
    // Arrange
    WorkspaceHarness ws = new(hostGame: false);
    ws.AddFile(".lip/state.json", $$"""
        { "format": 4, "side": "server", "platform": "{{WorkspaceHarness.Platform}}",
          "game": {{game}}, "packages": [] }
        """);

    // Act / Assert
    await Assert.ThrowsAsync<LockFormatException>(() => ws.Lock());
  }

  #endregion

  #region Version lists

  [Fact]
  public async Task PackageVersions_LiteLDev_AreItsVersionTags() {
    // Arrange
    WorkspaceHarness ws = new(hostGame: false);
    ws.Git.AddTag(LeviLamina, "v1.0.0", new() { ["x"] = "x" });
    ws.Git.AddTag(LeviLamina, "v1.2.0", new() { ["x"] = "x" });

    // Act
    IReadOnlyList<Semver.SemVersion> versions = await ws.Service.PackageVersions(LeviLamina);

    // Assert
    Assert.Equal(["1.2.0", "1.0.0"], versions.Select(v => v.ToString()).OrderDescending());
    Assert.Contains(ws.Git.ListedRefs, r => r.Contains("/LiteLDev/LeviLamina", StringComparison.Ordinal));
  }

  #endregion

  #region Operations

  [Fact]
  public async Task Plan_Install_IsWhatTheInstallWouldDo_GameFirst_WithoutChanges() {
    // Arrange
    WorkspaceHarness ws = GameWorkspace("minecraft");

    // Act
    IReadOnlyList<PlannedPackage> plan = await ws.Service.Plan(false, [Pack], _accept);

    // Assert
    Assert.Equal(VirtualGame.Id, plan[0].Identity);
    Assert.Equal(PlannedAction.Install, plan[0].Action);
    Assert.Equal(new GameVersion("1.21.130.4", "1.21.130", "1.21.130-patch.4", "windows"), plan[0].Game);
    Assert.Equal(
        [(Pack, "1.0.0", PlannedAction.Install), (LeviLamina, "2.0.0", PlannedAction.Install),
          (VirtualGame.Id, "1.21.130", PlannedAction.Install)],
        plan.Select(p => (p.Identity, p.Version, p.Action)).OrderBy(p => p.Identity, StringComparer.Ordinal));
    Assert.All(plan.Skip(1), p => Assert.Null(p.Game));
    Assert.Empty(ws.Games.Calls);
    Assert.False(ws.Fs.File.Exists(ws.LockPath));
  }

  [Fact]
  public async Task Install_NoDependencies_InstallsThePackageAlone() {
    // Arrange: the workspace has the game, but not LeviLamina.
    WorkspaceHarness ws = GameWorkspace("minecraft");
    await ws.Games.InstallAsync(ws.Root, VirtualGame.Describe("1.21.130", "windows")!, "windows", Lip.Sdk.Host.HostEnvironment.NullReporter, TestContext.Current.CancellationToken);

    // Act
    await ws.Service.Install([Pack], _accept with { NoDependencies = true });

    // Assert
    Assert.True(ws.Exists("pack.txt"));
    Assert.False(ws.Exists("bedrock_server_mod.exe"));
    Assert.DoesNotContain(await ws.List(), p => p.Identity == LeviLamina);
    Assert.NotEmpty(ws.Warnings);
  }

  [Fact]
  public async Task HasJournalAndRecover_WithoutInterruptedOperation_AreFalse() {
    // Arrange
    WorkspaceHarness ws = new(hostGame: false);

    // Act / Assert
    Assert.False(ws.Service.HasJournal());
    Assert.False(await ws.Service.Recover(TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task ImportModFolderThenRelease_CopiesTheFolderAndOwnsNothing() {
    // Arrange
    WorkspaceHarness ws = new(withGame: true, hostGame: false);
    string source = ws.Fs.Path.Join(ws.Root, "..", "incoming");
    ws.Fs.AddFile(ws.Fs.Path.Join(source, "manifest.json"), new("{}"));
    ws.Fs.AddFile(ws.Fs.Path.Join(source, "Mine.dll"), new("dll"));

    // Act
    bool imported = await ws.Service.ImportModFolder(
        "Mine", source, _ => true, TestContext.Current.CancellationToken);
    bool released = await ws.Service.ReleaseModFolder(
        "Mine", TestContext.Current.CancellationToken);

    // Assert
    Assert.True(imported);
    Assert.True(released);
    Assert.Equal("dll", ws.Fs.File.ReadAllText(ws.Path("mods/Mine/Mine.dll")));
    Assert.False(await ws.Service.ImportModFolder(
        "../x", source, _ => true, TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task ReleaseModFolder_OfAnImportedLocalMod_DropsItsRecordAndArchive() {
    // Arrange (prot/lip-sdk.3.scd, "Mod folders")
    WorkspaceHarness ws = new(withGame: true, hostGame: false);
    string source = ws.Fs.Path.Join(ws.Root, "..", "incoming");
    ws.Fs.AddFile(ws.Fs.Path.Join(source, "manifest.json"),
        new("""{ "name": "Mine", "version": "1.0.0" }"""));
    ws.Fs.AddFile(ws.Fs.Path.Join(source, "Mine.dll"), new("dll"));
    string identity = await ws.Service.ImportLocalMod(source, _accept);

    // Act
    bool released = await ws.Service.ReleaseModFolder(
        "Mine", TestContext.Current.CancellationToken);

    // Assert: the files stay, owned by no package; the archive is no longer recorded.
    Assert.True(released);
    Assert.DoesNotContain(await ws.List(), p => p.Identity == identity);
    Assert.Equal("dll", ws.Fs.File.ReadAllText(ws.Path("mods/Mine/Mine.dll")));
    Assert.False(ws.Fs.Directory.Exists(ws.Path(".lip/local")));
  }

  [Theory]
  [InlineData("client", WorkspaceHarness.Platform)]
  [InlineData("server", "linux-arm64")]
  public async Task ModFolder_StateFileOfAnotherSideOrPlatform_IsFalseAndChangesNothing(
      string side, string platform) {
    // Arrange (prot/lip-sdk.3.scd, "Mod folders")
    WorkspaceHarness ws = new(hostGame: false);
    ws.AddFile(".lip/state.json",
        $$"""{ "format": 4, "side": "{{side}}", "platform": "{{platform}}", "packages": [] }""");
    string source = ws.Fs.Path.Join(ws.Root, "..", "incoming");
    ws.Fs.AddFile(ws.Fs.Path.Join(source, "Mine.dll"), new("dll"));

    // Act
    bool imported = await ws.Service.ImportModFolder(
        "Mine", source, _ => true, TestContext.Current.CancellationToken);
    bool released = await ws.Service.ReleaseModFolder(
        "Mine", TestContext.Current.CancellationToken);

    // Assert
    Assert.False(imported);
    Assert.False(released);
    Assert.False(ws.Exists("mods/Mine/Mine.dll"));
  }

  [Fact]
  public async Task ImportLocalModThenRelease_InstallsAndUninstallsItsContentPackage() {
    // Arrange (prot/lip-workspace.7.scd, "Content packages")
    WorkspaceHarness ws = new(withGame: true, hostGame: false);
    string source = ws.Fs.Path.Join(ws.Root, "..", "incoming");
    ws.Fs.AddFile(ws.Fs.Path.Join(source, "manifest.json"),
        new("""{ "name": "Mine", "version": "1.0.0" }"""));
    ws.Fs.AddFile(ws.Fs.Path.Join(source, "Mine.dll"), new("dll"));

    // Act
    string identity = await ws.Service.ImportLocalMod(source, _accept);

    // Assert: installed explicitly from its archive in .lip/local.
    Assert.Equal("levimc.internal/mcmod/Mine", identity);
    Assert.Equal("dll", ws.Fs.File.ReadAllText(ws.Path("mods/Mine/Mine.dll")));
    InstalledPackage installed = Assert.Single(await ws.List(), p => p.Identity == identity);
    Assert.True(installed.Explicit);
    Assert.Equal("1.0.0", installed.Version);
    Assert.StartsWith(ws.Fs.Path.Join(ws.Root, ".lip", "local"), Ref.Parse(installed.Source!, allowFile: true).LocalPath);

    // Act: another version of the mod replaces it.
    ws.Fs.AddFile(ws.Fs.Path.Join(source, "manifest.json"),
        new("""{ "name": "Mine", "version": "1.1.0" }"""));
    await ws.Service.ImportLocalMod(source, _accept);

    // Assert
    Assert.Equal("1.1.0", Assert.Single(await ws.List(), p => p.Identity == identity).Version);

    // Act
    await ws.Service.ReleaseLocalMod(identity, _accept);

    // Assert
    Assert.DoesNotContain(await ws.List(), p => p.Identity == identity);
    Assert.False(ws.Exists("mods/Mine/Mine.dll"));
  }

  [Fact]
  public async Task ImportLocalMod_NotAMod_FailsAndChangesNothing() {
    // Arrange
    WorkspaceHarness ws = new(withGame: true, hostGame: false);
    string source = ws.Fs.Path.Join(ws.Root, "..", "incoming");
    ws.Fs.AddFile(ws.Fs.Path.Join(source, "readme.txt"), new("text"));
    string before = ws.Fs.File.ReadAllText(ws.LockPath);

    // Act & Assert
    await Assert.ThrowsAsync<ArchiveUnavailableException>(
        () => ws.Service.ImportLocalMod(source, _accept));
    await Assert.ThrowsAsync<LipException>(
        () => ws.Service.ReleaseLocalMod("example.com/pack", _accept));
    Assert.Equal(before, ws.Fs.File.ReadAllText(ws.LockPath));
  }

  #endregion
}
