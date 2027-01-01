using System.IO.Abstractions.TestingHelpers;
using Lip.Sdk.Internal.Mcmod;
using Lip.Sdk.Internal.Storage;

namespace Lip.Sdk.Tests.Mcmod;

/// The build of the game of a workspace, as lip run chooses the server by it
/// (protocol/lip-run.1.scd; protocol/lip-package.7.scd, "The game").
public class GameBuildTests {
  [Theory]
  // A state file of lip before the game record: the server package, by its variant.
  [InlineData("""{ "format": 4, "side": "server", "platform": "win-x64", "packages": [ { "manifest": { "format": 4, "id": "github.com/LiteLDev/bds", "version": "1.0.0", "variants": { "linux": [ { "side": "server", "platform": "win-x64" } ] } }, "variant": "linux", "explicit": true, "ref": "github.com/LiteLDev/bds", "files": [] } ] }""", GameBuild.Linux)]
  [InlineData("""{ "format": 4, "side": "server", "platform": "win-x64", "packages": [ { "manifest": { "format": 4, "id": "github.com/LiteLDev/bds", "version": "1.0.0", "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } }, "variant": "", "explicit": true, "ref": "github.com/LiteLDev/bds", "files": [] } ] }""", GameBuild.Windows)]
  // The game record.
  [InlineData("""{ "format": 4, "side": "server", "platform": "win-x64", "packages": [], "game": { "build": "1.21.130.4", "build_hint": "linux" } }""", GameBuild.Linux)]
  [InlineData("""{ "format": 4, "side": "server", "platform": "win-x64", "packages": [], "game": { "build": "1.21.130.4", "build_hint": "windows" } }""", GameBuild.Windows)]
  internal async Task BuildOf_TheGameOfAStateFile(string state, GameBuild expected) {
    // Arrange
    MockFileSystem fs = new();
    string root = fs.Path.GetFullPath("ws");
    fs.AddFile(fs.Path.Join(root, ".lip", "state.json"), new MockFileData(state));

    // Act
    LockFile? lockFile = await new LockStore(fs).Load(root);

    // Assert
    LockedPackage game = Assert.IsType<LockedPackage>(GameSetup.Game(lockFile));
    Assert.Equal(expected, GameSetup.BuildOf(game));
  }
}
