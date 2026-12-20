using System.Text.Json;

namespace Lip.Sdk.Tests.Acceptance;

/// Packages of LiteLDev are packages like any other (D5′ of the SDK alignment;
/// protocol/lip-package.7.scd, "Resolution"): their versions and archives come from their source,
/// the version tags of their repository, as for third-party packages, and LeviLamina has no
/// special case in resolution. Only the versions of the game come from levimc.org
/// (VirtualDependencyTests, GameVersionRuleTests). The catalogue may list versions for user
/// interfaces, but resolution never reads it.
public sealed class LiteLDevPackageTests : IDisposable {
  private const string LeviLamina = "github.com/LiteLDev/LeviLamina";

  private readonly RecordingNetwork _net = new();
  private readonly AcceptanceWorkspace _ws = new();

  public LiteLDevPackageTests() {
    _net.ServeServerBuilds(File.ReadAllText(Conformance.PathOf("server", "bds-versions.json")));
    // The catalogue serves its files; resolution does not read them.
    _net.ServeCatalogueFile(LeviLamina);
    _net.ServeCatalogueFile("github.com/LiteLDev/mimalloc");
  }

  public void Dispose() => _net.Dispose();

  private async Task AssertTagsListed(string repository) =>
      Assert.True(
          (await _net.VersionListings(repository)).Count > 0,
          $"The tags of {repository} were not listed:\n{string.Join("\n", _net.Requests)}");

  [Theory]
  [InlineData(LeviLamina)]
  [InlineData("github.com/LiteLDev/mimalloc")]
  [InlineData("github.com/example/mod")]
  public async Task PackageVersions_AnyId_ListsTheTagsOfItsRepository(string id) {
    // Act: the repository does not exist on the test network.
    await Record.ExceptionAsync(() => _ws.Client.PackageVersions(id));

    // Assert
    await AssertTagsListed(id);
  }

  /// A dependency on a LiteLDev package, by its short key or by its id, is resolved from the
  /// tags of its repository.
  [Theory]
  [InlineData("LeviLamina")]
  [InlineData(LeviLamina)]
  [InlineData("CrashLogger")]
  public async Task Install_DryRun_DependencyOnLiteLDevPackage_ListsItsTags(string key) {
    // Arrange
    _ws.AddGame("1.26.60");
    string package = _ws.AddPackage(
        "pkg", "example.com/mod", JsonSerializer.Serialize(new Dictionary<string, string> {
          [key] = "*",
        }));

    // Act: the repositories are not on the test network.
    await Record.ExceptionAsync(() => _ws.Client.Install(
        [package], dryRun: true, cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    await AssertTagsListed(key.Contains('/') ? key : $"github.com/LiteLDev/{key}");
  }

  /// lip install with a package argument of a LiteLDev package, short or not.
  [Theory]
  [InlineData("LeviLamina")]
  [InlineData(LeviLamina)]
  public async Task Install_DryRun_LiteLDevPackageArgument_ListsItsTags(string argument) {
    // Arrange: the game that the newest LeviLamina of the catalogue is for.
    _ws.AddGame("1.26.60");

    // Act
    await Record.ExceptionAsync(() => _ws.Client.Install(
        [argument], dryRun: true, cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    await AssertTagsListed(LeviLamina);
  }

  /// LeviLamina has no special case: resolving a dependency on it in a workspace that has its
  /// game reads no file of the catalogue.
  [Fact]
  public async Task Install_DryRun_DependencyOnLeviLamina_ReadsNoCatalogueFile() {
    // Arrange
    _ws.AddGame("1.26.60");
    string package = _ws.AddPackage("pkg", "example.com/mod", $$"""{ "{{LeviLamina}}": "*" }""");

    // Act
    await Record.ExceptionAsync(() => _ws.Client.Install(
        [package], dryRun: true, cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    Assert.DoesNotContain(
        _net.Urls, url => url.StartsWith(RecordingNetwork.Mods, StringComparison.Ordinal));
  }

  /// lip update of a LiteLDev package learns its newest version from its tags.
  [Fact]
  public async Task Update_DryRun_LiteLDevPackage_ListsItsTags() {
    // Arrange: mimalloc 0.0.1 installed explicitly, with no file.
    const string id = "github.com/LiteLDev/mimalloc";
    _ws.AddGame("1.21.0", packages: $$"""
        { "manifest": { "format": 4, "id": "{{id}}", "version": "0.0.1",
            "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } },
          "variant": "", "explicit": true, "ref": "{{id}}", "files": [] }
        """);

    // Act
    await Record.ExceptionAsync(() => _ws.Client.Update(
        [id], dryRun: true, cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    await AssertTagsListed(id);
  }

  /// The game is no package of any repository: its versions are never listed from one (D3′).
  [Theory]
  [InlineData("github.com/LiteLDev/bds")]
  [InlineData("github.com/LiteLDev/minecraft")]
  public async Task PackageVersions_Game_ListsNoTags(string id) {
    // Act
    await Record.ExceptionAsync(() => _ws.Client.PackageVersions(id));

    // Assert
    foreach (string repository in RecordingNetwork.GameRepositories) {
      Assert.False(_net.Contacted(repository), string.Join("\n", _net.Requests));
    }
  }
}
