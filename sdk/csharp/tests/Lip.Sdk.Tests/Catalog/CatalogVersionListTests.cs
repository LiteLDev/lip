using System.Collections.Concurrent;
using System.Text.Json;
using Lip.Sdk.Catalog;

namespace Lip.Sdk.Tests.Catalog;

/// The versions the catalogue lists for a package, read from its file of the catalogue alone
/// (prot/lip-catalog.7.scd), and the versions of the game from its lists on levimc.org
/// (prot/lip-package.7.scd, "Game versions").
public class CatalogVersionListTests {
  /// A fetch that answers from the files of conformance/ and records every URL asked for.
  private sealed class RecordingFetch {
    public ConcurrentQueue<string> Urls { get; } = new();

    public Task<CatalogResponse> Fetch(
        string url, string? etag, string? lastModified, CancellationToken cancellationToken) {
      Urls.Enqueue(url);
      string? path = url switch {
        _ when url.StartsWith(ModCatalogClient.BaseUrl, StringComparison.Ordinal) =>
            Conformance.PathOf(["catalog", "mods", .. url[ModCatalogClient.BaseUrl.Length..].Split('/')]),
        GameVersionLists.BdsUrl => Conformance.PathOf("server", "bds-versions.json"),
        GameVersionLists.GdkUrl => Conformance.PathOf("mc", "gdk-versions.json"),
        GameVersionLists.AndroidUrl => Conformance.PathOf("mc", "android-versions.json"),
        _ => null,
      };
      return Task.FromResult(path is not null && File.Exists(path)
          ? new CatalogResponse(200, File.ReadAllText(path))
          : new CatalogResponse(404));
    }
  }

  [Fact]
  public async Task GetVersionsAsync_Package_ReadsOnlyItsFileOfTheCatalogue() {
    RecordingFetch recording = new();
    ModCatalogClient client = new(fetch: recording.Fetch);

    IReadOnlyList<string> versions = await client.GetVersionsAsync(
        "github.com/LiteLDev/LeviLamina#lua", TestContext.Current.CancellationToken);

    Assert.Equal("26.60.14", versions[0]);
    Assert.Contains("1.9.9", versions);
    Assert.Equal(
        ["https://levimc.org/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json"],
        recording.Urls);
    Assert.DoesNotContain(recording.Urls, url => url.Contains("github.com/LiteLDev/LeviLamina.git",
        StringComparison.OrdinalIgnoreCase) || url.Contains("info/refs", StringComparison.Ordinal));
  }

  [Fact]
  public async Task GetVersionsAsync_NoFile_IsPackageNotFound() {
    RecordingFetch recording = new();
    ModCatalogClient client = new(fetch: recording.Fetch);

    CatalogNotFoundException ex = await Assert.ThrowsAsync<CatalogNotFoundException>(
        () => client.GetVersionsAsync(
            "github.com/LiteLDev/NoSuchMod", TestContext.Current.CancellationToken));

    Assert.Equal(CatalogNotFoundException.PackageNotFound, ex.Code);
    Assert.All(recording.Urls, url => Assert.StartsWith("https://levimc.org/api/v5/", url));
  }

  /// Every entry of LeviLamina has "@library" by the transitional rule, whatever its file says;
  /// an entry of another package only as written (prot/lip-package.7.scd, "Dependency kinds").
  [Fact]
  public async Task GetDetailAsync_Entries_HaveLibraryWrittenOrTransitional() {
    ModCatalogClient client = new(fetch: new RecordingFetch().Fetch);

    CatalogDetail leviLamina = await client.GetDetailAsync(
        "github.com/LiteLDev/LeviLamina", TestContext.Current.CancellationToken);
    CatalogDetail mimalloc = await client.GetDetailAsync(
        "github.com/LiteLDev/mimalloc", TestContext.Current.CancellationToken);

    Assert.NotEmpty(leviLamina.Versions.SelectMany(v => v.Builds));
    Assert.All(leviLamina.Versions.SelectMany(v => v.Builds), build => Assert.True(build.Library));
    Assert.All(mimalloc.Versions.SelectMany(v => v.Builds), build => Assert.False(build.Library));
  }

  [Fact]
  public async Task GetIndexAsync_NoIndex_IsUnavailableNotNotFound() {
    ModCatalogClient client = new(fetch: (_, _, _, _) => Task.FromResult(new CatalogResponse(404)));

    CatalogUnavailableException ex = await Assert.ThrowsAsync<CatalogUnavailableException>(
        () => client.GetIndexAsync(TestContext.Current.CancellationToken));

    Assert.IsNotType<CatalogNotFoundException>(ex);
  }

  [Theory]
  [InlineData("server", "win-x64", "1.26.70.3", GameVersionLists.BdsUrl)]
  [InlineData("server", "linux-x64", "1.26.70.3", GameVersionLists.BdsUrl)]
  [InlineData("client", "win-x64", "1.26.70.03", GameVersionLists.GdkUrl)]
  [InlineData("client", "android-arm64", "1.26.70.3", GameVersionLists.AndroidUrl)]
  public async Task GetGameVersionsAsync_SideAndPlatform_ReadsItsList(
      string side, string platform, string first, string url) {
    RecordingFetch recording = new();
    ModCatalogClient client = new(fetch: recording.Fetch);

    IReadOnlyList<GameVersionEntry> versions = await client.GetGameVersionsAsync(
        side, platform, TestContext.Current.CancellationToken);

    Assert.Equal(first, versions.First(v => !v.Preview).Version);
    Assert.Equal([url], recording.Urls);
  }

  [Fact]
  public async Task GetGameVersionsAsync_PlatformWithoutList_ReadsNothing() {
    RecordingFetch recording = new();
    ModCatalogClient client = new(fetch: recording.Fetch);

    IReadOnlyList<GameVersionEntry> versions = await client.GetGameVersionsAsync(
        "client", "linux-x64", TestContext.Current.CancellationToken);

    Assert.Empty(versions);
    Assert.Empty(recording.Urls);
  }

  /// conformance/catalog/versionlist.json: the versions that the catalogue lists for each
  /// package, read from its file alone.
  [Fact]
  public async Task VersionListFixture_Packages_ListTheirVersions() {
    using JsonDocument fixture = Conformance.Json("catalog", "versionlist.json");
    List<string> failures = [];
    int count = 0;
    foreach (JsonElement c in fixture.RootElement.GetProperty("cases").EnumerateArray()) {
      count++;
      string id = c.GetProperty("id").GetString()!;
      RecordingFetch recording = new();
      ModCatalogClient client = new(fetch: recording.Fetch);
      IReadOnlyList<string> versions = await client.GetVersionsAsync(
          id, TestContext.Current.CancellationToken);
      string[] want = [.. c.GetProperty("versions").EnumerateArray().Select(v => v.GetString()!)];
      if (!want.SequenceEqual(versions)) {
        failures.Add($"{id}: {string.Join(", ", versions)}");
      }

      if (!recording.Urls.SequenceEqual([c.GetProperty("url").GetString()!])) {
        failures.Add($"{id} read {string.Join(", ", recording.Urls)}");
      }
    }

    Conformance.AssertNone(failures, count, 6);
  }
}
