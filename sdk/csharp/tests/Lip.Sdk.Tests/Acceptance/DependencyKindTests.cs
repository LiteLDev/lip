using System.Text.Json;
using Lip.Sdk.Mcmod;

namespace Lip.Sdk.Tests.Acceptance;

/// How a key of deps is classified (D3 of the SDK alignment; prot/lip-package.7.scd,
/// "Dependency kinds"; prot/lip.toml.5.scd, "Keys"): fake (@modpack), short (no '/', for
/// github.com/LiteLDev/&lt;key&gt;), virtual (minecraft, bds; VirtualDependencyTests) and normal.
/// Observed through the requests that a dry run of lip install makes.
public sealed class DependencyKindTests : IDisposable {
  private readonly RecordingNetwork _net = new();
  private readonly AcceptanceWorkspace _ws = new();

  public DependencyKindTests() {
    _net.ServeServerBuilds(File.ReadAllText(Conformance.PathOf("server", "bds-versions.json")));
    _ws.AddGame("1.21.0");
  }

  public void Dispose() => _net.Dispose();

  private Task<OperationResult> PlanPackageNeeding(Dictionary<string, string> deps) =>
      _ws.Client.Install(
          [_ws.AddPackage("pkg", "example.com/pack", JsonSerializer.Serialize(deps))],
          dryRun: true,
          cancellationToken: TestContext.Current.CancellationToken);

  /// @modpack is fake: it marks the package as a modpack, which names its game, and is never
  /// resolved. Readers accept the game written as bds.
  [Fact]
  public async Task Fake_Modpack_IsNeverResolved() {
    // Act
    OperationResult result = await PlanPackageNeeding(new() {
      ["@modpack"] = "*",
      ["github.com/LiteLDev/bds"] = "1.21.0",
    });

    // Assert
    Assert.True(result.Changes);
    AssertNoRequestFor("@modpack");
  }

  /// Writers write the game of a modpack as minecraft (D3), which readers accept.
  [Theory(Skip = "pending U4: a modpack names its game as github.com/LiteLDev/minecraft (D3);"
      + " on main it must name github.com/LiteLDev/bds")]
  [InlineData("minecraft")]
  [InlineData("github.com/LiteLDev/minecraft")]
  public async Task Fake_ModpackForMinecraft_IsNeverResolved(string game) {
    // Act
    OperationResult result = await PlanPackageNeeding(new() {
      ["@modpack"] = "*",
      [game] = "1.21.0",
    });

    // Assert
    Assert.True(result.Changes);
    AssertNoRequestFor("@modpack");
  }

  private void AssertNoRequestFor(string key) {
    Assert.DoesNotContain(_net.Urls, url => url.Contains(key, StringComparison.Ordinal)
        || url.Contains(Uri.EscapeDataString(key), StringComparison.Ordinal));
    foreach (string repository in RecordingNetwork.GameRepositories) {
      Assert.False(_net.Contacted(repository), string.Join("\n", _net.Requests));
    }
  }

  /// @modpack has the value "*" only; any other key starting with '@' is not valid.
  [Theory]
  [InlineData("@modpack", "1.0.0")]
  [InlineData("@other", "*")]
  public async Task Fake_OtherValueOrKey_IsNotValid(string key, string range) {
    // Act & Assert
    await Assert.ThrowsAnyAsync<Exception>(() => PlanPackageNeeding(new() { [key] = range }));
    AssertNoRequestFor(key);
  }

  /// A key without '/' stands for github.com/LiteLDev/&lt;key&gt;, its variant kept: the package
  /// is looked for there, wherever its versions come from (D5), and nowhere else.
  [Theory]
  [InlineData("SomeMod", "github.com/LiteLDev/SomeMod")]
  [InlineData("SomeMod#client", "github.com/LiteLDev/SomeMod")]
  public async Task Short_Key_IsTheLiteLDevRepositoryOfThatName(string key, string id) {
    // Act: the package does not exist on the test network.
    await Record.ExceptionAsync(() => PlanPackageNeeding(new() { [key] = "*" }));

    // Assert
    Assert.True(_net.Contacted(id), string.Join("\n", _net.Requests));
    Assert.All(_net.Urls, url => Assert.Contains(id, url, StringComparison.OrdinalIgnoreCase));
  }

  /// Any other key is normal: an id outside github.com/LiteLDev/ is resolved from the version
  /// tags of its repository, not from the catalogue.
  [Fact]
  public async Task Normal_Key_IsResolvedFromItsRepository() {
    // Act
    await Record.ExceptionAsync(() => PlanPackageNeeding(new() { ["example.com/lib"] = "*" }));

    // Assert
    Assert.NotEmpty(await _net.VersionListings("example.com/lib"));
    Assert.DoesNotContain(
        _net.Urls, url => url.StartsWith(RecordingNetwork.Mods, StringComparison.Ordinal));
  }
}
