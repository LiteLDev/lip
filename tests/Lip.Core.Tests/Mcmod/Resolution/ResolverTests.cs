using Lip.Core.Mcmod;
using Lip.Core.Mcmod.Resolution;
using Semver;

namespace Lip.Core.Tests.Mcmod.Resolution;

/// Resolve(source, range, environment) (protocol/lip-package.md, "Resolution"), with package files
/// and with tooth.json files (protocol/lip-compatibility.md, "tooth.json"), over in-memory
/// archives.
public class ResolverTests {
  private const string Spec = "github.com/user/pkg";
  private const string Url = "https://example.com/pkg.zip";
  private const string Format3Uuid = "289f771f-2c9a-4d73-9f3f-8492495a924d";

  private static readonly LipEnvironment s_server = new(McmodSide.Server, "win-x64");
  private static readonly LipEnvironment s_client = new(McmodSide.Client, "win-x64");

  private readonly FakeArchives _archives = new();
  private readonly CountingReader _reader = new();
  private readonly List<string> _warnings = [];

  private Resolver CreateResolver() => new(_archives, _reader, _warnings.Add);

  /// A lip.toml; variants is the JSON object of "variants" without braces.
  private static string LipToml(string id, string version, string variants) => WorkspaceHarness.Toml($$"""
      {
        "format": 4,
        "id": "{{id}}",
        "version": "{{version}}",
        "variants": { {{variants}} }
      }
      """);

  /// A lip.toml whose variant "" has one entry for (server, win-x64).
  private static string Simple4(string id, string version, string members = "") =>
      LipToml(id, version, $"\"\": [ {Entry("server", "win-x64", members)} ]");

  /// An entry of a package file with the given extra members, comma-separated without braces.
  private static string Entry(string side, string platform, string members = "") =>
      $$"""{ "side": "{{side}}", "platform": "{{platform}}"{{(members == "" ? "" : ", " + members)}} }""";

  /// The member "deps" with one dependency on a marker repository, which tells entries
  /// apart.
  private static string Marker(string name) =>
      $"\"deps\": {{ \"example.com/marker/{name}\": \"*\" }}";

  /// A tooth.json of format 3 with the given variants (Variant3).
  private static string Tooth3(string tooth, string version, params string[] variants) => $$"""
      {
        "format_version": 3,
        "format_uuid": "{{Format3Uuid}}",
        "tooth": "{{tooth}}",
        "version": "{{version}}",
        "variants": [ {{string.Join(", ", variants)}} ]
      }
      """;

  /// A variant of format 3 depending on example.com/marker/&lt;marker&gt;.
  private static string Variant3(string label, string platform, string marker) => $$"""
      {
        "label": "{{label}}",
        "platform": "{{platform}}",
        "dependencies": { "example.com/marker/{{marker}}": ">=1.0.0" }
      }
      """;

  private static VersionRange Range(string range) => VersionRange.Parse(range);

  private static Ref Source(string source) => Ref.Parse(source, allowFile: false);

  private static string MarkerOf(Candidate candidate) =>
      Assert.Single(candidate.Package.Entry.Dependencies).Source.Target["example.com/marker/".Length..];

  // Entries (protocol/lip-package.md, "Resolution" step 2)

  [Fact]
  public async Task Resolve_Url_SelectsEntryOfExactSideAndPlatform() {
    // Arrange
    _archives.AddUrl(Url, LipToml(Spec, "1.0.0", $"""
        "": [
          {Entry("server", "linux-x64", Marker("server-linux"))},
          {Entry("client", "win-x64", Marker("client-win"))},
          {Entry("server", "win-x64", Marker("server-win"))},
          {Entry("server", "win-arm64", Marker("server-arm"))}
        ]
        """));

    // Act
    ResolveResult server = await CreateResolver().Resolve(Source(Url), null, s_server);
    ResolveResult client = await CreateResolver().Resolve(Source(Url), null, s_client);

    // Assert
    Candidate candidate = Assert.Single(server.Candidates);
    Assert.Equal("server-win", MarkerOf(candidate));
    Assert.Equal(McmodSide.Server, candidate.Package.Entry.Side);
    Assert.Equal("win-x64", candidate.Package.Entry.Platform);
    Assert.Equal(Spec, candidate.Package.Identity);
    Assert.Equal("", candidate.Package.Variant);
    Assert.Equal(SemVersion.Parse("1.0.0"), candidate.Package.Version);
    Assert.Equal(Source(Url), candidate.Source);
    Assert.Empty(server.Diagnostics);
    Assert.Equal("client-win", MarkerOf(Assert.Single(client.Candidates)));
  }

  [Theory]
  [InlineData("linux-x64")]
  [InlineData("win")]
  [InlineData("WIN-X64")]
  public async Task Resolve_NoEntryForPlatform_NoCandidate(string platform) {
    // Arrange: platforms are compared exactly, not as RID graphs or ignoring case.
    _archives.AddUrl(Url, Simple4(Spec, "1.0.0"));

    // Act
    ResolveResult result = await CreateResolver().Resolve(
        Source(Url), null, new LipEnvironment(McmodSide.Server, platform));

    // Assert
    Assert.Empty(result.Candidates);
    Assert.Contains("no entry of the default variant", Assert.Single(result.Diagnostics));
  }

  [Fact]
  public async Task Resolve_NoEntryForSide_NoCandidate() {
    // Arrange
    _archives.AddUrl(Url, Simple4(Spec, "1.0.0"));

    // Act
    ResolveResult result = await CreateResolver().Resolve(Source(Url), null, s_client);

    // Assert
    Assert.Empty(result.Candidates);
    Assert.Single(result.Diagnostics);
  }

  [Theory]
  [InlineData("", "default")]
  [InlineData("lua", "lua")]
  [InlineData("node/v20", "node")]
  public async Task Resolve_Variant_SelectsEntryOfVariantOfSource(string variant, string marker) {
    // Arrange
    _archives.AddTag(Spec, "v1.0.0", LipToml(Spec, "1.0.0", $"""
        "": [ {Entry("server", "win-x64", Marker("default"))} ],
        "lua": [ {Entry("server", "win-x64", Marker("lua"))} ],
        "node/v20": [ {Entry("server", "win-x64", Marker("node"))} ]
        """));
    Ref source = Source(Spec).WithVariant(variant);

    // Act
    ResolveResult result = await CreateResolver().Resolve(source, null, s_server);

    // Assert
    Candidate candidate = Assert.Single(result.Candidates);
    Assert.Equal(marker, MarkerOf(candidate));
    Assert.Equal(variant, candidate.Package.Variant);
    Assert.Equal(variant == "" ? Spec : $"{Spec}#{variant}", candidate.Package.Identity);
    Assert.Equal(source, candidate.Source);
  }

  [Fact]
  public async Task Resolve_UnknownVariant_NoCandidate() {
    // Arrange
    _archives.AddUrl(Url, LipToml(Spec, "1.0.0", $"\"lua\": [ {Entry("server", "win-x64")} ]"));

    // Act
    ResolveResult withoutVariant = await CreateResolver().Resolve(Source(Url), null, s_server);
    ResolveResult otherVariant = await CreateResolver()
        .Resolve(Source(Url + "#quickjs"), null, s_server);

    // Assert
    Assert.Empty(withoutVariant.Candidates);
    Assert.Contains("the default variant", Assert.Single(withoutVariant.Diagnostics));
    Assert.Empty(otherVariant.Candidates);
    Assert.Contains("variant \"quickjs\"", Assert.Single(otherVariant.Diagnostics));
  }

