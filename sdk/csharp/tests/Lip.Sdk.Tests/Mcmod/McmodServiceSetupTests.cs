using Flurl;
using Lip.Sdk.Catalog;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Resolution;
using Moq;
using Semver;

namespace Lip.Sdk.Tests.Mcmod;

/// lip setup (prot/lip-setup.1.scd), lip install carried out as it, and the game and the loader
/// in lip install and lip update (prot/lip-install.1.scd, prot/lip-update.1.scd).
public class McmodServiceSetupTests {
  private const string Bds = BedrockServer.Repository;
  private const string LeviLamina = GameSetup.LoaderRepository;
  private const string Mod = "example.com/mod";
  private const string NewOnly = "example.com/newonly";

  private static readonly OperationOptions _accept = new(AcceptEula: true);
  private static readonly SemVersion _new = SemVersion.Parse("1.21.0");
  private static readonly SemVersion _old = SemVersion.Parse("1.20.0");

  private readonly WorkspaceHarness _ws = new();

  public McmodServiceSetupTests() {
    // Two games for Windows, one of them for Linux too.
    _ws.ServerBuilds = """
        { "server/win-x64": ["1.21.0.03", "1.20.0.01", "1.19.0.05"],
          "server/linux-x64": ["1.21.0.03"] }
        """;
    AddServer("bin-win", "1.21.0.03", "bedrock_server.exe");
    AddServer("bin-win", "1.20.0.01", "bedrock_server.exe");
    AddServer("bin-linux", "1.21.0.03", "bedrock_server");
    AddLoader("2.0.0", "1.21.0");
    AddLoader("1.0.0", "1.20.0");
    AddMod(Mod, "Mod", "1.0.0", "2.*");
    AddMod(Mod, "Mod", "0.9.0", "1.*");
    AddMod(NewOnly, "NewOnly", "1.0.0", "2.*");
  }

  private static string ServerUrl(string directory, string build) =>
      $"https://www.minecraft.net/bedrockdedicatedserver/{directory}/bedrock-server-{build}.zip";

  private void AddServer(string directory, string build, string executable) =>
      _ws.AddDownload(ServerUrl(directory, build), WorkspaceHarness.Zip(new() {
        [executable] = $"server {build}",
        ["server.properties"] = "server-name=Dedicated Server",
      }));

  /// LeviLamina of a version for a game, which writes bedrock_server_mod.exe.
  private void AddLoader(string version, string game) => _ws.AddTag(LeviLamina, version, new() {
    ["lip.toml"] = WorkspaceHarness.LipToml(LeviLamina, version,
        $$""" "deps": { "{{Bds}}": "{{game}}" }, """
        + WorkspaceHarness.SelfAsset("loader.exe", "bedrock_server_mod.exe")),
    ["loader.exe"] = $"LeviLamina {version}",
  });

  private void AddMod(string id, string name, string version, string loader) =>
      AddModWithDeps(id, name, version, $$""" "{{LeviLamina}}": "{{loader}}" """);

