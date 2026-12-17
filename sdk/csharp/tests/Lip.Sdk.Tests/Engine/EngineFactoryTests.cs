using System.Text;
using Lip.Sdk.Engine;
using Lip.Sdk.Host;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Install;
using Moq;
using GameVersion = Lip.Sdk.Versions.GameVersion;
using OperationOptions = Lip.Sdk.Engine.OperationOptions;

namespace Lip.Sdk.Tests.Engine;

/// The module engine (prot/lip-sdk.3.scd, "engine"): opening an engine, reading and keeping
/// local content, the directories of Bedrock content, and the confirmer of an unattended host,
/// on a workspace in a temporary directory.
public sealed class EngineFactoryTests : IDisposable {
  private const string PackId = "0b1e9f2a-4c3d-4e5f-8a9b-0c1d2e3f4a5b";

  private readonly string _root =
      Path.Join(Path.GetTempPath(), "lip-engine-" + Guid.NewGuid().ToString("N"));

  private readonly string _incoming;

  public EngineFactoryTests() {
    _incoming = _root + "-incoming";
    Directory.CreateDirectory(_root);
    Directory.CreateDirectory(_incoming);
  }

  public void Dispose() {
    foreach (string directory in (string[])[_root, _incoming]) {
      if (Directory.Exists(directory)) {
        Directory.Delete(directory, recursive: true);
      }
    }
  }

  /// A host whose game provider reports the game Game in every workspace, and installs none.
  private static HostServices Host() => new(
      TestEnvironment.Instance,
      GameProvider: new InstalledGame(),
      CommandRunner: Mock.Of<ICommandRunner>());

  private static readonly GameVersion Game = new("1.21.130.4", "1.21.130", "1.21.130-patch.4", "");

  private sealed class InstalledGame : IGameProvider {
    public Task<GameVersion?> InstalledAsync(string workspace, CancellationToken cancellationToken) =>
        Task.FromResult<GameVersion?>(Game);

    public Task InstallAsync(
        string workspace, GameVersion version, string build, IReporter progress,
        CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The tests install no game.");
  }

  private string Pack() {
    string pack = Path.Join(_incoming, "My Pack");
    Directory.CreateDirectory(pack);
    File.WriteAllText(Path.Join(pack, "manifest.json"), $$"""
        { "format_version": 2,
          "header": { "uuid": "{{PackId}}", "version": [1, 2, 0], "name": "P" },
          "modules": [ { "type": "resources", "uuid": "1b1e9f2a-4c3d-4e5f-8a9b-0c1d2e3f4a5b",
            "version": [1, 2, 0] } ] }
        """);
    File.WriteAllText(Path.Join(pack, "pack_icon.png"), "icon");
    return pack;
  }

  [Fact]
  public void Open_SideNeitherServerNorClient_ThrowsInvalidArgument() {
    LipException ex = Assert.Throws<LipException>(
        () => EngineFactory.Open(_root, new EngineOptions("desktop", "win-x64"), Host()));
    Assert.Equal(ErrorCodes.PkgInvalidArgument, ex.Code);
  }

  [Fact]
  public void Open_GithubProxyNotAUrl_ThrowsInvalidGithubProxy() {
    LipException ex = Assert.Throws<LipException>(() => EngineFactory.Open(
        _root, EngineOptions.Server with { GithubProxy = "not a url" }, Host()));
    Assert.Equal(ErrorCodes.PkgInvalidGithubProxy, ex.Code);
  }