  [Fact]
  public async Task Resolve_UrlOrLocalPath_TakesPackageIdOfPackageFile() {
    // Arrange: only a remote repository requires the package id to be its own.
    string local = Ref.FromFile(OperatingSystem.IsWindows() ? @"C:\pkgs\a.zip" : "/pkgs/a.zip")
        .Target;
    _archives.AddUrl(Url, Simple4("example.com/other", "1.0.0"));
    _archives.AddUrl(local, Simple4("example.com/local", "2.0.0"));

    // Act
    ResolveResult url = await CreateResolver().Resolve(Source(Url), null, s_server);
    ResolveResult file = await CreateResolver().Resolve(
        Ref.Parse(local, allowFile: true), null, s_server);

    // Assert
    Assert.Equal("example.com/other", Assert.Single(url.Candidates).Package.Identity);
    Assert.Equal("example.com/local", Assert.Single(file.Candidates).Package.Identity);
  }

  // Modpack files and the client game (protocol/lip-package.md, "Local paths", "The client
  // game" and "Resolution")

  /// The file: source of a local file whose package file is lipToml.
  private Ref LocalFile(string name, string lipToml) {
    Ref source = Ref.FromFile(OperatingSystem.IsWindows() ? $@"C:\pkgs\{name}" : $"/pkgs/{name}");
    _archives.AddUrl(source.Target, lipToml);
    return source;
  }

  [Theory]
  [InlineData("pack.mcmodpack")]
  [InlineData("PACK.MCMODPACK")]
  [InlineData("pack.zip")]
  public async Task Resolve_ModpackWithGameDependency_IsCandidateOfAnyLocalFile(string name) {
    // Arrange
    Ref source = LocalFile(name, Simple4("modpack.local/a", "1.0.0",
        "\"deps\": { \"@modpack\": \"*\", \"github.com/LiteLDev/bds\": \"1.21.130\" }"));

    // Act
    ResolveResult result = await CreateResolver().Resolve(source, null, s_server);

    // Assert
    Assert.True(Assert.Single(result.Candidates).Package.Entry.Modpack);
  }

  [Theory]
  [InlineData("\"deps\": { \"github.com/LiteLDev/bds\": \"1.21.130\" }", "not that of a modpack")]
  [InlineData("\"deps\": { \"@modpack\": \"*\" }", "does not depend on the game")]
  [InlineData("", "not that of a modpack")]
  public async Task Resolve_ModpackFileThatIsNoModpackWithGame_NoCandidate(
      string members, string reason) {
    // Arrange
    Ref source = LocalFile("pack.mcmodpack", Simple4("modpack.local/a", "1.0.0", members));

    // Act
    ResolveResult result = await CreateResolver().Resolve(source, null, s_server);

    // Assert
    Assert.Empty(result.Candidates);
    Assert.Contains(reason, Assert.Single(result.Diagnostics));
  }

  [Fact]
  public async Task Resolve_ZipThatIsNoModpack_IsCandidate() {
    // Arrange: only a .mcmodpack file names only modpacks.
    Ref source = LocalFile("pack.zip", Simple4("example.com/a", "1.0.0"));

    // Act
    ResolveResult result = await CreateResolver().Resolve(source, null, s_server);

    // Assert
    Assert.Single(result.Candidates);
  }

