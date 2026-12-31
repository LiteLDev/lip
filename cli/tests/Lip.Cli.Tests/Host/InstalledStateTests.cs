using System.IO.Abstractions.TestingHelpers;
using Lip.Cli.Host;
using Lip.Cli.Tests.Infrastructure;
using Lip.Cli.Tests.Tui;
using Lip.Sdk;
using Lip.Sdk.Engine;
using Lip.Sdk.Infrastructure;
using Moq;
using IFileDownloader = Lip.Cli.Infrastructure.IFileDownloader;
using IUserInteraction = Lip.Cli.Infrastructure.IUserInteraction;

namespace Lip.Cli.Tests.Host;

/// What the interface reads of a workspace in one read of its state file is what the engine
/// tells (protocol/lip-sdk.3.scd, "engine").
public sealed class InstalledStateTests {
  private const string State = """
      { "format": 4, "side": "server", "platform": "win-x64",
        "game": { "build": "1.26.60.6", "build_hint": "linux" },
        "packages": [
          { "manifest": { "format": 4, "id": "example.com/lib", "version": "2.0.0",
              "info": { "name": "Lib", "description": "A library", "tags": ["a", "b"] },
              "variants": { "lua": [ { "side": "server", "platform": "win-x64" } ] } },
            "variant": "lua", "explicit": false, "ref": "example.com/lib#lua",
            "commit": "0123456789abcdef0123456789abcdef01234567", "files": ["lib.txt"] },
          { "manifest": { "format": 4, "id": "example.com/mod", "version": "1.0.0-rc.1",
              "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } },
            "variant": "", "explicit": true, "ref": "https://example.com/mod.zip",
            "files": [], "asset_data": { "mcmod": { "mods": ["Mod"] } } } ] }
      """;

  private readonly RecordingFileSystem _fs = new();
  private readonly string _root;
  private readonly LipWorkspace _client;

  public InstalledStateTests() {
    _root = _fs.Path.GetFullPath("ws");
    _fs.Directory.CreateDirectory(_root);
    IUserInteraction ui = Mock.Of<IUserInteraction>();
    _client = TuiHarness.CreateWorkspace(
        _fs, ui, null, _root,
        gameProvider: new BdsGameProvider(_fs, ui, Mock.Of<IFileDownloader>()));
  }

  private void Write(string state) =>
      _fs.Inner.AddFile(_fs.Path.Join(_root, ".lip", "state.json"), new MockFileData(state));

  private static string Describe(InstalledPackage p) => string.Join('|',
      p.Identity, p.Id, p.Variant, p.Version, p.Name, p.Description, p.Logo,
      string.Join(',', p.Tags), p.Explicit, p.Ref, string.Join(',', p.Files),
      p.AssetData is null ? "" : string.Join(',', p.AssetData.Select(a => $"{a.Key}={a.Value}")));

  [Theory]
  [InlineData(State)]
  [InlineData(TuiHarness.StateWithGame)]
  [InlineData("""{ "format": 4, "side": "server", "platform": "win-x64", "packages": [] }""")]
  [InlineData(null)]
  public async Task ReadInstalled_IsWhatTheEngineTells(string? state) {
    if (state is not null) {
      Write(state);
    }

    CancellationToken token = TestContext.Current.CancellationToken;
    using (SdkTestHooks.Use(_fs)) {
      Engine engine = await _client.OpenEngineAsync(token);
      GameVersion? game = await engine.GameAsync(token);
      IReadOnlyList<InstalledPackage> packages = await engine.PackagesAsync(token);
      _fs.Clear();

      InstalledState installed = await _client.ReadInstalledAsync(withState: true, token);

      Assert.Equal(game, installed.Game);
      Assert.Equal(
          packages.Where(p => !GameSetup.IsGameId(p.Id)).Select(Describe),
          installed.Packages.Select(Describe));
      Assert.Equal(state is null ? 0 : 1, _fs.ReadsOf(".lip/state.json"));
      Assert.Equal(state is null, installed.State is null);
    }
  }

  [Theory]
  [InlineData("{ not json")]
  [InlineData("""{ "format": 4, "side": "client", "platform": "win-x64", "packages": [] }""")]
  public async Task ReadInstalled_UnusableState_FailsAsTheEngineDoes(string state) {
    Write(state);
    CancellationToken token = TestContext.Current.CancellationToken;
    using (SdkTestHooks.Use(_fs)) {
      Engine engine = await _client.OpenEngineAsync(token);
      LipException expected = await Assert.ThrowsAnyAsync<LipException>(async () => {
        await engine.GameAsync(token);
        await engine.PackagesAsync(token);
      });

      LipException actual = await Assert.ThrowsAnyAsync<LipException>(
          () => _client.ReadInstalledAsync(cancellationToken: token));
      Assert.Equal(expected.Message, actual.Message);
    }
  }
}