  [Fact]
  public async Task Unattended_LetsHooksRun_AndNeverTheGame() {
    // prot/lip-sdk.3.scd, "Unattended hosts"
    Unattended confirmer = new();
    GameVersion game = new("1.21.130.4", "1.21.130", "1.21.130-patch.4", "windows");

    Assert.True(await confirmer.ConfirmHooksAsync([], TestContext.Current.CancellationToken));
    Assert.False(await confirmer.ConfirmGameAsync(
        null, game, TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task ReadLocalStoreInstall_PackOfAClient_GoesToTheGameDataOfTheLayout() {
    // Arrange
    Lip.Sdk.Engine.Engine engine = EngineFactory.Open(
        _root,
        new EngineOptions("client", "win-x64") {
          BedrockLayout = BedrockLayout.GameData("games/com.mojang"),
        },
        Host());
    CancellationToken cancel = TestContext.Current.CancellationToken;

    // Act
    LocalPackage package = await EngineFactory.ReadLocalAsync(Pack(), "client", "win-x64", cancel);
    string stored = await engine.StoreAsync(package, cancel);
    await engine.InstallAsync([stored], new OperationOptions(), cancel);

    // Assert
    Assert.Equal($"levimc.internal/mcpack/{PackId}", package.Id);
    Assert.Equal("1.2.0", package.Version);
    Assert.Equal("My Pack", package.Name);
    Assert.Equal("mcpack", package.Type);
    Assert.Contains("\"client\"", Encoding.UTF8.GetString(package.Manifest), StringComparison.Ordinal);
    Assert.Equal(Path.Join(_root, ".lip", "local"), Path.GetDirectoryName(stored));
    Assert.True(File.Exists(Path.Join(
        _root, "games", "com.mojang", "resource_packs", PackId, "pack_icon.png")));
    Assert.False(Directory.Exists(Path.Join(_root, "resource_packs")));
    Lip.Sdk.Engine.InstalledPackage installed =
        Assert.Single(await engine.PackagesAsync(cancel), p => !VirtualGame.Is(p.Id));
    Assert.Equal(package.Id, installed.Id);
    Assert.True(installed.Explicit);
    Assert.Contains($"{package.Id}@1.2.0", (await engine.ListAsync(cancel)).Explicit);
    Assert.Equal(Game, await engine.GameAsync(cancel));
  }

  [Fact]
  public async Task Install_PackWithoutAPlaceForBedrockContent_FailsAndChangesNothing() {
    // Arrange
    Lip.Sdk.Engine.Engine engine = EngineFactory.Open(
        _root,
        new EngineOptions("client", "win-x64") {
          BedrockLayout = BedrockLayout.Unavailable("the instance has no game data"),
        },
        Host());
    CancellationToken cancel = TestContext.Current.CancellationToken;
    LocalPackage package = await EngineFactory.ReadLocalAsync(Pack(), "client", "win-x64", cancel);
    string stored = await engine.StoreAsync(package, cancel);

    // Act & Assert
    McmodInstallException ex = await Assert.ThrowsAsync<McmodInstallException>(
        () => engine.InstallAsync([stored], new OperationOptions(), cancel));
    Assert.Contains("the instance has no game data", ex.Message, StringComparison.Ordinal);
    Assert.DoesNotContain(await engine.PackagesAsync(cancel), p => p.Id == package.Id);
  }

  [Fact]
  public async Task ReadLocal_LeviMCPackage_IsNoContent() {
    // Arrange
    string package = Path.Join(_incoming, "package");
    Directory.CreateDirectory(package);
    File.WriteAllText(Path.Join(package, "lip.toml"), "format = 4");

    // Act & Assert
    await Assert.ThrowsAsync<ArchiveUnavailableException>(() => EngineFactory.ReadLocalAsync(
        package, "server", "win-x64", TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task ImportLocalModThenRelease_WithoutAConfirmer_InstallsAndUninstallsTheMod() {
    // Arrange: a host without a confirmer is unattended.
    string mod = Path.Join(_incoming, "Mine");
    Directory.CreateDirectory(mod);
    File.WriteAllText(Path.Join(mod, "manifest.json"), """{ "name": "Mine", "version": "1.0.0" }""");
    File.WriteAllText(Path.Join(mod, "Mine.dll"), "dll");
    Lip.Sdk.Engine.Engine engine = EngineFactory.Open(
        _root, new EngineOptions("client", "win-x64"), Host());
    CancellationToken cancel = TestContext.Current.CancellationToken;

    // Act
    string identity = await engine.ImportLocalModAsync(mod, cancel);
    bool installed = File.Exists(Path.Join(_root, "mods", "Mine", "Mine.dll"));
    await engine.ReleaseLocalModAsync(identity, cancel);

    // Assert
    Assert.Equal("levimc.internal/mcmod/Mine", identity);
    Assert.True(installed);
    Assert.False(File.Exists(Path.Join(_root, "mods", "Mine", "Mine.dll")));
    Assert.DoesNotContain(await engine.PackagesAsync(cancel), p => p.Identity == identity);
  }
}