  [Fact]
  public async Task Resolve_ClientModpackFile_NeedsTheClientGame() {
    // Arrange: a client entry depends on the client game, not on the server.
    Ref withGame = LocalFile("a.mcmodpack", LipToml("modpack.local/a", "1.0.0",
        $"\"\": [ {Entry("client", "win-x64", "\"deps\": { \"@modpack\": \"*\", \"github.com/LiteLDev/minecraft\": \"1.21.130\" }")} ]"));
    Ref withServer = LocalFile("b.mcmodpack", LipToml("modpack.local/b", "1.0.0",
        $"\"\": [ {Entry("client", "win-x64", "\"deps\": { \"@modpack\": \"*\", \"github.com/LiteLDev/bds\": \"1.21.130\" }")} ]"));

    // Act
    ResolveResult good = await CreateResolver().Resolve(withGame, null, s_client);
    ResolveResult bad = await CreateResolver().Resolve(withServer, null, s_client);

    // Assert
    Assert.Single(good.Candidates);
    Assert.Empty(bad.Candidates);
  }

  [Fact]
  public async Task Resolve_DualModpackFile_SelectsTheEntryOfEachSide() {
    // Arrange: one modpack for the server and for a launcher.
    Ref source = LocalFile("dual.mcmodpack", LipToml("modpack.local/dual", "1.0.0", $$"""
        "": [
          {{Entry("server", "win-x64", "\"deps\": { \"@modpack\": \"*\", \"github.com/LiteLDev/bds\": \"1.21.130\" }")}},
          {{Entry("client", "win-x64", "\"deps\": { \"@modpack\": \"*\", \"github.com/LiteLDev/minecraft\": \"1.21.130\" }")}}
        ]
        """));

    // Act
    ResolveResult server = await CreateResolver().Resolve(source, null, s_server);
    ResolveResult client = await CreateResolver().Resolve(source, null, s_client);

    // Assert
    Assert.Equal(McmodSide.Server, Assert.Single(server.Candidates).Package.Entry.Side);
    Assert.Equal(McmodSide.Client, Assert.Single(client.Candidates).Package.Entry.Side);
  }

  [Theory]
  [InlineData("github.com/LiteLDev/minecraft")]
  [InlineData("github.com/liteldev/Minecraft@1.21.130")]
  public async Task Resolve_ClientGame_NoCandidateAndOpensNothing(string source) {
    // Act
    ResolveResult result = await CreateResolver().Resolve(Source(source), null, s_client);

    // Assert
    Assert.Empty(result.Candidates);
    Assert.Contains("client of Minecraft", Assert.Single(result.Diagnostics));
    Assert.Empty(_archives.Opened);
  }

  [Fact]
  public async Task Resolve_UrlWithVersionOutsideRange_NoCandidate() {
    // Arrange
    _archives.AddUrl(Url, Simple4(Spec, "1.2.0"));

    // Act
    ResolveResult result = await CreateResolver().Resolve(Source(Url), Range(">=2.0.0"), s_server);

    // Assert
    Assert.Empty(result.Candidates);
    Assert.Contains("does not satisfy", Assert.Single(result.Diagnostics));
  }

  [Theory]
  [InlineData("{}")]
  [InlineData("not json")]
  [InlineData("""{ "format_version": 5 }""")]
  [InlineData(null)]
  public async Task Resolve_ArchiveNotAPackage_NoCandidate(string? content) {
    // Arrange: null stands for an archive without a package file.
    _archives.AddUrl(Url, content);

    // Act
    ResolveResult result = await CreateResolver().Resolve(Source(Url), null, s_server);

    // Assert
    Assert.Empty(result.Candidates);
    Assert.Single(result.Diagnostics);
  }

  [Fact]
  public async Task Resolve_ArchiveCannotBeObtained_NoCandidate() {
    // Act
    ResolveResult result = await CreateResolver().Resolve(Source(Url), null, s_server);

    // Assert
    Assert.Empty(result.Candidates);
    Assert.Contains("404", Assert.Single(result.Diagnostics));
  }

  [Fact]
  public async Task Resolve_TransientOpenFailure_IsRetriedByLaterResolve() {
    // Arrange
    _archives.AddUrl(Url, Simple4(Spec, "1.0.0"));
    _archives.FailOnce.Add(Url);
    Resolver resolver = CreateResolver();

    // Act
    ResolveResult first = await resolver.Resolve(Source(Url), null, s_server);
    ResolveResult second = await resolver.Resolve(Source(Url), null, s_server);

    // Assert
    Assert.Empty(first.Candidates);
    Assert.Single(second.Candidates);
  }

  // Remote repositories (protocol/lip-package.md, "Remote repositories")

  [Fact]
  public async Task Resolve_RemoteRepository_TakesEveryVersionTagInPrecedenceOrder() {
    // Arrange
    foreach (string version in new[] { "1.0.0", "2.0.0", "1.10.0", "1.2.0" }) {
      _archives.AddTag(Spec, $"v{version}", Simple4(Spec, version));
    }

    _archives.AddTag(Spec, "latest", Simple4(Spec, "9.0.0"));
    _archives.AddTag(Spec, "1.5.0", Simple4(Spec, "1.5.0"));

    // Act
    ResolveResult result = await CreateResolver().Resolve(Source(Spec), null, s_server);

    // Assert
    Assert.Equal(["2.0.0", "1.10.0", "1.2.0", "1.0.0"],
        result.Candidates.Select(c => c.Package.Version.ToString()));
    Assert.All(result.Candidates, c => Assert.NotNull(c.Archive.Commit));
  }

  [Fact]
  public async Task Resolve_RemoteRepositoryWithoutVersionTags_NoCandidate() {
    // Arrange
    _archives.AddTag(Spec, "latest", Simple4(Spec, "1.0.0"));

    // Act
    ResolveResult result = await CreateResolver().Resolve(Source(Spec), null, s_server);

    // Assert
    Assert.Empty(result.Candidates);
    Assert.Contains("no version tags", Assert.Single(result.Diagnostics));
  }

  [Fact]
  public async Task Resolve_PackageIdOfOtherRepository_NoCandidate() {
    // Arrange
    _archives.AddTag(Spec, "v1.0.0", Simple4("github.com/user/other", "1.0.0"));

    // Act
    ResolveResult result = await CreateResolver().Resolve(Source(Spec), null, s_server);

    // Assert
    Assert.Empty(result.Candidates);
    Assert.Contains("declares the package id github.com/user/other",
        Assert.Single(result.Diagnostics));
  }

  [Fact]
  public async Task Resolve_PackageIdDiffersInCase_IsCandidateWithPackageIdOfPackageFile() {
    // Arrange
    _archives.AddTag(Spec, "v1.0.0", Simple4("github.com/User/Pkg", "1.0.0"));

    // Act
    ResolveResult result = await CreateResolver()
        .Resolve(Source("github.com/USER/pkg"), null, s_server);

    // Assert
    Candidate candidate = Assert.Single(result.Candidates);
    Assert.Equal("github.com/User/Pkg", candidate.Package.Id);
    Assert.Equal("github.com/User/Pkg", candidate.Package.Identity);
  }

  [Theory]
  [InlineData("1.0.1")]
  [InlineData("1.0.0-rc.1")]
  public async Task Resolve_Format4VersionDiffersFromTagVersion_NoCandidate(string declared) {
    // Arrange
    _archives.AddTag(Spec, "v1.0.0", Simple4(Spec, declared));
    _archives.AddTag(Spec, "v0.9.0", Simple4(Spec, "0.9.0"));

    // Act
    ResolveResult result = await CreateResolver().Resolve(Source(Spec), null, s_server);

    // Assert
    Assert.Equal("0.9.0", Assert.Single(result.Candidates).Package.Version.ToString());
    Assert.Contains("not the tag version 1.0.0", Assert.Single(result.Diagnostics));
    Assert.Empty(_warnings);
  }

  [Fact]
  public async Task Resolve_Format3VersionDiffersFromTagVersion_TakesTagVersionAndWarnsOnce() {
    // Arrange
    _archives.AddTag(Spec, "v1.0.0", WorkspaceHarness.Tooth(Spec, "1.0.1", "file.dll"));
    Resolver resolver = CreateResolver();

    // Act
    ResolveResult first = await resolver.Resolve(Source(Spec), null, s_server);
    ResolveResult second = await resolver.Resolve(Source(Spec), Range(">=1.0.0"), s_server);

    // Assert
    Assert.Equal(SemVersion.Parse("1.0.0"), Assert.Single(first.Candidates).Package.Version);
    Assert.Equal(SemVersion.Parse("1.0.0"), Assert.Single(second.Candidates).Package.Version);
    Assert.Empty(first.Diagnostics);
    Assert.Contains("using the tag version 1.0.0", Assert.Single(_warnings));
  }

  [Fact]
  public async Task Resolve_Format3VersionOutsideRangeButTagVersionInside_IsCandidate() {
    // Arrange: the range applies to the tag version, the version of the package.
    _archives.AddTag(Spec, "v2.0.0", WorkspaceHarness.Tooth(Spec, "1.0.0", "file.dll"));

    // Act
    ResolveResult result = await CreateResolver().Resolve(Source(Spec), Range("^2.0.0"), s_server);

    // Assert
    Assert.Equal("2.0.0", Assert.Single(result.Candidates).Package.Version.ToString());
  }

  [Fact]
  public async Task Resolve_Format3FromUrl_TakesDeclaredVersionWithoutWarning() {
    // Arrange
    _archives.AddUrl(Url, WorkspaceHarness.Tooth(Spec, "1.0.1", "file.dll"));

    // Act
    ResolveResult result = await CreateResolver().Resolve(Source(Url), null, s_server);

    // Assert
    Assert.Equal("1.0.1", Assert.Single(result.Candidates).Package.Version.ToString());
    Assert.Empty(_warnings);
  }

  // Ranges (protocol/lip-package.md, "Terms": SemVersionRange.Parse semantics)

  [Theory]
  [InlineData(">=1.0.0 <2.0.0", "1.5.0,1.0.0")]
  [InlineData("^1.0.0", "1.5.0,1.0.0")]
  [InlineData("~1.0.0", "1.0.0")]
  [InlineData("1.*", "1.5.0,1.0.0")]
  [InlineData("*", "2.0.0,1.5.0,1.0.0,0.9.0")]
  [InlineData("*-*", "2.0.0,2.0.0-beta.1,1.5.0,1.0.0,0.9.0")]
  [InlineData("0.9.0 || 2.0.0", "2.0.0,0.9.0")]
  [InlineData(">=2.0.0-0", "2.0.0,2.0.0-beta.1")]
  public async Task Resolve_Range_FiltersTagVersions(string range, string expected) {
    // Arrange
    foreach (string version in new[] { "2.0.0", "2.0.0-beta.1", "1.5.0", "1.0.0", "0.9.0" }) {
      _archives.AddTag(Spec, $"v{version}", Simple4(Spec, version));
    }

    // Act
    ResolveResult result = await CreateResolver().Resolve(Source(Spec), Range(range), s_server);

    // Assert
    Assert.Equal(expected.Split(','), result.Candidates.Select(c => c.Package.Version.ToString()));
  }

  [Fact]
  public async Task Resolve_Range_OpensOnlyTagsItMatches() {
    // Arrange
    foreach (string version in new[] { "2.0.0", "1.5.0", "1.0.0" }) {
      _archives.AddTag(Spec, $"v{version}", Simple4(Spec, version));
    }

    // Act
    await CreateResolver().Resolve(Source(Spec), Range("<2.0.0"), s_server);

    // Assert
    Assert.Equal([$"{Spec}@v1.5.0", $"{Spec}@v1.0.0"], _archives.Opened);
  }

  [Fact]
  public async Task Resolve_NoTagSatisfiesRange_NoCandidate() {
    // Arrange
    _archives.AddTag(Spec, "v1.0.0", Simple4(Spec, "1.0.0"));

    // Act
    ResolveResult result = await CreateResolver().Resolve(Source(Spec), Range(">=2.0.0"), s_server);

    // Assert
    Assert.Empty(result.Candidates);
    Assert.Contains("no version tag satisfies >=2.0.0; the repository has the versions 1.0.0",
        Assert.Single(result.Diagnostics));
  }

  [Fact]
  public async Task ResolveLazy_FirstCandidateOnly_OpensOnlyFirstTag() {
    // Arrange
    for (int i = 100; i >= 1; i--) {
      _archives.AddTag(Spec, $"v1.0.{i}", Simple4(Spec, $"1.0.{i}"));
    }

    // Act
    Candidate first = await CreateResolver()
        .ResolveLazy(Source(Spec), null, s_server)
        .FirstAsync(TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("1.0.100", first.Package.Version.ToString());
    Assert.Equal([$"{Spec}@v1.0.100"], _archives.Opened);
  }

  [Fact]
  public async Task Resolve_SameSourceTwice_ListsAndReadsOnce() {
    // Arrange
    _archives.AddTag(Spec, "v1.0.0", Simple4(Spec, "1.0.0"));
    _archives.AddTag(Spec, "v2.0.0", Simple4(Spec, "2.0.0"));
    Resolver resolver = CreateResolver();

    // Act
    await resolver.Resolve(Source(Spec), null, s_server);
    ResolveResult second = await resolver.Resolve(Source(Spec), Range("^1.0.0"), s_server);

    // Assert
    Assert.Single(second.Candidates);
    Assert.All(_reader.Counts.Values, count => Assert.Equal(1, count));
    Assert.Equal(1, _archives.ListCount);
  }

  // Reading ahead (ISpeculativeResolver)

  /// Waits until condition holds, as reading ahead runs in the background.
  private static async Task Eventually(Func<bool> condition) {
    for (int i = 0; i < 500 && !condition(); i++) {
      await Task.Delay(10, TestContext.Current.CancellationToken);
    }

    Assert.True(condition());
  }

  [Fact]
  public async Task Prefetch_OutsideScope_ReadsNothing() {
    _archives.AddTag(Spec, "v1.0.0", Simple4(Spec, "1.0.0"));
    Resolver resolver = CreateResolver();

    resolver.Prefetch(Source(Spec), null, s_server);
    using (resolver.BeginSpeculation()) {
    }
    resolver.Prefetch(Source(Spec), null, s_server);
    await Task.Delay(100, TestContext.Current.CancellationToken);

    Assert.Equal(0, _archives.ListCount);
    Assert.Empty(_archives.Opened);
  }

  [Fact]
  public async Task Prefetch_ReadsFirstCandidatesTransitively_WhichResolveThenReuses() {
    // Arrange: pkg 2.0.0 needs dep, which needs leaf; older tags are not read ahead.
    _archives.AddTag(Spec, "v1.0.0", Simple4(Spec, "1.0.0"));
    _archives.AddTag(Spec, "v2.0.0", Simple4(Spec, "2.0.0",
        "\"deps\": { \"example.com/user/dep\": \"^1.0.0\" }"));
    _archives.AddTag("example.com/user/dep", "v1.0.0", Simple4("example.com/user/dep", "1.0.0",
        "\"deps\": { \"example.com/user/leaf\": \"*\" }"));
    _archives.AddTag("example.com/user/leaf", "v1.0.0", Simple4("example.com/user/leaf", "1.0.0"));
    Resolver resolver = CreateResolver();
    using IDisposable scope = resolver.BeginSpeculation();

    // Act
    resolver.Prefetch(Source(Spec), null, s_server);
    await Eventually(() => _reader.Counts.ContainsKey("example.com/user/leaf@1.0.0"));
    Candidate first = await resolver.ResolveLazy(Source(Spec), null, s_server)
        .FirstAsync(TestContext.Current.CancellationToken);
    ResolveResult dep = await resolver.Resolve(
        Source("example.com/user/dep"), Range("^1.0.0"), s_server);

    // Assert: what was read ahead is what resolving reads, read once.
    Assert.Equal("2.0.0", first.Package.Version.ToString());
    Assert.Equal("1.0.0", Assert.Single(dep.Candidates).Package.Version.ToString());
    Assert.Equal(
        [$"{Spec}@v2.0.0", "example.com/user/dep@v1.0.0", "example.com/user/leaf@v1.0.0"],
        _archives.Opened);
    Assert.All(_reader.Counts.Values, count => Assert.Equal(1, count));
  }

  [Fact]
  public async Task ResolveLazy_InScopePastFirstArchive_ReadsAheadSameCandidates() {
    // Arrange: every other tag is not a package of the repository.
    for (int i = 1; i <= 40; i++) {
      _archives.AddTag(Spec, $"v1.0.{i}", i % 2 == 0
          ? Simple4("github.com/user/other", $"1.0.{i}")
          : Simple4(Spec, $"1.0.{i}"));
    }

    ResolveResult expected = await CreateResolver().Resolve(Source(Spec), null, s_server);
    int openedBefore = _archives.Opened.Count;
    Resolver resolver = new(_archives, _reader);

    // Act
    ResolveResult actual;
    using (resolver.BeginSpeculation()) {
      actual = await resolver.Resolve(Source(Spec), null, s_server);
    }

    // Assert
    Assert.Equal(
        expected.Candidates.Select(c => c.Package.Version.ToString()),
        actual.Candidates.Select(c => c.Package.Version.ToString()));
    Assert.Equal(expected.Diagnostics, actual.Diagnostics);
    // Each archive is opened once, whether read ahead or not.
    Assert.Equal(40, _archives.Opened.Count - openedBefore);
  }

  [Fact]
  public async Task ResolveLazy_InScopeLargeArchives_ReadsNothingAhead() {
    // Archives of more than 2000 files are not read ahead, to leave the bandwidth to the
    // archive the search waits for.
    Dictionary<string, string> files = Enumerable.Range(0, 2001).ToDictionary(i => $"f{i}", _ => "");
    for (int i = 1; i <= 10; i++) {
      _archives.AddTag(Spec, $"v1.0.{i}", Simple4("github.com/user/other", $"1.0.{i}"));
    }
    _archives.ExtraFiles = files;
    Resolver resolver = CreateResolver();
    using IDisposable scope = resolver.BeginSpeculation();

    ResolveResult result = await resolver.Resolve(Source(Spec), null, s_server);
    await Task.Delay(100, TestContext.Current.CancellationToken);

    Assert.Empty(result.Candidates);
    Assert.Equal(
        Enumerable.Range(1, 10).Reverse().Select(i => $"{Spec}@v1.0.{i}"),
        _archives.Opened);
  }

  [Fact]
  public async Task ResolveLazy_InScopeAtFirstArchive_ReadsNothingAhead() {
    for (int i = 1; i <= 10; i++) {
      _archives.AddTag(Spec, $"v1.0.{i}", Simple4(Spec, $"1.0.{i}"));
    }

    Resolver resolver = CreateResolver();
    using IDisposable scope = resolver.BeginSpeculation();

    await resolver.ResolveLazy(Source(Spec), null, s_server)
        .FirstAsync(TestContext.Current.CancellationToken);
    await Task.Delay(100, TestContext.Current.CancellationToken);

    Assert.Equal([$"{Spec}@v1.0.10"], _archives.Opened);
  }

  // Installed packages (KnowInstalled)

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Resolve_TagOfInstalledPackage_GivesItWithoutReadingUnlessTagMoved(bool moved) {
    // Arrange: 1.0.0 was installed from its tag.
    string commit = _archives.AddTag(Spec, "v1.0.0", Simple4(Spec, "1.0.0"));
    _archives.AddTag(Spec, "v2.0.0", Simple4(Spec, "2.0.0"));
    Resolver resolver = CreateResolver();
    Candidate installed = Assert.Single((await new Resolver(_archives, _reader)
        .Resolve(Source(Spec), Range("=1.0.0"), s_server)).Candidates);
    Assert.Equal(commit, installed.Archive.Commit);
    resolver.KnowInstalled(installed);
    if (moved) {
      _archives.AddTag(Spec, "v1.0.0", Simple4(Spec, "1.0.0"));
    }

    int opened = _archives.Opened.Count;

    // Act
    ResolveResult result = await resolver.Resolve(Source(Spec), Range("<2.0.0"), s_server);

    // Assert: the installed package itself, unless the tag points elsewhere now.
    Candidate candidate = Assert.Single(result.Candidates);
    Assert.Equal(moved, !ReferenceEquals(installed.Archive, candidate.Archive));
    Assert.Equal(moved ? 1 : 0, _archives.Opened.Count - opened);
  }

  // Refs (protocol/lip-package.md, "Remote repositories")

  [Fact]
  public async Task Resolve_VersionRef_OpensCommitOfTagByIdentity() {
    // Arrange
    string commit = _archives.AddTag(Spec, "v1.0.0", Simple4(Spec, "1.0.0"));
    _archives.AddTag(Spec, "v2.0.0", Simple4(Spec, "2.0.0"));

    // Act
    ResolveResult result = await CreateResolver()
        .Resolve(Source($"{Spec}@1.0.0"), null, s_server);

    // Assert
    Candidate candidate = Assert.Single(result.Candidates);
    Assert.Equal("1.0.0", candidate.Package.Version.ToString());
    Assert.Equal(commit, candidate.Archive.Commit);
    Assert.Equal($"{Spec}@1.0.0", candidate.Archive.Key);
    Assert.Equal(Source($"{Spec}@1.0.0"), candidate.Source);
    Assert.Equal(0, _archives.ListCount);
    Assert.Equal([$"{Spec}@rev:{commit}"], _archives.Opened);
  }

  [Theory]
  [InlineData("1.0.0", "1.0.0", true)]
  [InlineData("1.0.0", "1.0.1", false)]
  [InlineData("tag:v1.0.0", "1.0.0", true)]
  [InlineData("tag:v1.0.0", "2.0.0", false)]
  [InlineData("tag:latest", "2.0.0", true)]
  [InlineData("tag:1.0.0", "2.0.0", true)]
  [InlineData("branch:main", "2.0.0", true)]
  [InlineData("rev", "2.0.0", true)]
  public async Task Resolve_Ref_RequiresTagVersionOnlyForVersionTags(
      string gitRef, string declared, bool expectCandidate) {
    // Arrange
    string commit = gitRef.StartsWith("branch:", StringComparison.Ordinal)
        ? _archives.AddBranch(Spec, gitRef["branch:".Length..], Simple4(Spec, declared))
        : _archives.AddTag(Spec,
            gitRef == "rev" ? "v9.9.9" : gitRef.StartsWith("tag:", StringComparison.Ordinal)
                ? gitRef["tag:".Length..] : $"v{gitRef}",
            Simple4(Spec, declared));
    string source = gitRef == "rev" ? $"{Spec}@rev:{commit}" : $"{Spec}@{gitRef}";

    // Act
    ResolveResult result = await CreateResolver().Resolve(Source(source), null, s_server);

    // Assert
    Assert.Equal(expectCandidate ? 1 : 0, result.Candidates.Count);
    if (expectCandidate) {
      Assert.Equal(declared, result.Candidates[0].Package.Version.ToString());
      Assert.Equal(commit, result.Candidates[0].Archive.Commit);
    }
  }

  [Theory]
  [InlineData("tag:v2.0.0", "2.0.0")]
  [InlineData("2.0.0", "2.0.0")]
  [InlineData("branch:main", "1.0.0")]
  public async Task Resolve_Format3AtRef_TakesTagVersionOnlyWhenItHasOne(
      string gitRef, string expected) {
    // Arrange
    string tooth = WorkspaceHarness.Tooth(Spec, "1.0.0", "file.dll");
    _archives.AddTag(Spec, "v2.0.0", tooth);
    _archives.AddBranch(Spec, "main", tooth);

    // Act
    ResolveResult result = await CreateResolver()
        .Resolve(Source($"{Spec}@{gitRef}"), null, s_server);

    // Assert
    Assert.Equal(expected, Assert.Single(result.Candidates).Package.Version.ToString());
  }

  [Fact]
  public async Task Resolve_BranchRef_ResolvesOnceAndOpensCommit() {
    // Arrange
    string commit = _archives.AddBranch(Spec, "main", Simple4(Spec, "3.0.0-dev"));
    Resolver resolver = CreateResolver();

    // Act
    ResolveResult first = await resolver.Resolve(Source($"{Spec}@branch:main"), null, s_server);
    _archives.AddBranch(Spec, "main", Simple4(Spec, "3.0.1-dev"));
    ResolveResult second = await resolver.Resolve(Source($"{Spec}@branch:main"), null, s_server);

    // Assert: one operation sees one commit of the branch.
    Assert.Equal("3.0.0-dev", Assert.Single(first.Candidates).Package.Version.ToString());
    Assert.Equal("3.0.0-dev", Assert.Single(second.Candidates).Package.Version.ToString());
    Assert.Equal([$"branch:main"], _archives.ResolvedRefs);
    Assert.Equal([$"{Spec}@rev:{commit}"], _archives.Opened);
    Assert.Equal(0, _archives.ListCount);
  }

  [Fact]
  public async Task Resolve_RefOutsideRange_NoCandidate() {
    // Arrange
    _archives.AddBranch(Spec, "main", Simple4(Spec, "1.0.0"));

    // Act
    ResolveResult result = await CreateResolver()
        .Resolve(Source($"{Spec}@branch:main"), Range(">=2.0.0"), s_server);

    // Assert
    Assert.Empty(result.Candidates);
    Assert.Contains("does not satisfy", Assert.Single(result.Diagnostics));
  }

  [Fact]
  public async Task Resolve_RefOfOtherPackageId_NoCandidate() {
    // Arrange
    _archives.AddBranch(Spec, "main", Simple4("github.com/user/fork", "1.0.0"));

    // Act
    ResolveResult result = await CreateResolver()
        .Resolve(Source($"{Spec}@branch:main"), null, s_server);

    // Assert
    Assert.Empty(result.Candidates);
    Assert.Contains("declares the package id", Assert.Single(result.Diagnostics));
  }

  [Theory]
  [InlineData("branch:gone")]
  [InlineData("tag:gone")]
  [InlineData("3.0.0")]
  public async Task Resolve_MissingRef_NoCandidateWithDiagnostic(string gitRef) {
    // Arrange
    _archives.AddTag(Spec, "v1.0.0", Simple4(Spec, "1.0.0"));

    // Act
    ResolveResult result = await CreateResolver()
        .Resolve(Source($"{Spec}@{gitRef}"), null, s_server);

    // Assert
    Assert.Empty(result.Candidates);
    Assert.Contains(gitRef, Assert.Single(result.Diagnostics));
  }

  [Fact]
  public async Task PinCommit_VersionRef_ResolvesToRecordedCommitAfterTagMoved() {
    // Arrange (protocol/lip-workspace.md, "Operations": @<version> gives the same commit when
    // updating)
    string recorded = _archives.AddTag(Spec, "v1.0.0", Simple4(Spec, "1.0.0"));
    _archives.AddTag(Spec, "v1.0.0", Simple4(Spec, "1.0.0"));
    Resolver resolver = CreateResolver();

    // Act: the workspace recorded the source with another case and an uppercase commit.
    resolver.PinCommit(Source("github.com/USER/pkg@1.0.0"), recorded.ToUpperInvariant());
    ResolveResult result = await resolver.Resolve(Source($"{Spec}@1.0.0"), null, s_server);

    // Assert
    Candidate candidate = Assert.Single(result.Candidates);
    Assert.Equal(recorded, candidate.Archive.Commit);
    Assert.Empty(_archives.ResolvedRefs);
  }

  [Theory]
  [InlineData("branch:main")]
  [InlineData("tag:v1.0.0")]
  public async Task PinCommit_BranchOrTagRef_IsIgnored(string gitRef) {
    // Arrange (protocol/lip-workspace.md, "Operations": branch: and tag: give the commit they point
    // to now)
    string old = _archives.AddTag(Spec, "v1.0.0", Simple4(Spec, "1.0.0"));
    _archives.AddBranch(Spec, "main", Simple4(Spec, "1.0.0"));
    string now = _archives.AddTag(Spec, "v1.0.0", Simple4(Spec, "1.0.0"));
    now = gitRef == "branch:main" ? _archives.AddBranch(Spec, "main", Simple4(Spec, "1.0.0")) : now;
    Resolver resolver = CreateResolver();

    // Act
    resolver.PinCommit(Source($"{Spec}@{gitRef}"), old);
    ResolveResult result = await resolver.Resolve(Source($"{Spec}@{gitRef}"), null, s_server);

    // Assert
    Assert.Equal(now, Assert.Single(result.Candidates).Archive.Commit);
  }

  // tooth.json (protocol/lip-compatibility.md, "tooth.json")

  [Fact]
  public async Task Resolve_Format3_DerivesEntryForEnvironment() {
    // Arrange: variants whose platform pattern does not match the platform are left out.
    _archives.AddTag(Spec, "v1.0.0", Tooth3(Spec, "1.0.0",
        Variant3("", "linux-x64", "linux"),
        Variant3("", "win-x64", "win")));

    // Act
    ResolveResult server = await CreateResolver().Resolve(Source(Spec), null, s_server);
    ResolveResult linux = await CreateResolver().Resolve(
        Source(Spec), null, new LipEnvironment(McmodSide.Server, "linux-x64"));
    ResolveResult osx = await CreateResolver().Resolve(
        Source(Spec), null, new LipEnvironment(McmodSide.Server, "osx-arm64"));

    // Assert
    Candidate candidate = Assert.Single(server.Candidates);
    Assert.Equal(McmodSide.Server, candidate.Package.Entry.Side);
    Assert.Equal("win-x64", candidate.Package.Entry.Platform);
    Assert.Equal("win", MarkerOf(candidate));
    Assert.Equal(Spec, candidate.Package.Identity);
    Assert.Equal("linux", MarkerOf(Assert.Single(linux.Candidates)));
    Assert.Empty(osx.Candidates);
  }

  [Fact]
  public async Task Resolve_Format3_MergesVariantsOfOneLabel() {
    // Arrange: a variant without platform and one matching the platform by glob are merged.
    _archives.AddTag(Spec, "v1.0.0", Tooth3(Spec, "1.0.0",
        Variant3("", "", "any"),
        Variant3("", "win-*", "win"),
        Variant3("", "linux-x64", "linux")));

    // Act
    ResolveResult result = await CreateResolver().Resolve(Source(Spec), null, s_server);

    // Assert
    Assert.Equal(["example.com/marker/any", "example.com/marker/win"],
        Assert.Single(result.Candidates).Package.Entry.Dependencies.Select(d => d.Source.Target));
  }

  [Fact]
  public async Task Resolve_Format3OnClient_KeepsEachLabel() {
    // Arrange
    _archives.AddTag(Spec, "v1.0.0", Tooth3(Spec, "1.0.0",
        Variant3("", "", "default"),
        Variant3("client", "", "client")));

    // Act
    ResolveResult server = await CreateResolver().Resolve(Source(Spec), null, s_server);
    ResolveResult client = await CreateResolver().Resolve(Source(Spec), null, s_client);
    ResolveResult clientLabel = await CreateResolver()
        .Resolve(Source($"{Spec}#client"), null, s_client);
    ResolveResult serverLabel = await CreateResolver()
        .Resolve(Source($"{Spec}#client"), null, s_server);

    // Assert
    Assert.Equal("default", MarkerOf(Assert.Single(server.Candidates)));
    Candidate candidate = Assert.Single(client.Candidates);
    Assert.Equal("default", MarkerOf(candidate));
    Assert.Equal(McmodSide.Client, candidate.Package.Entry.Side);
    Assert.Equal(Spec, candidate.Package.Identity);
    Assert.Equal("client", MarkerOf(Assert.Single(clientLabel.Candidates)));
    Assert.Equal($"{Spec}#client", clientLabel.Candidates[0].Package.Identity);
    // On a server, the label "client" (the client build) is not read: asking for it says why.
    Assert.Empty(serverLabel.Candidates);
    string diagnostic = Assert.Single(serverLabel.Diagnostics);
    Assert.Contains("keeps the client build in the variant \"client\", which lip does not install", diagnostic);
    Assert.Contains("the server build is the default variant", diagnostic);
  }

  [Fact]
  public async Task Resolve_Format3OnClientWithoutDefaultLabel_HasNoDefaultVariant() {
    // Arrange
    _archives.AddTag(Spec, "v1.0.0", Tooth3(Spec, "1.0.0", Variant3("client", "", "client")));

    // Act
    ResolveResult client = await CreateResolver().Resolve(Source(Spec), null, s_client);
    ResolveResult server = await CreateResolver().Resolve(Source(Spec), null, s_server);

    // Assert
    Assert.Empty(client.Candidates);
    Assert.Empty(server.Candidates);
  }

  [Fact]
  public async Task Resolve_Format3_DependenciesKeepTheirRange() {
    // Arrange
    _archives.AddTag(Spec, "v1.0.0", Tooth3(Spec, "1.0.0", Variant3("", "", "a")));

    // Act
    ResolveResult legacy = await CreateResolver().Resolve(Source(Spec), null, s_server);

    // Assert
    PackageDependency dependency = Assert.Single(legacy.Candidates[0].Package.Entry.Dependencies);
    Assert.Equal(">=1.0.0", dependency.Range.Text);
  }

  /// Counts the reads of each archive by the real ArchiveReader.
  #region The server

  private const string Server = "github.com/LiteLDev/bds";

  /// A resolver whose builds list of the server is this JSON text.
  private Resolver ServerResolver(string builds) =>
      new(_archives, _reader, _warnings.Add, () => Task.FromResult(builds));

  private const string Builds = """
      {
        "server/win-x64": ["1.21.10.1", "1.21.1.3", "1.21.1.02", "1.21.0.03", "not a build"],
        "server/linux-x64": ["1.21.1.02", "1.21.0.03"],
        "client/win-x64": ["9.9.9.9"]
      }
      """;

  [Theory]
  [InlineData("", "bin-win", "1.21.1.3")]
  [InlineData("#windows", "bin-win", "1.21.1.3")]
  [InlineData("#linux", "bin-linux", "1.21.1.02")]
  public async Task Resolve_Server_DefinesThePackagesItself(
      string variant, string directory, string build) {
    // Act: every variant has its entry for win-x64 (protocol/lip-package.md, "The server").
    ResolveResult result = await ServerResolver(Builds).Resolve(
        Source(Server + variant), VersionRange.Parse("<1.21.10"), s_server);

    // Assert: the first build of each version for the platform of the builds of the variant; no
    // repository is read.
    Assert.Equal(["1.21.1", "1.21.0"], result.Candidates.Select(c => c.Package.Version.ToString()));
    Assert.Equal(
        [
          $"https://www.minecraft.net/bedrockdedicatedserver/{directory}/bedrock-server-{build}.zip",
          $"https://www.minecraft.net/bedrockdedicatedserver/{directory}/bedrock-server-1.21.0.03.zip",
        ],
        result.Candidates.Select(c => Assert.Single(Assert.Single(c.Package.Entry.Assets).Urls)));
    Candidate candidate = result.Candidates[0];
    PackageEntry entry = candidate.Package.Entry;
    Assert.Empty(entry.Dependencies);
    Assert.Empty(entry.Hooks.PostInstall);
    Assert.Equal("win-x64", entry.Platform);
    Assert.Equal(new EntryPlacement("", ""), Assert.Single(entry.Assets[0].Placements));
    Assert.Contains(entry.PreserveFiles, glob => glob.Pattern == "server.properties");
    Assert.Equal(
        directory == "bin-win",
        entry.RemoveFiles.Any(glob => glob.Pattern == "bedrock_server.exe.bak"));
    Assert.Equal(Server + variant, candidate.Package.Identity);
    Assert.Null(candidate.Archive.Commit);
    Assert.Empty(candidate.Archive.Source.Keys);
    Assert.Empty(_reader.Counts);
    Assert.Empty(_archives.Opened);
    Assert.Equal(0, _archives.ListCount);
    Assert.Empty(result.Diagnostics);
  }

  [Fact]
  public async Task Resolve_Server_ByVersion_IsThatVersion() {
    // Act
    ResolveResult result = await ServerResolver(Builds).Resolve(
        Source($"{Server}@1.21.0"), null, s_server);

    // Assert
    Assert.Equal("1.21.0", Assert.Single(result.Candidates).Package.Version.ToString());
  }

  [Fact]
  public async Task Resolve_Server_ByPatchVersion_IsThatBuild() {
    // Act: 1.21.1 alone is the first build, 1.21.1.3.
    ResolveResult result = await ServerResolver(Builds).Resolve(
        Source(Server), VersionRange.Parse("1.21.1-patch.2"), s_server);

    // Assert
    Candidate candidate = Assert.Single(result.Candidates);
    Assert.Equal("1.21.1-patch.2", candidate.Package.Version.ToString());
    Assert.EndsWith(
        "/bin-win/bedrock-server-1.21.1.02.zip",
        Assert.Single(Assert.Single(candidate.Package.Entry.Assets).Urls));
  }

  [Fact]
  public async Task Resolve_Server_VersionWithoutBuildForTheVariant_NoCandidate() {
    // Act: 1.21.10 has a build for win-x64 only, so it has no variant "linux".
    ResolveResult result = await ServerResolver(Builds).Resolve(
        Source($"{Server}#linux@1.21.10"), null, s_server);

    // Assert
    Assert.Empty(result.Candidates);
    Assert.Contains("no entry", Assert.Single(result.Diagnostics));
  }

  [Fact]
  public async Task Resolve_Server_OtherVariant_NoCandidate() {
    // Act
    ResolveResult result = await ServerResolver(Builds).Resolve(
        Source($"{Server}#macos"), null, s_server);

    // Assert: each version names its variants instead.
    Assert.Empty(result.Candidates);
    Assert.NotEmpty(result.Diagnostics);
    Assert.All(result.Diagnostics, d => Assert.Contains("\"windows\"", d));
  }

  [Theory]
  [InlineData("@9.9.9")]
  [InlineData("@branch:main")]
  [InlineData("@rev:0123456789012345678901234567890123456789")]
  public async Task Resolve_Server_NoSuchVersionOrNotByVersion_NoCandidate(string gitRef) {
    // Act
    ResolveResult result = await ServerResolver(Builds).Resolve(
        Source(Server + gitRef), null, s_server);

    // Assert
    Assert.Empty(result.Candidates);
    Assert.Single(result.Diagnostics);
  }

  [Fact]
  public async Task Resolve_Server_BuildsListUnavailable_NoCandidate() {
    // Arrange
    Resolver resolver = new(_archives, _reader, _warnings.Add,
        () => throw new ArchiveUnavailableException("timeout"));

    // Act
    ResolveResult result = await resolver.Resolve(Source(Server), null, s_server);

    // Assert
    Assert.Empty(result.Candidates);
    Assert.Contains("timeout", Assert.Single(result.Diagnostics));
  }

  [Fact]
  public async Task Resolve_Server_BuildsListNotAnObject_NoCandidate() {
    // Act
    ResolveResult result = await ServerResolver("[]").Resolve(Source(Server), null, s_server);

    // Assert
    Assert.Empty(result.Candidates);
    Assert.Single(result.Diagnostics);
  }

  #endregion

  private sealed class CountingReader : IArchiveReader {
    private readonly ArchiveReader _inner = new();

    public System.Collections.Concurrent.ConcurrentDictionary<string, int> Counts { get; } = [];

    public Task<PackageDocument> Read(ArchiveHandle archive) {
      Counts.AddOrUpdate(archive.Key, 1, (_, count) => count + 1);
      return _inner.Read(archive);
    }
  }

  /// In-memory archives: URLs and local paths, and remote repositories with tags, branches and
  /// commits. Each archive holds its lip.toml or tooth.json only (FileName).
  private sealed class FakeArchives : IArchiveProvider {
    private readonly Dictionary<string, string?> _urls = [];
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Repository> _repositories = [];
    private int _listCount;
    private int _commits;

    /// The archives opened from remote repositories, in order.
    public System.Collections.Concurrent.ConcurrentQueue<string> Opened { get; } = [];

    /// The refs resolved to commits, in order.
    public System.Collections.Concurrent.ConcurrentQueue<string> ResolvedRefs { get; } = [];

    public int ListCount => _listCount;

    public HashSet<string> FailOnce { get; } = [];

    /// Files added to every archive besides its package file.
    public Dictionary<string, string> ExtraFiles { get; set; } = [];

    /// Adds the archive of a URL or a file: URI; null stands for an archive without
    /// a package file.
    public void AddUrl(string url, string? content) => _urls[url] = content;

    /// Adds (or moves) a tag to a new commit; returns the commit.
    public string AddTag(string spec, string tag, string content) {
      string commit = AddCommit(spec, content);
      Get(spec).Tags[tag] = commit;
      return commit;
    }

    /// Adds (or moves) a branch to a new commit; returns the commit.
    public string AddBranch(string spec, string branch, string content) {
      string commit = AddCommit(spec, content);
      Get(spec).Branches[branch] = commit;
      return commit;
    }

    public Task Forget(string url) => Task.CompletedTask;

    public Task<ArchiveHandle> Open(Ref target) {
      if (FailOnce.Remove(target.Target)) {
        throw new ArchiveUnavailableException($"timeout {target.Target}");
      }

      return _urls.TryGetValue(target.Target, out string? content)
          ? Task.FromResult(Handle(target.Target, content, commit: null))
          : throw new ArchiveUnavailableException($"404 {target.Target}");
    }

    public Task<IReadOnlyList<SpecVersion>> ListVersions(string spec) {
      Interlocked.Increment(ref _listCount);
      List<SpecVersion> versions = [
        .. Get(spec).Tags.Keys
            .Select(t => (Tag: t, Version: ArchiveProvider.ParseVersionTag($"refs/tags/{t}")))
            .Where(t => t.Version is not null)
            .Select(t => new SpecVersion(t.Version!, t.Tag))
            .OrderByDescending(v => v.Version, SemVersion.PrecedenceComparer)
            .ThenByDescending(v => v.Tag, StringComparer.Ordinal),
      ];
      return Task.FromResult<IReadOnlyList<SpecVersion>>(versions);
    }

    public Task<string?> VersionCommit(string spec, SpecVersion version) =>
        Task.FromResult(Get(spec).Tags.GetValueOrDefault(version.Tag));

    public Task<ArchiveHandle> OpenVersion(string spec, SpecVersion version) {
      Opened.Enqueue($"{spec}@{version.Tag}");
      return Task.FromResult(GitHandle($"{spec}@{version.Version}", spec,
          Get(spec).Tags[version.Tag]));
    }

    public Task<string> ResolveGitRef(string spec, GitRef gitRef) {
      ResolvedRefs.Enqueue(gitRef.ToString());
      Repository repository = Get(spec);
      string? commit = gitRef.Kind switch {
        GitRefKind.Version => repository.Tags.GetValueOrDefault($"v{gitRef.Name}"),
        GitRefKind.Branch => repository.Branches.GetValueOrDefault(gitRef.Name),
        GitRefKind.Tag => repository.Tags.GetValueOrDefault(gitRef.Name),
        _ => repository.Commits.ContainsKey(gitRef.Name) ? gitRef.Name : null,
      };
      return commit is not null
          ? Task.FromResult(commit)
          : throw new ArchiveUnavailableException($"{spec} has no {gitRef}");
    }

    public Task<ArchiveHandle> OpenCommit(string spec, string commit) {
      Opened.Enqueue($"{spec}@rev:{commit}");
      return Task.FromResult(GitHandle($"{spec}@rev:{commit}", spec, commit));
    }

    public Task<Lip.Core.Sources.ISource> OpenAsset(IReadOnlyList<string> urls) =>
        throw new NotSupportedException();

    private string AddCommit(string spec, string content) {
      string commit = (++_commits).ToString("x40");
      Get(spec).Commits[commit] = content;
      return commit;
    }

    private Repository Get(string spec) {
      return _repositories.GetOrAdd(PackageNames.Fold(spec), _ => new Repository());
    }

    private ArchiveHandle GitHandle(string key, string spec, string commit) =>
        Handle(key, Get(spec).Commits[commit], commit);

    /// The name of the file holding content: tooth.json for a tooth.json (with "format_version"),
    /// lip.toml otherwise.
    private static string FileName(string content) =>
        content.Contains("\"format_version\"", StringComparison.Ordinal) ? "tooth.json" : "lip.toml";

    private ArchiveHandle Handle(string key, string? content, string? commit) {
      Dictionary<string, string> files = new(ExtraFiles);
      if (content is null) {
        files["readme.txt"] = "";
      } else {
        files[FileName(content)] = content;
      }

      return new(key, new ZipSource(WorkspaceHarness.Zip(files)), commit);
    }

    private sealed class Repository {
      public Dictionary<string, string> Tags { get; } = [];

      public Dictionary<string, string> Branches { get; } = [];

      public Dictionary<string, string> Commits { get; } = [];
    }
  }
}

/// Every candidate of a source, in order, with the diagnostics reported on the way.
internal sealed record ResolveResult(List<Candidate> Candidates, List<string> Diagnostics);

internal static class ResolverTestExtensions {
  /// Collects the whole candidate sequence of ResolveLazy.
  public static async Task<ResolveResult> Resolve(
      this Resolver resolver,
      Ref source,
      IVersionConstraint? range,
      LipEnvironment environment) {
    ResolveResult result = new([], []);
    await foreach (Candidate candidate in resolver.ResolveLazy(
        source, range, environment, result.Diagnostics.Add)) {
      result.Candidates.Add(candidate);
    }

    return result;
  }
}
