using System.Text.Json;
using Lip.Sdk.Mcmod;

namespace Lip.Sdk.Tests.Acceptance;

/// Version lists from levimc.org only (D5 of the SDK alignment; prot/lip-package.7.scd,
/// "Resolution"): the versions of an id under github.com/LiteLDev/ are the versions[].version of
/// https://levimc.org/api/v5/mods/&lt;id&gt;/index.json, and the SDK never lists the refs or tags
/// of a LiteLDev repository to learn them. Other ids keep their git version tags.
public sealed class LiteLDevVersionListTests : IDisposable {
  private const string PendingU4 =
      "pending U4: versions of github.com/LiteLDev/* come from"
      + " levimc.org/api/v5/mods/<id>/index.json (D5); on main they are listed from git tags";

  private readonly RecordingNetwork _net = new();
  private readonly AcceptanceWorkspace _ws = new();

  public void Dispose() => _net.Dispose();

  private static string[] CatalogueVersions(string id) {
    using JsonDocument file =
        Conformance.Json(["catalog", "mods", .. id.Split('/'), "index.json"]);
    return [
      .. file.RootElement.GetProperty("versions").EnumerateArray()
          .Select(v => v.GetProperty("version").GetString()!),
    ];
  }

  private async Task AssertNoVersionListing(string repository) {
    IReadOnlyList<string> listings = await _net.VersionListings(repository);
    Assert.True(
        listings.Count == 0,
        $"The tags of {repository} were listed:\n{string.Join("\n", listings)}");
  }

  [Theory(Skip = PendingU4)]
  [InlineData("github.com/LiteLDev/LeviLamina")]
  [InlineData("github.com/LiteLDev/mimalloc")]
  public async Task PackageVersions_LiteLDevId_AreThoseOfItsFileInTheCatalogue(string id) {
    // Arrange
    _net.ServeCatalogueFile(id);

    // Act
    IReadOnlyList<Semver.SemVersion> versions = await _ws.Client.PackageVersions(id);

    // Assert
    Assert.Equal(
        CatalogueVersions(id).Order(StringComparer.Ordinal),
        versions.Select(v => v.ToString()).Order(StringComparer.Ordinal));
    Assert.True(_net.Asked($"{RecordingNetwork.Mods}{id}/index.json"));
    await AssertNoVersionListing(id);
  }

  /// An id under github.com/LiteLDev/ that the catalogue has no file for has no versions; its
  /// repository is not read instead.
  [Fact(Skip = PendingU4)]
  public async Task PackageVersions_LiteLDevIdWithoutAFile_HasNoVersions() {
    // Arrange
    const string id = "github.com/LiteLDev/NotInTheCatalogue";

    // Act
    Exception? error = await Record.ExceptionAsync(async () =>
        Assert.Empty(await _ws.Client.PackageVersions(id)));

    // Assert
    Assert.True(error is null or not Xunit.Sdk.XunitException, error?.Message);
    Assert.True(_net.Asked($"{RecordingNetwork.Mods}{id}/index.json"));
    Assert.False(_net.Contacted(id), string.Join("\n", _net.Requests));
  }

  /// Other ids keep their git version tags (D5): their repository is listed.
  [Fact]
  public async Task PackageVersions_OtherId_ListsTheTagsOfItsRepository() {
    // Arrange
    const string id = "github.com/example/mod";

    // Act: the repository does not exist on the test network.
    await Record.ExceptionAsync(() => _ws.Client.PackageVersions(id));

    // Assert
    Assert.NotEmpty(await _net.VersionListings(id));
    Assert.False(_net.Asked($"{RecordingNetwork.Mods}{id}/index.json"));
  }

  /// A dependency on a LiteLDev package, by its short key or by its id, is resolved from the
  /// versions of its file in the catalogue; its archive still comes from its source.
  [Theory(Skip = PendingU4)]
  [InlineData("LeviLamina")]
  [InlineData("github.com/LiteLDev/LeviLamina")]
  public async Task Install_DryRun_DependencyOnLiteLDevPackage_ReadsItsVersionsFromTheCatalogue(
      string key) {
    // Arrange
    const string id = "github.com/LiteLDev/LeviLamina";
    _net.ServeCatalogueFile(id);
    string package = _ws.AddPackage(
        "pkg", "example.com/mod", JsonSerializer.Serialize(new Dictionary<string, string> {
          [key] = "*",
        }));

    // Act: the archives of LeviLamina are not on the test network.
    await Record.ExceptionAsync(() => _ws.Client.Install(
        [package], dryRun: true, cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    Assert.True(_net.Asked($"{RecordingNetwork.Mods}{id}/index.json"));
    await AssertNoVersionListing(id);
  }

  /// lip install with a package argument of a LiteLDev package, short or not.
  [Theory(Skip = PendingU4)]
  [InlineData("LeviLamina")]
  [InlineData("github.com/LiteLDev/LeviLamina")]
  public async Task Install_DryRun_LiteLDevPackageArgument_ReadsItsVersionsFromTheCatalogue(
      string argument) {
    // Arrange: the game that the newest LeviLamina of the file is for.
    const string id = "github.com/LiteLDev/LeviLamina";
    _net.ServeCatalogueFile(id);
    _net.ServeServerBuilds(
        File.ReadAllText(Conformance.PathOf("server", "bds-versions.json")));
    _ws.AddGame("1.26.60");

    // Act
    await Record.ExceptionAsync(() => _ws.Client.Install(
        [argument], dryRun: true, cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    Assert.True(_net.Asked($"{RecordingNetwork.Mods}{id}/index.json"));
    await AssertNoVersionListing(id);
  }

  /// lip update of a LiteLDev package learns its newest version from the catalogue.
  [Fact(Skip = PendingU4)]
  public async Task Update_DryRun_LiteLDevPackage_ReadsItsVersionsFromTheCatalogue() {
    // Arrange: mimalloc 0.0.1 installed explicitly, with no file.
    const string id = "github.com/LiteLDev/mimalloc";
    _net.ServeCatalogueFile(id);
    _ws.AddFile(".lip/state.json", $$"""
        { "format": 4, "side": "server", "platform": "win-x64", "packages": [ {
          "manifest": { "format": 4, "id": "{{id}}", "version": "0.0.1",
            "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } },
          "variant": "", "explicit": true, "ref": "{{id}}", "files": [] } ] }
        """);

    // Act
    await Record.ExceptionAsync(() => _ws.Client.Update(
        [], dryRun: true, cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    Assert.True(_net.Asked($"{RecordingNetwork.Mods}{id}/index.json"));
    await AssertNoVersionListing(id);
  }

  /// The game is no package of any repository: its versions are never listed either way (D3, D5).
  [Theory]
  [InlineData("github.com/LiteLDev/bds")]
  [InlineData("github.com/LiteLDev/minecraft")]
  public async Task PackageVersions_Game_ListsNoTags(string id) {
    // Arrange
    _net.ServeServerBuilds(
        File.ReadAllText(Conformance.PathOf("server", "bds-versions.json")));

    // Act
    await Record.ExceptionAsync(() => _ws.Client.PackageVersions(id));

    // Assert
    foreach (string repository in RecordingNetwork.GameRepositories) {
      Assert.False(_net.Contacted(repository), string.Join("\n", _net.Requests));
    }
  }
}