  /// A mod whose deps are the members given, as JSON.
  private void AddModWithDeps(string id, string name, string version, string deps) {
    string url = $"https://example.com/{name}-{version}.mcmod";
    _ws.AddDownload(url, WorkspaceHarness.Mcmod(name));
    _ws.AddTag(id, version, new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(id, version,
          $$""" "deps": { {{deps}} }, """
          + $$""" "assets": [ { "type": "mcmod", "urls": [ "{{url}}" ] } ]"""),
    });
  }

  private async Task<Dictionary<string, LockedPackage>> Packages() =>
      (await _ws.Lock()).Packages.ToDictionary(p => p.Identity);

  private SortedDictionary<string, string> WorkspaceSnapshot() => new(
      _ws.Snapshot().Where(e => e.Key.StartsWith(_ws.Root, StringComparison.Ordinal))
          .ToDictionary(e => e.Key, e => e.Value),
      StringComparer.Ordinal);

  /// Makes the state file record the game and the loader from their sources without a ref, as
  /// lip install did before lip setup.
  private void UnpinGameAndLoader() {
    string state = _ws.Fs.File.ReadAllText(_ws.LockPath);
    _ws.Fs.File.WriteAllText(_ws.LockPath, System.Text.RegularExpressions.Regex.Replace(
        state, "(\"ref\":\\s*\")(github\\.com/LiteLDev/(?:bds|LeviLamina))@[^\"]*\"",
        "$1$2\""));
  }

  private void Answer(string answer) =>
      _ws.Ui.Setup(u => u.Ask(It.IsAny<string>())).ReturnsAsync(answer);

  private void CannotAsk() =>
      _ws.Ui.Setup(u => u.Ask(It.IsAny<string>()))
          .ThrowsAsync(new CannotAskException("not a terminal"));

  private void VerifyServerNotDownloaded(string url = "bedrockdedicatedserver") =>
      _ws.Downloader.Verify(
          d => d.DownloadFile(
              It.Is<Url>(u => u.ToString().Contains(url)),
              It.IsAny<System.IO.Abstractions.IFileInfo>(),
              It.IsAny<Action<Url>?>()),
          Times.Never);

  #region Sessions

  /// The next command of a session: a new service that shares what the session shares.
  private void NextOfSession(ArchiveMemory memory, ResolverCache cache) => _ws.Restart(memory, cache);

  private int ServerDownloads() => _ws.Downloader.Invocations.Count(
      i => i.Method.Name == nameof(IFileDownloader.DownloadFile)
          && i.Arguments[0] is Url url && url.ToString().Contains("bedrockdedicatedserver"));

  [Fact]
  public async Task Session_SetupAfterItsDryRun_ReadsNothingOfTheNetworkAgain() {
    // Arrange: the versions are read, then the setup is planned, in one session.
    ArchiveMemory memory = new();
    ResolverCache cache = new();
    NextOfSession(memory, cache);
    await _ws.Service.GameVersions();
    NextOfSession(memory, cache);
    IReadOnlyList<SemVersion> loaders = await _ws.Service.LoaderVersions(
        _new, TestContext.Current.CancellationToken);
    Assert.Equal(["2.0.0"], loaders.Select(v => v.ToString()));
    NextOfSession(memory, cache);
    SortedDictionary<string, string> before = WorkspaceSnapshot();
    OperationResult plan = await _ws.Service.Setup(
        new SetupRequest(_new, GameBuild.Windows, Loader: true, SemVersion.Parse("2.0.0")),
        new OperationOptions(DryRun: true));
    Assert.True(plan.Changes);
    Assert.Equal(before, WorkspaceSnapshot());
    Assert.Equal(1, ServerDownloads());
    int refs = _ws.Git.ListedRefs.Count;
    int trees = _ws.Git.ListedTrees.Count;

    // Act: the setup, which takes the lock and reads the state file itself.
    NextOfSession(memory, cache);
    OperationResult result = await _ws.Service.Setup(
        new SetupRequest(_new, GameBuild.Windows, Loader: true, SemVersion.Parse("2.0.0")),
        _accept);

    // Assert: nothing is listed, resolved or downloaded again.
    Assert.True(result.Changes);
    Assert.Equal(1, _ws.ServerBuildsDownloads);
    Assert.Equal(refs, _ws.Git.ListedRefs.Count);
    Assert.Equal(trees, _ws.Git.ListedTrees.Count);
    Assert.Equal(1, ServerDownloads());
    Assert.True(_ws.Exists("bedrock_server.exe"));
    Assert.True(_ws.Exists("bedrock_server_mod.exe"));
    // The dry run stored the download in the cache, where the setup took it from.
    Assert.Single(
        _ws.Fs.AllFiles, f => f.StartsWith(LipDirectories.Cache, StringComparison.Ordinal));
  }

  [Fact]
  public async Task Session_Without_EveryCommandReadsTheNetworkItself() {
    // Arrange
    await _ws.Service.Setup(
        new SetupRequest(_new, GameBuild.Windows, Loader: true),
        new OperationOptions(DryRun: true));
    int refs = _ws.Git.ListedRefs.Count;

    // Act
    _ws.Restart();
    await _ws.Service.Setup(new SetupRequest(_new, GameBuild.Windows, Loader: true), _accept);

    // Assert
    Assert.Equal(2, _ws.ServerBuildsDownloads);
    Assert.Equal(2 * refs, _ws.Git.ListedRefs.Count);
    // The download is in the cache since the dry run (prot/lip.1.scd, "Dry run").
    Assert.Equal(1, ServerDownloads());
  }

  [Fact]
  public async Task Session_TheStateFileIsReadAgainByTheCommandAfterTheDryRun() {
    // Arrange: a mod is planned for the game 1.21.0, which is then replaced by 1.20.0.
    await _ws.Service.Setup(new SetupRequest(_new, GameBuild.Windows, Loader: true), _accept);
    ArchiveMemory memory = new();
    ResolverCache cache = new();
    NextOfSession(memory, cache);
    OperationResult plan = await _ws.Service.Install([Mod], new OperationOptions(DryRun: true));
    Assert.True(plan.Changes);
    Assert.Contains(
        _ws.Infos, i => i.StartsWith("Dry run: would install") && i.Contains("1.0.0"));
    _ws.Restart();
    await _ws.Service.Setup(new SetupRequest(_old, GameBuild.Windows, Loader: true), _accept);

    // Act
    NextOfSession(memory, cache);
    await _ws.Service.Install([Mod], new OperationOptions());

    // Assert: the version for the loader that the workspace has now.
    Assert.Equal("0.9.0", (await Packages())[Mod].Version);
  }

  [Fact]
  public async Task Result_SaysWhetherAnythingChanges_AndWhetherOnlyTheStateFileDoes() {
    // A new workspace: packages change.
    OperationResult first = await _ws.Service.Setup(
        new SetupRequest(_new, GameBuild.Windows, Loader: true), _accept);
    Assert.Equal(new OperationResult(Changes: true), first);

    // The same setup again: nothing would change, and nothing does.
    string state = _ws.Fs.File.ReadAllText(_ws.LockPath);
    OperationResult again = await _ws.Service.Setup(
        new SetupRequest(_new, GameBuild.Windows, Loader: true),
        new OperationOptions(DryRun: true));
    Assert.Equal(OperationResult.Unchanged, again);
    Assert.Equal(
        OperationResult.Unchanged,
        await _ws.Service.Setup(new SetupRequest(_new, GameBuild.Windows, Loader: true), _accept));
    Assert.Equal(state, _ws.Fs.File.ReadAllText(_ws.LockPath));

    // Another source to record: only the state file would change.
    UnpinGameAndLoader();
    OperationResult record = await _ws.Service.Setup(
        new SetupRequest(_new, GameBuild.Windows, Loader: true),
        new OperationOptions(DryRun: true));
    Assert.Equal(
        new OperationResult(Changes: true, OnlyStateFile: true, OnlySources: true), record);

    // A mod to install: packages would change.
    OperationResult install = await _ws.Service.Install(
        [Mod], new OperationOptions(DryRun: true));
    Assert.Equal(OperationResult.Changed, install);
  }

  [Fact]
  public async Task Result_OfAnOperationThatWritesTheFirstStateFile_IsAChange() {
    // Act: nothing is installed, so nothing is updated, but the state file is written.
    OperationResult plan = await _ws.Service.Update([], new OperationOptions(DryRun: true));
    Assert.False(_ws.Fs.File.Exists(_ws.LockPath));
    OperationResult result = await _ws.Service.Update([], new OperationOptions());

    // Assert
    Assert.Equal(new OperationResult(Changes: true, OnlyStateFile: true), plan);
    Assert.Equal(plan, result);
    Assert.True(_ws.Fs.File.Exists(_ws.LockPath));
    Assert.Equal(
        OperationResult.Unchanged,
        await _ws.Service.Update([], new OperationOptions(DryRun: true)));
  }

  #endregion

  #region New server

  [Fact]
  public async Task GameVersions_ReleasesFirstThenPatches_WithTheirBuilds() {
    // Act
    IReadOnlyList<GameVersion> versions = await _ws.Service.GameVersions();

    // Assert: prot/lip-tui.1.scd, "Server setup".
    Assert.Equal(
        [
          "1.21.0 True True", "1.20.0 True False", "1.19.0 True False",
          "1.21.0-patch.3 True True", "1.20.0-patch.1 True False", "1.19.0-patch.5 True False",
        ],
        versions.Select(v => $"{v.Version} {v.Windows} {v.Linux}"));
  }

  [Fact]
  public async Task LoaderVersions_AreThoseForTheGameThatTheCatalogueTells_ReleasesFirst() {
    // Arrange: a prerelease newer than the releases, a version that the catalogue says is for
    // the new game whatever its tag says, and a tag that the catalogue does not list.
    AddLoader("2.1.0-rc.1", "1.21.0");
    _ws.ListLoader("1.5.0", "1.21.0");
    AddLoader("2.2.0", "1.21.0");
    _ws.UnlistLoader("2.2.0");

    // Act
    IReadOnlyList<SemVersion> loaders =
        await _ws.Service.LoaderVersions(_new, TestContext.Current.CancellationToken);

    // Assert: prot/lip-tui.1.scd, "Server setup"; no tag is read.
    Assert.Equal(["2.0.0", "1.5.0", "2.1.0-rc.1"], loaders.Select(v => v.ToString()));
    Assert.Empty(_ws.Git.ListedRefs);
  }

  [Fact]
  public async Task LoaderVersions_WhenTheCatalogueCannotBeRead_Fail() {
    // Arrange
    _ws.LoaderCatalogueUnavailable = true;

    // Act & Assert
    await Assert.ThrowsAsync<CatalogUnavailableException>(
        () => _ws.Service.LoaderVersions(_new, TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task LoaderVersions_AreThoseThatFitTheGame_HighestFirst() {
    // Arrange: one more for the new game, and one for a game the server does not have yet.
    AddLoader("2.1.0", "1.21.0");
    AddLoader("3.0.0", "1.22.0");

    CancellationToken token = TestContext.Current.CancellationToken;

    // Act & Assert
    Assert.Equal(
        ["2.1.0", "2.0.0"],
        (await _ws.Service.LoaderVersions(_new, token)).Select(v => v.ToString()));
    Assert.Equal(
        ["1.0.0"], (await _ws.Service.LoaderVersions(_old, token)).Select(v => v.ToString()));
    Assert.Empty(await _ws.Service.LoaderVersions(SemVersion.Parse("1.19.0"), token));
    // Listing changes no file of the workspace.
    Assert.False(_ws.Fs.File.Exists(_ws.LockPath));
  }

  #endregion

  #region lip setup

  [Fact]
  public async Task Setup_WithoutGameOrLoader_SetsUpTheNewestGameWithoutALoader() {
    // Act: prot/lip-setup.1.scd, "The game version" and "The loader".
    await _ws.Service.Setup(new SetupRequest(null, GameBuild.Windows, Loader: false), _accept);

    // Assert
    LockedPackage game = Assert.Single((await _ws.Lock()).Packages);
    Assert.Equal($"{Bds}@1.21.0", game.Source);
    Assert.False(_ws.Exists("bedrock_server_mod.exe"));
  }

  [Fact]
  public async Task Setup_LinuxWithoutGame_SetsUpTheNewestLinuxGame() {
    // Act
    await _ws.Service.Setup(new SetupRequest(null, GameBuild.Linux, Loader: false), _accept);

    // Assert
    LockedPackage game = Assert.Single((await _ws.Lock()).Packages);
    Assert.Equal($"{Bds}#linux@1.21.0", game.Source);
  }

  [Fact]
  public async Task Setup_LoaderWithoutGame_SetsUpTheNewestGameTheNewestLoaderFits() {
    // Act
    await _ws.Service.Setup(new SetupRequest(null, GameBuild.Windows, Loader: true), _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal($"{Bds}@1.21.0", packages[Bds].Source);
    Assert.Equal($"{LeviLamina}@2.0.0", packages[LeviLamina].Source);
  }

  [Fact]
  public async Task Setup_LoaderVersionWithoutGame_SetsUpTheGameThatLoaderNeeds() {
    // Act
    await _ws.Service.Setup(
        new SetupRequest(null, GameBuild.Windows, Loader: true, SemVersion.Parse("1.0.0")),
        _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.20.0", packages[Bds].Version);
    Assert.Equal("1.0.0", packages[LeviLamina].Version);
  }

  [Fact]
  public async Task Setup_LinuxWithLoaderWithoutGame_FailsWithoutChanges() {
    // Act & Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Setup(new SetupRequest(null, GameBuild.Linux, Loader: true), _accept));
    Assert.Contains("Linux", ex.Message);
    Assert.False(_ws.Fs.File.Exists(_ws.LockPath));
  }

  [Fact]
  public async Task Setup_OtherGameWithoutLoader_UninstallsTheLoaderTheWorkspaceHad() {
    // Arrange: a game with LeviLamina and no mod.
    await _ws.Service.Setup(new SetupRequest(_new, GameBuild.Windows, Loader: true), _accept);

    // Act: without a loader, as lip setup without --loader asks.
    await _ws.Service.Setup(new SetupRequest(_old, GameBuild.Windows, Loader: false), _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.20.0", Assert.Single(packages.Values).Version);
    Assert.False(_ws.Exists("bedrock_server_mod.exe"));
  }

  [Fact]
  public async Task Setup_NewWorkspace_InstallsTheGameAndTheLoaderPinned() {
    // Act: the loader is the highest LeviLamina that fits the game.
    await _ws.Service.Setup(new SetupRequest(_new, GameBuild.Windows, Loader: true), _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal(2, packages.Count);
    Assert.True(packages[Bds].Explicit);
    Assert.Equal($"{Bds}@1.21.0", packages[Bds].Source);
    Assert.True(packages[LeviLamina].Explicit);
    Assert.Equal($"{LeviLamina}@2.0.0", packages[LeviLamina].Source);
    Assert.Equal("server 1.21.0.03", _ws.Fs.File.ReadAllText(_ws.Path("bedrock_server.exe")));
    Assert.Equal(
        "LeviLamina 2.0.0", _ws.Fs.File.ReadAllText(_ws.Path("bedrock_server_mod.exe")));
    // The system is prepared even though no hook command runs (prot/lip-setup.1.scd, "Order").
    _ws.SystemPreparer.Verify(
        p => p.Prepare("win-x64", _ws.Root, It.IsAny<bool>(), It.IsAny<CancellationToken>()),
        Times.Once);
    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Setup_Loader_IsTheLoaderForTheGameThatTheCatalogueTells() {
    // Arrange: a prerelease newer than the release for the game, and a newer tag for the game
    // that the catalogue does not list.
    AddLoader("2.1.0-rc.1", "1.21.0");
    AddLoader("2.5.0", "1.21.0");
    _ws.UnlistLoader("2.5.0");

    // Act: prot/lip-setup.1.scd, "The loader".
    await _ws.Service.Setup(new SetupRequest(_new, GameBuild.Windows, Loader: true), _accept);

    // Assert: the newest release for the game, from its tag.
    Assert.Equal($"{LeviLamina}@2.0.0", (await Packages())[LeviLamina].Source);
    Assert.Equal(1, _ws.LoaderCatalogueReads);
  }

  [Fact]
  public async Task Setup_LoaderWithoutGame_IsTheFirstPairOfTheCatalogue() {
    // Arrange: the newest release is for a game that the server does not have; a prerelease
    // is for the newest game.
    AddLoader("3.0.0", "1.22.0");
    AddLoader("2.1.0-rc.1", "1.21.0");
    _ws.UnlistLoader("2.0.0");

    // Act: prot/lip-setup.1.scd, "The game version".
    await _ws.Service.Setup(new SetupRequest(null, GameBuild.Windows, Loader: true), _accept);

    // Assert: releases first, so 1.0.0 for its game before the prerelease.
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.20.0", packages[Bds].Version);
    Assert.Equal("1.0.0", packages[LeviLamina].Version);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task Setup_LoaderWhenTheCatalogueCannotBeRead_FailsWithoutChanges(bool game) {
    // Arrange
    _ws.LoaderCatalogueUnavailable = true;

    // Act & Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Setup(
            new SetupRequest(game ? _new : null, GameBuild.Windows, Loader: true), _accept));
    Assert.Contains(ModCatalogClient.DetailUrl(LeviLamina), ex.Message);
    Assert.Contains("levilamina@<version>", ex.Message);
    Assert.False(_ws.Fs.File.Exists(_ws.LockPath));
    VerifyServerNotDownloaded();
  }

  [Fact]
  public async Task Setup_LoaderThatTheCatalogueTellsButItsPackageDoesNotFit_FailsWithoutChanges() {
    // Arrange: the catalogue says that 2.1.0 is for the new game; its tag needs the old one.
    AddLoader("2.1.0", "1.20.0");
    _ws.ListLoader("2.1.0", "1.21.0");

    // Act & Assert: prot/lip-setup.1.scd, "Setting up".
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Setup(new SetupRequest(_new, GameBuild.Windows, Loader: true), _accept));
    Assert.Contains("LeviLamina 2.1.0 does not support the game 1.21.0", ex.Message);
    Assert.False(_ws.Fs.File.Exists(_ws.LockPath));
  }

  [Fact]
  public async Task Setup_LoaderSearch_SkipsLoadersOfOtherGames() {
    // Arrange: the newest LeviLamina needs a game the server does not have yet.
    AddLoader("3.0.0", "1.22.0");

    // Act
    await _ws.Service.Setup(new SetupRequest(_old, GameBuild.Windows, Loader: true), _accept);

    // Assert
    Assert.Equal("1.0.0", (await Packages())[LeviLamina].Version);
    Assert.Equal("1.20.0", (await Packages())[Bds].Version);
  }

  [Fact]
  public async Task Setup_NoLoaderFitsTheGame_FailsWithoutChanges() {
    // Arrange
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act & Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Setup(
            new SetupRequest(SemVersion.Parse("1.19.0"), GameBuild.Windows, Loader: true),
            _accept));
    Assert.Contains("No version of LeviLamina supports the game 1.19.0", ex.Message);
    Assert.Contains("1.21.0", ex.Message);
    Assert.Equal(before, WorkspaceSnapshot());
  }

  [Fact]
  public async Task Setup_LoaderVersionThatDoesNotFit_FailsWithoutChanges() {
    // Act & Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Setup(
            new SetupRequest(_new, GameBuild.Windows, Loader: true, SemVersion.Parse("1.0.0")),
            _accept));
    Assert.Contains("1.20.0", ex.Message);
    Assert.False(_ws.Exists("bedrock_server.exe"));
  }

  [Fact]
  public async Task Setup_GameVersionTheServerDoesNotHave_FailsWithoutChanges() {
    // Act & Assert
    await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Setup(
            new SetupRequest(SemVersion.Parse("9.9.9"), GameBuild.Windows, Loader: false),
            _accept));
    Assert.False(_ws.Fs.File.Exists(_ws.LockPath));
  }

  [Fact]
  public async Task Setup_LinuxWithLoader_FailsWithoutChanges() {
    // Act & Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Setup(new SetupRequest(_new, GameBuild.Linux, Loader: true), _accept));
    Assert.Contains("Linux", ex.Message);
    Assert.False(_ws.Fs.File.Exists(_ws.LockPath));
  }

  [Fact]
  public async Task Setup_LinuxWithoutLoader_InstallsTheLinuxServerWithoutPreparing() {
    // Act
    await _ws.Service.Setup(new SetupRequest(_new, GameBuild.Linux, Loader: false), _accept);

    // Assert
    LockedPackage game = Assert.Single((await _ws.Lock()).Packages);
    Assert.Equal($"{Bds}#linux@1.21.0", game.Source);
    Assert.True(_ws.Exists("bedrock_server"));
    _ws.SystemPreparer.VerifyNoOtherCalls();
  }

  [Fact]
  public async Task Setup_CannotAskForTheLicense_FailsBeforeDownloadingTheServer() {
    // Arrange: prot/lip-setup.1.scd, "The license".
    CannotAsk();
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act & Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Setup(
            new SetupRequest(_new, GameBuild.Windows, Loader: true), new OperationOptions()));
    Assert.Contains("--accept-eula", ex.Message);
    Assert.Contains(_ws.Infos, i => i.Contains(GameSetup.EulaUrl));
    Assert.Equal(before, WorkspaceSnapshot());
    VerifyServerNotDownloaded();
  }

  [Theory]
  [InlineData("yes", true)]
  [InlineData("Y", true)]
  [InlineData("no", false)]
  [InlineData("", false)]
  public async Task Setup_AsksForTheLicense_InstallsOnlyWhenAccepted(string answer, bool accepted) {
    // Arrange
    Answer(answer);

    // Act
    Task setup = _ws.Service.Setup(
        new SetupRequest(_new, GameBuild.Windows, Loader: false), new OperationOptions());

    // Assert
    if (accepted) {
      await setup;
      Assert.True(_ws.Exists("bedrock_server.exe"));
    } else {
      await Assert.ThrowsAsync<InvalidOperationException>(() => setup);
      Assert.False(_ws.Exists("bedrock_server.exe"));
      VerifyServerNotDownloaded();
    }

    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Once);
    Assert.Contains(_ws.Infos, i => i.Contains(GameSetup.PrivacyPolicyUrl));
  }

  [Fact]
  public async Task Setup_DryRun_SaysItWouldAskAndChangesNothing() {
    // Arrange
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act
    await _ws.Service.Setup(
        new SetupRequest(_new, GameBuild.Windows, Loader: true),
        new OperationOptions(DryRun: true));

    // Assert
    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
    Assert.Contains(_ws.Infos, i => i.StartsWith(GameSetup.EulaDryRunMessage));
    Assert.Contains(_ws.Infos, i => i.StartsWith("Dry run: would install minecraft 1.21.0"));
    Assert.Equal(before, WorkspaceSnapshot());
  }

  [Fact]
  public async Task Setup_SameGameAndLoader_ChangesNothingAndDoesNotAsk() {
    // Arrange
    await _ws.Service.Setup(new SetupRequest(_new, GameBuild.Windows, Loader: true), _accept);
    CannotAsk();
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act
    await _ws.Service.Setup(
        new SetupRequest(_new, GameBuild.Windows, Loader: true), new OperationOptions());

    // Assert
    Assert.Equal(before, WorkspaceSnapshot());
  }

  [Fact]
  public async Task Setup_LoaderInstalledBeforeSetup_IsKeptAndPinned() {
    // Arrange: the game and LeviLamina installed from sources without a ref, as lip install did
    // before lip setup.
    await _ws.Service.Setup(new SetupRequest(_new, GameBuild.Windows, Loader: true), _accept);
    UnpinGameAndLoader();
    Assert.Equal(LeviLamina, (await Packages())[LeviLamina].Source);
    CannotAsk();
    SortedDictionary<string, string> before = new(
        WorkspaceSnapshot().Where(e => !e.Key.EndsWith("state.json", StringComparison.Ordinal))
            .ToDictionary(e => e.Key, e => e.Value),
        StringComparer.Ordinal);

    // Act
    await _ws.Service.Setup(
        new SetupRequest(_new, GameBuild.Windows, Loader: true), new OperationOptions());

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.True(packages[Bds].Explicit);
    Assert.Equal($"{Bds}@1.21.0", packages[Bds].Source);
    Assert.Equal($"{LeviLamina}@2.0.0", packages[LeviLamina].Source);
    Assert.Equal(before, new SortedDictionary<string, string>(
        WorkspaceSnapshot().Where(e => !e.Key.EndsWith("state.json", StringComparison.Ordinal))
            .ToDictionary(e => e.Key, e => e.Value),
        StringComparer.Ordinal));
  }

  [Fact]
  public async Task Setup_OtherGame_ChoosesTheModsAgain() {
    // Arrange
    await _ws.Service.Setup(new SetupRequest(_new, GameBuild.Windows, Loader: true), _accept);
    await _ws.Service.Install([Mod], new OperationOptions());
    Assert.Equal("1.0.0", (await Packages())[Mod].Version);

    // Act
    await _ws.Service.Setup(new SetupRequest(_old, GameBuild.Windows, Loader: true), _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.20.0", packages[Bds].Version);
    Assert.Equal("1.0.0", packages[LeviLamina].Version);
    Assert.Equal("0.9.0", packages[Mod].Version);
    Assert.True(packages[Mod].Explicit);
    Assert.Equal("server 1.20.0.01", _ws.Fs.File.ReadAllText(_ws.Path("bedrock_server.exe")));
  }

  [Fact]
  public async Task Setup_ModWithoutVersionForTheGame_AsksAndUninstallsIt() {
    // Arrange
    await _ws.Service.Setup(new SetupRequest(_new, GameBuild.Windows, Loader: true), _accept);
    await _ws.Service.Install([Mod, NewOnly], new OperationOptions());
    Answer("yes");

    // Act
    await _ws.Service.Setup(new SetupRequest(_old, GameBuild.Windows, Loader: true), _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.DoesNotContain(NewOnly, packages.Keys);
    Assert.Equal("0.9.0", packages[Mod].Version);
    Assert.False(_ws.Fs.Directory.Exists(_ws.Path("mods/NewOnly")));
    Assert.Contains(_ws.Warnings, w => w.Contains("example.com/newonly 1.0.0"));
  }

  [Fact]
  public async Task Setup_ModWithoutVersionForTheGame_CannotAsk_FailsNamingIt() {
    // Arrange
    await _ws.Service.Setup(new SetupRequest(_new, GameBuild.Windows, Loader: true), _accept);
    await _ws.Service.Install([Mod, NewOnly], new OperationOptions());
    CannotAsk();
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act & Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Setup(
            new SetupRequest(_old, GameBuild.Windows, Loader: true), _accept));
    Assert.Contains("lip uninstall example.com/newonly", ex.Message);
    Assert.Equal(before, WorkspaceSnapshot());
    VerifyServerNotDownloaded("1.20.0.01");
  }

  [Fact]
  public async Task Setup_DryRunWithModWithoutVersionForTheGame_NamesItWithoutAsking() {
    // Arrange
    await _ws.Service.Setup(new SetupRequest(_new, GameBuild.Windows, Loader: true), _accept);
    await _ws.Service.Install([NewOnly], new OperationOptions());
    CannotAsk();

    // Act
    await _ws.Service.Setup(
        new SetupRequest(_old, GameBuild.Windows, Loader: true),
        new OperationOptions(DryRun: true));

    // Assert
    Assert.Contains(_ws.Warnings, w => w.StartsWith("Dry run:") && w.Contains("newonly"));
    Assert.Contains(_ws.Infos, i => i.StartsWith("Dry run: would uninstall example.com/newonly"));
    Assert.Equal("1.0.0", (await Packages())[NewOnly].Version);
  }

  [Fact]
  public async Task Setup_NoLoaderConfirmed_UninstallsTheLoaderAndTheModsThatNeedIt() {
    // Arrange
    await _ws.Service.Setup(new SetupRequest(_new, GameBuild.Windows, Loader: true), _accept);
    await _ws.Service.Install([Mod], new OperationOptions());

    // Act: the user confirmed the plan in the interface (prot/lip-tui.1.scd).
    await _ws.Service.Setup(
        new SetupRequest(_new, GameBuild.Windows, Loader: false),
        new OperationOptions(Confirmed: true));

    // Assert: the game stays as it is, so the license is not asked for again.
    Assert.Equal([Bds], (await Packages()).Keys);
    Assert.False(_ws.Exists("bedrock_server_mod.exe"));
    Assert.True(_ws.Exists("bedrock_server.exe"));
    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
  }

  #endregion

  #region lip install and lip update

  [Fact]
  public async Task Install_ModThatNamesNoGameWithoutGame_FailsPointingToSetup() {
    // Arrange: a mod that depends on neither the server nor the loader.
    const string plain = "example.com/plain";
    AddModWithDeps(plain, "Plain", "1.0.0", "");

    // Act & Assert: prot/lip-install.1.scd, "The game and the loader". The message does not
    // send the user to LeviLamina, which the mod does not need.
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install([plain], _accept));
    Assert.Contains("lip setup", ex.Message);
    Assert.DoesNotContain("lip install LeviLamina", ex.Message);
    Assert.False(_ws.Fs.File.Exists(_ws.LockPath));
  }

  [Fact]
  public async Task Install_ModNeedingTheLoaderWithoutGame_SetsUpTheGameTheLoaderNeeds() {
    // Act: Mod 1.0.0 needs LeviLamina 2.*, whose 2.0.0 needs the game 1.21.0
    // (prot/lip-install.1.scd, "Setting up").
    await _ws.Service.Install([Mod], _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal($"{Bds}@1.21.0", packages[Bds].Source);
    Assert.True(packages[Bds].Explicit);
    Assert.Equal($"{LeviLamina}@2.0.0", packages[LeviLamina].Source);
    Assert.True(packages[LeviLamina].Explicit);
    Assert.True(packages[Mod].Explicit);
    Assert.Equal("1.0.0", packages[Mod].Version);
    Assert.True(_ws.Exists("bedrock_server.exe"));
  }

  [Fact]
  public async Task Install_PluginOfAnEngineNeedingTheLoaderWithoutGame_SetsUpTheGameOfTheLoader() {
    // Arrange: a plugin that depends on a script engine only, which depends on Mod, which
    // depends on LeviLamina 2.* (prot/lip-install.1.scd, "Setting up", inherited declarations).
    const string engine = "example.com/engine";
    const string plugin = "example.com/plugin";
    AddModWithDeps(engine, "Engine", "1.0.0", $$""" "{{Mod}}": "1.*" """);
    AddModWithDeps(plugin, "Plugin", "1.0.0", $$""" "{{engine}}": "1.*" """);

    // Act
    await _ws.Service.Install([plugin], _accept);

    // Assert: the game and the loader that Mod needs, with Mod and the engine as dependencies.
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.21.0", packages[Bds].Version);
    Assert.Equal("2.0.0", packages[LeviLamina].Version);
    Assert.True(packages[plugin].Explicit);
    Assert.False(packages[engine].Explicit);
    Assert.False(packages[Mod].Explicit);
  }

  [Fact]
  public async Task Install_OlderModNeedingAnOlderLoaderWithoutGame_SetsUpTheOlderGame() {
    // Act: Mod 0.9.0 needs LeviLamina 1.*, whose 1.0.0 needs the game 1.20.0.
    await _ws.Service.Install([$"{Mod}@0.9.0"], _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.20.0", packages[Bds].Version);
    Assert.Equal("1.0.0", packages[LeviLamina].Version);
    Assert.Equal("0.9.0", packages[Mod].Version);
  }

  [Fact]
  public async Task Install_PackageNeedingTheServerOnlyWithoutGame_SetsUpWithoutLoader() {
    // Arrange: a mod for any game from 1.20.0 on, which does not need LeviLamina.
    const string vanilla = "example.com/vanilla";
    AddModWithDeps(vanilla, "Vanilla", "1.0.0", $$""" "{{Bds}}": ">=1.20.0" """);

    // Act: the newest game that it allows, and no loader.
    await _ws.Service.Install([vanilla], _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal($"{Bds}@1.21.0", packages[Bds].Source);
    Assert.DoesNotContain(LeviLamina, packages.Keys);
    Assert.True(packages[vanilla].Explicit);
  }

  [Fact]
  public async Task Install_PackageNeedingTheServerAndTheLoaderWithoutGame_SearchesAPair() {
    // Arrange: LeviLamina 2.0.0, the newest, does not fit the game 1.20.0; 1.0.0 does.
    const string both = "example.com/both";
    AddModWithDeps(
        both, "Both", "1.0.0", $$""" "{{Bds}}": "1.20.0", "{{LeviLamina}}": "*" """);

    // Act
    await _ws.Service.Install([both], _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.20.0", packages[Bds].Version);
    Assert.Equal("1.0.0", packages[LeviLamina].Version);
  }

  [Fact]
  public async Task Install_TwoPackagesNeedingTheServerWithoutGame_SetsUpAGameBothAllow() {
    // Arrange
    AddModWithDeps("example.com/a", "A", "1.0.0", $$""" "{{Bds}}": ">=1.19.0" """);
    AddModWithDeps("example.com/b", "B", "1.0.0", $$""" "{{Bds}}": "<1.21.0" """);

    // Act
    await _ws.Service.Install(["example.com/a", "example.com/b"], _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.20.0", packages[Bds].Version);
    Assert.DoesNotContain(LeviLamina, packages.Keys);
  }

  [Fact]
  public async Task Install_TwoPackagesNeedingDifferentGamesWithoutGame_FailsWithoutChanges() {
    // Arrange
    AddModWithDeps("example.com/a", "A", "1.0.0", $$""" "{{Bds}}": "1.21.0" """);
    AddModWithDeps("example.com/b", "B", "1.0.0", $$""" "{{Bds}}": "1.20.0" """);

    // Act & Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install(["example.com/a", "example.com/b"], _accept));
    Assert.Contains("example.com/a", ex.Message);
    Assert.Contains("example.com/b", ex.Message);
    Assert.False(_ws.Fs.File.Exists(_ws.LockPath));
    VerifyServerNotDownloaded();
  }

  [Fact]
  public async Task Install_PackagesNeedingBothBuildsWithoutGame_FailsWithoutChanges() {
    // Arrange
    AddModWithDeps("example.com/a", "A", "1.0.0", $$""" "{{Bds}}#linux": "*" """);
    AddModWithDeps("example.com/b", "B", "1.0.0", $$""" "{{Bds}}": "*" """);

    // Act & Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install(["example.com/a", "example.com/b"], _accept));
    Assert.Contains("linux", ex.Message);
    Assert.Contains("windows", ex.Message);
    Assert.False(_ws.Fs.File.Exists(_ws.LockPath));
  }

  [Fact]
  public async Task Install_ServerAndModNeedingTheLoaderWithoutGame_SetsUpTheLoaderForTheGame() {
    // Act: the game is named; the mod needs LeviLamina 1.*, which fits it.
    await _ws.Service.Install([$"{Bds}@1.20.0", $"{Mod}@0.9.0"], _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.20.0", packages[Bds].Version);
    Assert.Equal("1.0.0", packages[LeviLamina].Version);
  }

  [Fact]
  public async Task Install_LoaderAndModNeedingAnOlderLoaderWithoutGame_SetsUpTheLoaderItNeeds() {
    // Act: LeviLamina without a version, and a mod for LeviLamina 1.*.
    await _ws.Service.Install(["LeviLamina", $"{Mod}@0.9.0"], _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.20.0", packages[Bds].Version);
    Assert.Equal("1.0.0", packages[LeviLamina].Version);
  }

  [Fact]
  public async Task Install_ModNeedingTheLoaderWithoutAcceptingTheLicense_FailsWithoutChanges() {
    // Arrange
    CannotAsk();

    // Act & Assert
    await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install([Mod], new OperationOptions()));
    Assert.False(_ws.Fs.File.Exists(_ws.LockPath));
    VerifyServerNotDownloaded();
  }

  [Fact]
  public async Task Install_LoaderWithoutGame_IsCarriedOutAsSetup() {
    // Act: the game is the highest one that LeviLamina 2.0.0, the newest, allows.
    await _ws.Service.Install(["LeviLamina", Mod], _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal($"{Bds}@1.21.0", packages[Bds].Source);
    Assert.True(packages[Bds].Explicit);
    Assert.Equal($"{LeviLamina}@2.0.0", packages[LeviLamina].Source);
    Assert.True(packages[Mod].Explicit);
    Assert.Equal("1.0.0", packages[Mod].Version);
  }

  [Fact]
  public async Task Install_LoaderVersion_SetsUpTheGameItNeeds() {
    // Act
    await _ws.Service.Install(["LeviLamina@1.0.0"], _accept);

    // Assert
    Assert.Equal("1.20.0", (await Packages())[Bds].Version);
  }

  [Fact]
  public async Task Install_LoaderAlone_SetsUpWhatLipSetupChoosesWithoutAGame() {
    // Arrange: the newest tag is not in the catalogue; the newest version that it lists is a
    // prerelease for the newest game.
    AddLoader("2.5.0", "1.21.0");
    _ws.UnlistLoader("2.5.0");
    AddLoader("2.1.0-rc.1", "1.21.0");

    // Act: prot/lip-install.1.scd, "Setting up".
    await _ws.Service.Install(["LeviLamina"], _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.21.0", packages[Bds].Version);
    Assert.Equal($"{LeviLamina}@2.0.0", packages[LeviLamina].Source);
  }

  [Fact]
  public async Task Install_ServerAndLoaderWithoutVersion_FindsTheLoaderForTheGame() {
    // Act
    await _ws.Service.Install([$"{Bds}@1.20.0", "LeviLamina"], _accept);

    // Assert
    Assert.Equal("1.0.0", (await Packages())[LeviLamina].Version);
  }

  [Fact]
  public async Task Install_LinuxServer_IsSetupWithoutLoader() {
    // Act
    await _ws.Service.Install([$"{Bds}#linux"], _accept);

    // Assert
    LockedPackage game = Assert.Single((await _ws.Lock()).Packages);
    Assert.Equal($"{Bds}#linux@1.21.0", game.Source);
  }

  [Theory]
  [InlineData("minecraft@1.21.0")]
  [InlineData("github.com/LiteLDev/minecraft@1.21.0")]
  [InlineData("bds@1.21.0")]
  public async Task Install_GameByEitherName_SetsUpTheSameGame(string argument) {
    // Act
    await _ws.Service.Install([argument], _accept);

    // Assert
    LockedPackage game = Assert.Single((await _ws.Lock()).Packages);
    Assert.Equal(Bds, game.Id);
    Assert.Equal("1.21.0", game.Version);
    Assert.Contains(_ws.Infos, i => i.Contains("minecraft 1.21.0"));
  }

  [Fact]
  public async Task Install_GameByBothNames_FailsAsOneGame() {
    // Act & Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install(["minecraft@1.21.0", "bds@1.21.0"], _accept));
    Assert.Contains("both name the game", ex.Message);
  }

  [Fact]
  public async Task Install_LoaderWithoutAcceptingTheLicense_FailsWithoutChanges() {
    // Arrange
    CannotAsk();

    // Act & Assert
    await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install(["LeviLamina"], new OperationOptions()));
    Assert.False(_ws.Fs.File.Exists(_ws.LockPath));
    VerifyServerNotDownloaded();
  }

  [Fact]
  public async Task Install_ModForAnotherLoader_FailsNamingTheLoaderAndSetup() {
    // Arrange: a mod for LeviLamina 3 only.
    AddMod("example.com/future", "Future", "1.0.0", "3.*");
    await _ws.Service.Setup(new SetupRequest(_new, GameBuild.Windows, Loader: true), _accept);

    // Act & Assert
    DependencyResolutionException ex = await Assert.ThrowsAsync<DependencyResolutionException>(
        () => _ws.Service.Install(["example.com/future"], new OperationOptions()));
    Assert.Contains(ex.Hints, h => h.Contains("LeviLamina 2.0.0") && h.Contains("lip setup"));
    Assert.Equal("2.0.0", (await Packages())[LeviLamina].Version);
  }

  [Fact]
  public async Task Install_ModNeedingTheLoaderWithoutLoader_FailsPointingToSetup() {
    // Arrange: lip install adds no loader (prot/lip-install.1.scd, "The game and the loader").
    await _ws.Service.Setup(new SetupRequest(_new, GameBuild.Windows, Loader: false), _accept);
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act & Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install([Mod], new OperationOptions()));
    Assert.Contains("lip setup --game 1.21.0 --loader levilamina", ex.Message);
    Assert.Equal(before, WorkspaceSnapshot());
  }

  [Fact]
  public async Task Update_TheLoader_FailsPointingToSetup() {
    // Arrange
    await _ws.Service.Setup(new SetupRequest(_old, GameBuild.Windows, Loader: true), _accept);

    // Act & Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Update(["LeviLamina"], new OperationOptions()));
    Assert.Contains("lip setup", ex.Message);
  }

  [Fact]
  public async Task Update_WithoutOperands_KeepsTheGameAndTheLoader() {
    // Arrange: LeviLamina installed from its source without a ref, which updating would move
    // to 2.0.0, for another game.
    await _ws.Service.Install([$"{Bds}@1.20.0", "LeviLamina@1.0.0"], _accept);
    UnpinGameAndLoader();
    CannotAsk();

    // Act
    await _ws.Service.Update([], new OperationOptions());

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.20.0", packages[Bds].Version);
    Assert.Equal("1.0.0", packages[LeviLamina].Version);
  }

  /// What the interface means by Update (InstalledPackage.UpdateArgument): a mod installed at
  /// one version moves to the highest version that fits the loader as it is, not to one that
  /// needs another loader.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Update_OfAModAtOneVersion_MovesItToTheHighestVersionThatFitsTheLoader(
      bool all) {
    // Arrange: the old game with LeviLamina 1.0.0. The mod has 0.8.0 and 0.9.0 for it, and
    // 1.0.0 for LeviLamina 2.
    await _ws.Service.Setup(new SetupRequest(_old, GameBuild.Windows, Loader: true), _accept);
    AddMod(Mod, "Mod", "0.8.0", "1.*");
    _ws.Restart();
    await _ws.Service.Install([$"{Mod}@0.8.0"], new OperationOptions());
    InstalledPackage installed = (await _ws.Service.List()).Single(p => p.Identity == Mod);
    CannotAsk();

    // Act
    OperationResult plan = all
        ? await _ws.Service.UpdateMods(new OperationOptions(DryRun: true))
        : await _ws.Service.Update([installed.UpdateArgument], new OperationOptions(DryRun: true));
    OperationResult result = all
        ? await _ws.Service.UpdateMods(new OperationOptions())
        : await _ws.Service.Update([installed.UpdateArgument], new OperationOptions());
    OperationResult again = all
        ? await _ws.Service.UpdateMods(new OperationOptions(DryRun: true))
        : await _ws.Service.Update([installed.UpdateArgument], new OperationOptions(DryRun: true));

    // Assert
    Assert.Equal(Mod, installed.UpdateArgument);
    Assert.Equal((OperationResult.Changed, OperationResult.Changed), (plan, result));
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal(("0.9.0", Mod), (packages[Mod].Version, packages[Mod].Source));
    Assert.Equal("1.20.0", packages[Bds].Version);
    Assert.Equal("1.0.0", packages[LeviLamina].Version);
    // The highest version that fits is installed: nothing would change.
    Assert.Equal(OperationResult.Unchanged, again);
  }

  #endregion

  #region Modpack auto-setup

  [Fact]
  public async Task Install_ModpackWithBdsAndLeviLamina_SetsUpAndOverridesServerProperties() {
    // Arrange: a modpack depending on bds, LeviLamina, and a mod, overriding server.properties
    const string pack = "example.com/modpack";
    _ws.AddTag(pack, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          pack, "1.0.0",
          $$""" "deps": { "@modpack": "*", "{{Bds}}": "1.21.0", "{{LeviLamina}}": "^2.0.0", "{{Mod}}": "^1.0.0" }, """
              + WorkspaceHarness.SelfAsset("server.properties", "server.properties")),
      ["server.properties"] = "server-name=My Modpack Server",
    });

    // Act: install directly in an empty workspace without manual lip setup
    await _ws.Service.Install([pack], _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.21.0", packages[Bds].Version);
    Assert.Equal("2.0.0", packages[LeviLamina].Version);
    Assert.Equal("1.0.0", packages[Mod].Version);
    Assert.Equal("1.0.0", packages[pack].Version);
    Assert.True(packages[pack].Explicit);
    Assert.Equal("server-name=My Modpack Server", _ws.Fs.File.ReadAllText(_ws.Path("server.properties")));

    // Uninstall modpack -> restores BDS's original server.properties
    await _ws.Service.Uninstall([pack], new OperationOptions());
    Assert.Equal("server-name=Dedicated Server", _ws.Fs.File.ReadAllText(_ws.Path("server.properties")));
  }

  [Fact]
  public async Task Install_ModpackWithBdsOnly_SetsUpWithoutLoader() {
    // Arrange: vanilla BDS pack (no LeviLamina)
    const string pack = "example.com/vanilla-pack";
    _ws.AddTag(pack, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          pack, "1.0.0",
          $$""" "deps": { "@modpack": "*", "{{Bds}}": "1.21.0" }, """
              + WorkspaceHarness.SelfAsset("server.properties", "server.properties")),
      ["server.properties"] = "server-name=Vanilla Pack",
    });

    // Act
    await _ws.Service.Install([pack], _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.21.0", packages[Bds].Version);
    Assert.DoesNotContain(LeviLamina, packages.Keys);
    Assert.Equal("server-name=Vanilla Pack", _ws.Fs.File.ReadAllText(_ws.Path("server.properties")));
  }

  [Fact]
  public async Task Install_ModpackWithLinuxBdsOnly_SetsUpLinuxBuild() {
    // Arrange
    const string pack = "example.com/linux-pack";
    _ws.AddTag(pack, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          pack, "1.0.0",
          $$""" "deps": { "@modpack": "*", "{{Bds}}#linux": "1.21.0" }"""),
    });

    // Act
    await _ws.Service.Install([pack], _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.21.0", packages[$"{Bds}#linux"].Version);
    Assert.True(_ws.Exists("bedrock_server"));
  }

  [Fact]
  public async Task Install_ModpackOnExistingOlderWorkspace_SwitchesGameAndLoader() {
    // Arrange: workspace already has 1.20.0 + LeviLamina 1.0.0
    await _ws.Service.Setup(new SetupRequest(_old, GameBuild.Windows, Loader: true), _accept);
    const string pack = "example.com/modpack";
    _ws.AddTag(pack, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          pack, "1.0.0",
          $$""" "deps": { "@modpack": "*", "{{Bds}}": "1.21.0", "{{LeviLamina}}": "^2.0.0" }"""),
    });

    // Act
    await _ws.Service.Install([pack], _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.21.0", packages[Bds].Version);
    Assert.Equal("2.0.0", packages[LeviLamina].Version);
    Assert.Equal("1.0.0", packages[pack].Version);
  }

  [Fact]
  public async Task Install_ModpackWithLinuxBdsAndLeviLamina_Fails() {
    // Arrange
    const string pack = "example.com/bad-linux-pack";
    _ws.AddTag(pack, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          pack, "1.0.0",
          $$""" "deps": { "@modpack": "*", "{{Bds}}#linux": "1.21.0", "{{LeviLamina}}": "^2.0.0" }"""),
    });

    // Act & Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install([pack], _accept));
    Assert.Contains("Linux", ex.Message);
  }

  [Fact]
  public async Task Install_TwoModpacks_FailsAsDuplicateServer() {
    // Arrange
    const string pack1 = "example.com/pack1";
    const string pack2 = "example.com/pack2";
    _ws.AddTag(pack1, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          pack1, "1.0.0", $$""" "deps": { "@modpack": "*", "{{Bds}}": "1.21.0" }"""),
    });
    _ws.AddTag(pack2, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          pack2, "1.0.0", $$""" "deps": { "@modpack": "*", "{{Bds}}": "1.21.0" }"""),
    });

    // Act & Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install([pack1, pack2], _accept));
    Assert.Contains("both name the game", ex.Message);
  }

  [Fact]
  public async Task Install_PackageDependingOnBdsWithoutModpack_SetsUpTheGameItNames() {
    // Arrange: depends on the server source, but has no "@modpack"
    const string mod = "example.com/server-mod";
    _ws.AddTag(mod, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          mod, "1.0.0", $$""" "deps": { "{{Bds}}": "1.20.0" }"""),
    });

    // Act: without a game, it declares the game as a pack does, without a loader
    await _ws.Service.Install([mod], _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.20.0", packages[Bds].Version);
    Assert.DoesNotContain(LeviLamina, packages.Keys);
    Assert.True(_ws.Exists("bedrock_server.exe"));
  }

  [Fact]
  public async Task Install_PackageDependingOnANewerBdsWithoutModpack_KeepsTheGame() {
    // Arrange: the workspace has 1.20.0; the package needs 1.21.0 but is no modpack
    await _ws.Service.Setup(new SetupRequest(_old, GameBuild.Windows, Loader: false), _accept);
    const string mod = "example.com/server-mod";
    _ws.AddTag(mod, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          mod, "1.0.0", $$""" "deps": { "{{Bds}}": "1.21.0" }"""),
    });

    // Act & Assert
    await Assert.ThrowsAnyAsync<Exception>(() => _ws.Service.Install([mod], _accept));
    Assert.Equal("1.20.0", (await Packages())[Bds].Version);
  }

  [Fact]
  public async Task Install_ModpackWithoutBds_Fails() {
    // Arrange
    const string pack = "example.com/gameless-pack";
    _ws.AddTag(pack, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          pack, "1.0.0", $$""" "deps": { "@modpack": "*", "{{Mod}}": "^1.0.0" }"""),
    });

    // Act & Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install([pack], _accept));
    Assert.Contains("@modpack", ex.Message);
    Assert.False(_ws.Exists("bedrock_server.exe"));
  }


  [Fact]
  public async Task Install_ExportedModpack_SetsUpTheWorkspaceElsewhere() {
    // Arrange: a server with LeviLamina, a mod with its configuration, a mod folder and a pack
    // added by hand, a world, and a package installed from a local ZIP file that needs the mod.
    const string pack = "11111111-1111-1111-1111-111111111111";
    await _ws.Service.Install(["LeviLamina", Mod], _accept);
    string outside = _ws.Root + "-out";
    _ws.Fs.AddFile(_ws.Fs.Path.Combine(outside, "local.zip"), new(WorkspaceHarness.Zip(new() {
      ["lip.toml"] = WorkspaceHarness.LipToml("example.com/local", "0.1.0",
          $$""" "deps": { "{{Mod}}": "^1.0.0" }, """
          + WorkspaceHarness.SelfAsset("x.txt", "plugins/x.txt")),
      ["x.txt"] = "local",
    })));
    await _ws.Service.Install([_ws.Fs.Path.Combine(outside, "local.zip")], new OperationOptions());
    _ws.AddFile("mods/Mod/config/config.json", "{ \"tuned\": true }");
    _ws.AddFile("mods/Hand/Hand.dll", "hand");
    _ws.AddFile("mods/Hand/config.toml", "a = 1");
    _ws.AddFile($"behavior_packs/hand/manifest.json", $$"""
        { "header": { "uuid": "{{pack}}", "version": [1, 0, 0] }, "modules": [ { "type": "data" } ] }
        """);
    _ws.AddFile("worlds/Bedrock level/level.dat", "level");
    _ws.AddFile("worlds/Bedrock level/levelname.txt", "Bedrock level");
    ModpackPlan plan = ModpackExport.Plan(
        _ws.Fs, _ws.Root, await _ws.Lock(), new ModpackOptions(Id: "example.com/exported"));
    string archive = _ws.Fs.Path.Combine(outside, "pack.zip");
    await ModpackExport.Write(_ws.Fs, _ws.Root, plan, archive);

    // Act: in an empty workspace.
    _ws.Fs.Directory.Delete(_ws.Root, recursive: true);
    _ws.Fs.AddDirectory(_ws.Root);
    await _ws.Service.Install([archive], _accept);

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.21.0", packages[Bds].Version);
    Assert.Equal("2.0.0", packages[LeviLamina].Version);
    Assert.Equal("1.0.0", packages[Mod].Version);
    Assert.True(packages["example.com/exported"].Explicit);
    Assert.DoesNotContain("example.com/local", packages.Keys);
    Assert.Equal("{ \"tuned\": true }",
        _ws.Fs.File.ReadAllText(_ws.Path("mods/Mod/config/config.json")));
    Assert.Equal("Mod binary", _ws.Fs.File.ReadAllText(_ws.Path("mods/Mod/Mod.dll")));
    Assert.Equal("hand", _ws.Fs.File.ReadAllText(_ws.Path("mods/Hand/Hand.dll")));
    Assert.Equal("a = 1", _ws.Fs.File.ReadAllText(_ws.Path("mods/Hand/config.toml")));
    Assert.Equal("local", _ws.Fs.File.ReadAllText(_ws.Path("plugins/x.txt")));
    Assert.True(_ws.Exists($"behavior_packs/{pack}/manifest.json"));
    Assert.Equal("level", _ws.Fs.File.ReadAllText(_ws.Path("worlds/Bedrock level/level.dat")));
    Assert.Contains(pack, _ws.Fs.File.ReadAllText(
        _ws.Path("worlds/Bedrock level/world_behavior_packs.json")));
  }

  [Fact]
  public async Task Install_ExportedModpackWithContentPackages_EmbedsAndRestoresThem() {
    // Arrange: a server, two mods and an addon installed from local files and folders, which
    // become content packages, and a mod folder that a later operation adopts
    // (prot/lip-workspace.7.scd, "Content packages" and "Adoption").
    const string bp = "11111111-1111-1111-1111-111111111111";
    const string rp = "22222222-2222-2222-2222-222222222222";
    await _ws.Service.Install(["LeviLamina"], _accept);
    string outside = _ws.Root + "-out";
    _ws.Fs.AddFile(_ws.Fs.Path.Combine(outside, "a.mcmod"), new(WorkspaceHarness.Mcmod("A")));
    _ws.Fs.AddFile(_ws.Fs.Path.Combine(outside, "B", "manifest.json"),
        new("""{ "name": "B", "version": "1.2.3" }"""));
    _ws.Fs.AddFile(_ws.Fs.Path.Combine(outside, "B", "B.dll"), new("B binary"));
    _ws.Fs.AddFile(_ws.Fs.Path.Combine(outside, "Both.mcaddon"), new(WorkspaceHarness.Zip(new() {
      ["bp/manifest.json"] = $$"""
          { "header": { "uuid": "{{bp}}", "version": [1, 0, 0] }, "modules": [ { "type": "data" } ] }
          """,
      ["rp/manifest.json"] = $$"""
          { "header": { "uuid": "{{rp}}", "version": [1, 1, 0] }, "modules": [ { "type": "resources" } ] }
          """,
    })));
    await _ws.Service.Install(
        [_ws.Fs.Path.Combine(outside, "a.mcmod"), _ws.Fs.Path.Combine(outside, "B"),
          _ws.Fs.Path.Combine(outside, "Both.mcaddon")],
        new OperationOptions());
    _ws.AddFile("mods/C/manifest.json", """{ "name": "C" }""");
    await _ws.Service.Uninstall(["mcmod/A"], new OperationOptions());
    await _ws.Service.Install([_ws.Fs.Path.Combine(outside, "a.mcmod")], new OperationOptions());
    Dictionary<string, LockedPackage> installed = await Packages();
    Assert.Equal("1.2.3", installed["levimc.internal/mcmod/B"].Version);
    Assert.Equal("1.1.0", installed["levimc.internal/mcaddon/both"].Version);
    Assert.True(installed["levimc.internal/mcmod/C"].Explicit);
    ModpackPlan plan = ModpackExport.Plan(
        _ws.Fs, _ws.Root, await _ws.Lock(), new ModpackOptions(Id: "example.com/exported"));
    string archive = _ws.Fs.Path.Combine(outside, "pack.mcmodpack");
    await ModpackExport.Write(_ws.Fs, _ws.Root, plan, archive);

    // Act: in an empty workspace.
    _ws.Fs.Directory.Delete(_ws.Root, recursive: true);
    _ws.Fs.AddDirectory(_ws.Root);
    await _ws.Service.Install([archive], _accept);

    // Assert: the content is embedded, never a dependency (prot/lip-pkg.1.scd).
    PackageEntry entry = Assert.Single(PackageFileParser.Parse(
        System.Text.Encoding.UTF8.GetBytes(plan.PackageFile)).Variants[""]);
    Assert.DoesNotContain(entry.Dependencies, d => InternalPackages.IsContent(d.Source));
    Assert.Equal(
        [(AssetType.Mcmod, "content/mcmod/A.mcmod"), (AssetType.Mcmod, "content/mcmod/B.mcmod"),
          (AssetType.Mcmod, "content/mcmod/C.mcmod"),
          (AssetType.Mcaddon, "content/mcaddon/both.mcaddon")],
        entry.Assets.Select(a => (a.Type, a.Src)));
    Assert.Empty(plan.Files);
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.True(packages["example.com/exported"].Explicit);
    Assert.DoesNotContain(packages.Keys, InternalPackages.IsContent);
    Assert.Equal("A binary", _ws.Fs.File.ReadAllText(_ws.Path("mods/A/A.dll")));
    Assert.Equal("B binary", _ws.Fs.File.ReadAllText(_ws.Path("mods/B/B.dll")));
    Assert.True(_ws.Exists("mods/C/manifest.json"));
    Assert.True(_ws.Exists($"behavior_packs/{bp}/manifest.json"));
    Assert.True(_ws.Exists($"resource_packs/{rp}/manifest.json"));
  }

  #endregion

  #region Updating a pack (prot/lip-update.1.scd, "Updating a pack")

  private const string Pack = "example.com/modpack";

  private void AddPack(string id, string version, string game, string? loader) =>
      _ws.AddTag(id, version, new() {
        ["lip.toml"] = WorkspaceHarness.LipToml(id, version,
            $$""" "deps": { "@modpack": "*", "{{Bds}}": "{{game}}" """
            + (loader is null ? "" : $$""", "{{LeviLamina}}": "{{loader}}" """) + "}"),
      });

  /// The pack 1.0.0 for the old game, installed, and its version 2.0.0 for the new one.
  private async Task InstallPackForTheOldGame() {
    AddPack(Pack, "1.0.0", "1.20.0", "^1.0.0");
    await _ws.Service.Install([Pack], _accept);
    AddPack(Pack, "2.0.0", "1.21.0", "^2.0.0");
    _ws.Restart();
  }

  [Fact]
  public async Task Update_PackNeedingALoaderTheWorkspaceLacks_SetsUpTheLoaderAndKeepsTheGame() {
    // Arrange
    AddPack(Pack, "1.0.0", "1.20.0", null);
    await _ws.Service.Install([Pack], _accept);
    AddPack(Pack, "2.0.0", "1.20.0", "^1.0.0");
    _ws.Restart();
    Assert.DoesNotContain(LeviLamina, (await Packages()).Keys);

    // Act
    await _ws.Service.Update([Pack], new OperationOptions());

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.20.0", packages[Bds].Version);
    Assert.Equal("1.0.0", packages[LeviLamina].Version);
    Assert.Equal("2.0.0", packages[Pack].Version);
    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Update_PackNeedingANewerGame_SetsUpWithoutAskingForTheLicense() {
    // Arrange
    await InstallPackForTheOldGame();

    // Act
    await _ws.Service.Update([Pack], new OperationOptions());

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.21.0", packages[Bds].Version);
    Assert.Equal("2.0.0", packages[LeviLamina].Version);
    Assert.Equal("2.0.0", packages[Pack].Version);
    Assert.True(packages[Pack].Explicit);
    Assert.Equal("server 1.21.0.03", _ws.Fs.File.ReadAllText(_ws.Path("bedrock_server.exe")));
    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Update_WithoutOperands_PackNeedingANewerGame_SetsUpAndUpdatesTheMods() {
    // Arrange: a mod for the old loader is installed too.
    await InstallPackForTheOldGame();
    await _ws.Service.Install([Mod], _accept);
    Assert.Equal("0.9.0", (await Packages())[Mod].Version);
    _ws.Restart();

    // Act
    await _ws.Service.Update([], new OperationOptions());

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.21.0", packages[Bds].Version);
    Assert.Equal("2.0.0", packages[LeviLamina].Version);
    Assert.Equal("2.0.0", packages[Pack].Version);
    Assert.Equal("1.0.0", packages[Mod].Version);
    Assert.True(packages[Mod].Explicit);
  }

  [Fact]
  public async Task Update_PackFittingTheGame_KeepsTheGameAndTheLoader() {
    // Arrange
    AddPack(Pack, "1.0.0", "1.20.0", "^1.0.0");
    await _ws.Service.Install([Pack], _accept);
    AddPack(Pack, "2.0.0", ">=1.20.0", ">=1.0.0");
    _ws.Restart();

    // Act
    await _ws.Service.Update([Pack], new OperationOptions());

    // Assert
    Dictionary<string, LockedPackage> packages = await Packages();
    Assert.Equal("1.20.0", packages[Bds].Version);
    Assert.Equal("1.0.0", packages[LeviLamina].Version);
    Assert.Equal("2.0.0", packages[Pack].Version);
  }

  [Fact]
  public async Task Update_TwoPacksNeedingASetup_FailsBeforeAnythingChanges() {
    // Arrange
    const string other = "example.com/other-pack";
    AddPack(Pack, "1.0.0", "1.20.0", null);
    AddPack(other, "1.0.0", "1.20.0", null);
    await _ws.Service.Install([Pack], _accept);
    await _ws.Service.Install([other], _accept);
    AddPack(Pack, "2.0.0", "1.21.0", null);
    AddPack(other, "2.0.0", "1.21.0", null);
    _ws.Restart();
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Update([], new OperationOptions()));

    // Assert
    Assert.Contains("one at a time", ex.Message);
    Assert.Equal(before, WorkspaceSnapshot());
  }

  [Fact]
  public async Task Update_PackSetupLeavingOutAModWithoutATerminal_FailsBeforeAnythingChanges() {
    // Arrange: a mod pinned to a version for the old loader only.
    await InstallPackForTheOldGame();
    await _ws.Service.Install([$"{Mod}@0.9.0"], _accept);
    _ws.Restart();
    CannotAsk();
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act & Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Update([Pack], new OperationOptions()));
    Assert.Contains("would uninstall", ex.Message);
    Assert.Contains($"{Mod} 0.9.0", ex.Message);
    Assert.Equal(before, WorkspaceSnapshot());
  }

  [Fact]
  public async Task Update_DryRunOfAPackNeedingANewerGame_SaysTheSetupAndChangesNothing() {
    // Arrange
    await InstallPackForTheOldGame();
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act
    await _ws.Service.Update([Pack], new OperationOptions(DryRun: true));

    // Assert
    Assert.Equal(before, WorkspaceSnapshot());
    _ws.Ui.Verify(
        u => u.PrintInfo(It.Is<string>(m => m.Contains("Setting up the game 1.21.0"))),
        Times.Once);
    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
  }

  #endregion
}
