using System.Text.Json;
using Lip.Sdk.Catalog;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Lock;

namespace Lip.Sdk.Tests.Mcmod;

/// The engine of the unified design: the kinds of the keys of "deps", the game as a virtual
/// dependency that the host installs (Lip.Sdk.Host.IGameProvider), the version lists of the
/// repositories of LiteLDev read from levimc.org, and the operations beside install, uninstall,
/// update and list.
public class EngineTests {
  private const string LeviLamina = "github.com/LiteLDev/LeviLamina";
  private const string Pack = "example.com/pack";
  private static readonly OperationOptions _accept = new(AcceptEula: true);

  [Theory]
  [InlineData("minecraft#linux")]
  [InlineData("github.com/LiteLDev/minecraft#windows")]
  [InlineData("bds#macos")]
  public void Parse_GameWithAVariantThatIsNoBuildHint_IsInvalid(string key) {
    using JsonDocument file = JsonDocument.Parse($$"""
        { "format": 4, "id": "example.com/a", "version": "1.0.0", "variants": { "": [
          { "side": "server", "platform": "win-x64", "deps": { "{{key}}": "*" } } ] } }
        """);
    Assert.Throws<PackageFormatException>(() => PackageFileParser.Parse(file.RootElement));
  }

  #region The game

  /// A workspace whose server has the game 1.21.130, with LeviLamina 2.0.0 for it and a package
  /// that depends on the game by depKey and on LeviLamina.
  private static WorkspaceHarness GameWorkspace(string depKey) {
    WorkspaceHarness ws = new() {
      ServerBuilds = """{ "server/win-x64": ["1.21.130.4"], "server/linux-x64": ["1.21.130.4"] }""",
    };
    foreach (string directory in (string[])["bin-win", "bin-linux"]) {
      ws.AddDownload(
          $"https://www.minecraft.net/bedrockdedicatedserver/{directory}/bedrock-server-1.21.130.4.zip",
          WorkspaceHarness.Zip(new() { ["bedrock_server.exe"] = "server" }));
    }

    ws.AddTag(LeviLamina, "2.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(LeviLamina, "2.0.0",
          """ "deps": { "github.com/LiteLDev/bds": "1.21.130" }, """
          + WorkspaceHarness.SelfAsset("loader.exe", "bedrock_server_mod.exe")),
      ["loader.exe"] = "LeviLamina 2.0.0",
    });
    ws.AddTag(Pack, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(Pack, "1.0.0",
          $$""" "deps": { "{{depKey}}": "1.21.130", "LeviLamina": "*" }, """
          + WorkspaceHarness.SelfAsset("pack.txt", "pack.txt")),
      ["pack.txt"] = "pack",
    });
    return ws;
  }

  [Theory]
  [InlineData("minecraft")]
  [InlineData("github.com/LiteLDev/minecraft")]
  [InlineData("bds")]
  public async Task Install_DryRun_PlansTheGameWithoutAskingTheHost(string depKey) {
    // Arrange
    WorkspaceHarness ws = GameWorkspace(depKey);

    // Act
    await ws.Service.Install([Pack], new OperationOptions(DryRun: true));

    // Assert: the plan names the game and LeviLamina; the host installs nothing yet; no
    // repository of the game is read, and the versions of LeviLamina come from the catalogue.
    Assert.Contains(ws.Infos,
        i => i.StartsWith($"Dry run: would install the game {VirtualGame.Id} 1.21.130"));
    Assert.Contains(ws.Infos, i => i.StartsWith("Dry run: would install LeviLamina 2.0.0"));
    Assert.Empty(ws.Games.Calls);
    Assert.DoesNotContain(ws.Git.ListedRefs, r => r.Contains("/minecraft", StringComparison.Ordinal)
        || r.Contains("/bds", StringComparison.Ordinal));
    Assert.DoesNotContain(ws.Git.ListedRefs,
        r => r.Contains("LeviLamina", StringComparison.Ordinal) && r.EndsWith(" refs/tags/v"));
    Assert.False(ws.Fs.File.Exists(ws.LockPath));
  }

  [Theory]
  [InlineData("minecraft", "")]
  [InlineData("bds#linux", "linux")]
  public async Task Install_GameDependency_TheHostInstallsItAndTheStateFileRecordsIt(
      string depKey, string hint) {
    // Arrange: the build linux has no LeviLamina, so the package of the build linux depends on
    // the game alone.
    WorkspaceHarness ws = GameWorkspace(depKey);
    if (hint == VirtualGame.LinuxBuild) {
      ws.AddTag(Pack, "1.0.0", new() {
        ["lip.toml"] = WorkspaceHarness.LipToml(Pack, "1.0.0",
            $$""" "deps": { "{{depKey}}": "1.21.130" }, """
            + WorkspaceHarness.SelfAsset("pack.txt", "pack.txt")),
        ["pack.txt"] = "pack",
      });
    }

    // Act
    await ws.Service.Install([Pack], _accept);

    // Assert: the host was asked once, with the build hint; the state file records the game
    // as its "game", not as a package.
    // The setup names the Windows server as github.com/LiteLDev/bds, the build windows.
    Assert.Equal([$"install 1.21.130 {(hint == "" ? VirtualGame.WindowsBuild : hint)}"],
        ws.Games.Calls);
    using JsonDocument state = JsonDocument.Parse(ws.Fs.File.ReadAllText(ws.LockPath));
    JsonElement game = state.RootElement.GetProperty("game");
    Assert.Equal("1.21.130", game.GetProperty("version").GetString());
    Assert.Equal(hint, game.GetProperty("build").GetString());
    Assert.DoesNotContain(state.RootElement.GetProperty("packages").EnumerateArray(),
        p => VirtualGame.Is(p.GetProperty("manifest").GetProperty("id").GetString()!));
    Assert.True(ws.Exists("pack.txt"));
  }

  [Fact]
  public async Task Install_GameWithoutBuildHint_IsTheBuildOfTheWorkspace_AndAnotherBuildReplacesIt() {
    // Arrange: the Linux server 1.21.0, and a package that needs the game by its canonical id,
    // which names no build.
    WorkspaceHarness ws = new() {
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
          """ "deps": { "minecraft": "1.21.0" }, """
          + WorkspaceHarness.SelfAsset("needs.txt", "needs.txt")),
      ["needs.txt"] = "needs",
    });
    await ws.Service.Install([$"{VirtualGame.LegacyId}#linux@1.21.0"], _accept);

    // Act
    await ws.Service.Install(["example.com/needs"], _accept);
    await ws.Service.Install([$"{VirtualGame.LegacyId}#windows@1.21.0"], _accept);

    // Assert: the Linux server satisfies the package; the build windows of the same version
    // then replaces it.
    Assert.True(ws.Exists("needs.txt"));
    Assert.Equal(["install 1.21.0 linux", "install 1.21.0 windows"], ws.Games.Calls);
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
  public async Task Uninstall_TheGame_TheHostUninstallsItAfterThePackages() {
    // Arrange
    WorkspaceHarness ws = GameWorkspace("minecraft");
    await ws.Service.Install([Pack], _accept);
    ws.Games.Calls.Clear();

    // Act
    await ws.Service.Uninstall([Pack, LeviLamina, VirtualGame.Id], _accept);

    // Assert
    Assert.Equal(["uninstall"], ws.Games.Calls);
    Assert.False(ws.Exists("pack.txt"));
    using JsonDocument state = JsonDocument.Parse(ws.Fs.File.ReadAllText(ws.LockPath));
    Assert.False(state.RootElement.TryGetProperty("game", out _));
  }

  [Fact]
  public async Task List_GameTheHostReports_IsTheGameOfTheWorkspace() {
    // Arrange: the state file records 1.21.0, the host has 1.21.130.
    WorkspaceHarness ws = new(withGame: true);
    await ws.Games.InstallAsync(ws.Root, Semver.SemVersion.Parse("1.21.130"), "", null, TestContext.Current.CancellationToken);

    // Act
    IReadOnlyList<InstalledPackage> packages = await ws.Service.List();

    // Assert
    InstalledPackage game = Assert.Single(packages);
    Assert.Equal((VirtualGame.Id, "1.21.130"), (game.Identity, game.Version));
  }

  [Fact]
  public async Task LockStore_LegacyGamePackage_IsReadAsTheGameAndWrittenAsIt() {
    // Arrange: the package of github.com/LiteLDev/bds that an earlier lip recorded.
    WorkspaceHarness ws = new(withGame: true);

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
        new LockedGame { Version = WorkspaceHarness.GameVersion, Build = "", Explicit = true },
        written.Game);
    Assert.Equal(
        read.Packages.Select(p => (p.Id, p.Version, p.Source, p.Explicit)),
        LockStore.FromFile(written).Packages.Select(p => (p.Id, p.Version, p.Source, p.Explicit)));
  }

  #endregion

  #region Version lists

  /// An archive provider over the fake remote of a harness whose catalogue of levimc.org holds
  /// the files given by id, read through a ModCatalogClient; urls records what it reads.
  private static ArchiveProvider CatalogProvider(
      WorkspaceHarness ws, Dictionary<string, string> files, List<string> urls,
      int status = 404) {
    ModCatalogClient client = new(fetch: (url, _, _, _) => {
      urls.Add(url);
      string id = url[ModCatalogClient.BaseUrl.Length..^"/index.json".Length];
      return Task.FromResult(files.TryGetValue(id, out string? body)
          ? new CatalogResponse(200, body)
          : new CatalogResponse(status));
    });
    return new ArchiveProvider(
        ws.Git, ws.Cache, ws.Fs, ws.Downloader.Object,
        readCatalogVersions: ArchiveProvider.CatalogVersionReader(client));
  }

  [Fact]
  public async Task ListVersions_LiteLDev_AreThoseOfItsCatalogueFileInItsOrder() {
    // Arrange: tags that the file does not list are not versions.
    WorkspaceHarness ws = new();
    ws.Git.AddTag(LeviLamina, "v9.9.9", new() { ["x"] = "x" });
    List<string> urls = [];
    ArchiveProvider provider = CatalogProvider(ws, new() {
      [LeviLamina] = """
          { "id": "github.com/LiteLDev/LeviLamina", "versions": [
            { "version": "1.1.0-rc.1" }, { "version": "1.0.0" }, { "version": "1.2.0" } ] }
          """,
    }, urls);

    // Act
    IReadOnlyList<SpecVersion> versions = await provider.ListVersions(LeviLamina);

    // Assert
    Assert.Equal(["1.1.0-rc.1", "1.0.0", "1.2.0"], versions.Select(v => v.Version.ToString()));
    Assert.Equal(["v1.1.0-rc.1", "v1.0.0", "v1.2.0"], versions.Select(v => v.Tag));
    Assert.Equal([$"{ModCatalogClient.BaseUrl}{LeviLamina}/index.json"], urls);
    Assert.Empty(ws.Git.ListedRefs);
  }

  [Fact]
  public async Task ListVersions_LiteLDevWithoutCatalogueFile_HasNoneAndReadsNoRepository() {
    // Arrange
    WorkspaceHarness ws = new();
    ws.Git.AddTag("github.com/LiteLDev/NoSuchMod", "v1.0.0", new() { ["x"] = "x" });
    List<string> urls = [];
    ArchiveProvider provider = CatalogProvider(ws, [], urls);

    // Act
    IReadOnlyList<SpecVersion> versions =
        await provider.ListVersions("github.com/LiteLDev/NoSuchMod");

    // Assert
    Assert.Empty(versions);
    Assert.Single(urls);
    Assert.Empty(ws.Git.ListedRefs);
  }

  [Fact]
  public async Task ListVersions_CatalogueUnavailable_Fails() {
    // Arrange
    WorkspaceHarness ws = new();
    ArchiveProvider provider = CatalogProvider(ws, [], [], status: 503);

    // Act / Assert
    await Assert.ThrowsAsync<ArchiveUnavailableException>(
        () => provider.ListVersions(LeviLamina));
    Assert.Empty(ws.Git.ListedRefs);
  }

  [Theory]
  [InlineData("github.com/GroupMountain/FuckNetherHeight")]
  [InlineData("github.com/LiteLDev/LeviLamina/sub")]
  public async Task ListVersions_OtherOwner_AreItsVersionTags(string spec) {
    // Arrange
    WorkspaceHarness ws = new();
    ws.Git.AddTag(spec, "v1.0.0", new() { ["x"] = "x" });
    List<string> urls = [];
    ArchiveProvider provider = CatalogProvider(ws, new() { [spec] = """{ "versions": [] }""" }, urls);

    // Act
    IReadOnlyList<SpecVersion> versions = await provider.ListVersions(spec);

    // Assert
    Assert.Equal(["1.0.0"], versions.Select(v => v.Version.ToString()));
    Assert.Empty(urls);
    Assert.NotEmpty(ws.Git.ListedRefs);
  }

  #endregion

  #region Operations

  [Fact]
  public async Task Plan_Install_IsTheStateFileTheInstallWouldWrite_WithoutChanges() {
    // Arrange
    WorkspaceHarness ws = GameWorkspace("minecraft");

    // Act
    IReadOnlyList<InstalledPackage> plan = await ws.Service.Plan(false, [Pack], _accept);

    // Assert
    Assert.Equal(
        [(Pack, "1.0.0"), (LeviLamina, "2.0.0"), (VirtualGame.Id, "1.21.130")],
        plan.Select(p => (p.Identity, p.Version)).OrderBy(p => p.Identity, StringComparer.Ordinal));
    Assert.Empty(ws.Games.Calls);
    Assert.False(ws.Fs.File.Exists(ws.LockPath));
  }

  [Fact]
  public async Task Install_NoDependencies_InstallsThePackageAlone() {
    // Arrange: the workspace has the game, but not LeviLamina.
    WorkspaceHarness ws = GameWorkspace("minecraft");
    await ws.Games.InstallAsync(ws.Root, Semver.SemVersion.Parse("1.21.130"), "", null, TestContext.Current.CancellationToken);

    // Act
    await ws.Service.Install([Pack], _accept with { NoDependencies = true });

    // Assert
    Assert.True(ws.Exists("pack.txt"));
    Assert.False(ws.Exists("bedrock_server_mod.exe"));
    Assert.DoesNotContain(await ws.Service.List(), p => p.Identity == LeviLamina);
    Assert.NotEmpty(ws.Warnings);
  }

  [Fact]
  public async Task HasJournalAndRecover_WithoutInterruptedOperation_AreFalse() {
    // Arrange
    WorkspaceHarness ws = new();

    // Act / Assert
    Assert.False(ws.Service.HasJournal());
    Assert.False(await ws.Service.Recover(TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task ImportLocalModThenRelease_CopiesTheFolderAndOwnsNothing() {
    // Arrange
    WorkspaceHarness ws = new(withGame: true);
    string source = ws.Fs.Path.Join(ws.Root, "..", "incoming");
    ws.Fs.AddFile(ws.Fs.Path.Join(source, "manifest.json"), new("{}"));
    ws.Fs.AddFile(ws.Fs.Path.Join(source, "Mine.dll"), new("dll"));

    // Act
    bool imported = await ws.Service.ImportLocalMod(
        "Mine", source, _ => true, TestContext.Current.CancellationToken);
    bool released = await ws.Service.ReleaseLocalMod(
        "Mine", TestContext.Current.CancellationToken);

    // Assert
    Assert.True(imported);
    Assert.True(released);
    Assert.Equal("dll", ws.Fs.File.ReadAllText(ws.Path("mods/Mine/Mine.dll")));
    Assert.False(await ws.Service.ImportLocalMod(
        "../x", source, _ => true, TestContext.Current.CancellationToken));
  }

  #endregion
}
