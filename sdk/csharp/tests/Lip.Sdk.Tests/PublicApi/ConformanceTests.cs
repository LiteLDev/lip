using System.Text;
using System.Text.Json;
using IdsApi = Lip.Sdk.Ids.Ids;
using PackageFileApi = Lip.Sdk.PackageFile.PackageFile;
using VersionsApi = Lip.Sdk.Versions.Versions;

namespace Lip.Sdk.Tests.PublicApi;

/// Exercise the same fixtures as the other SDKs through the public C# entry points.
public sealed class ConformanceTests {
  [Fact]
  public void IsValidId_AcceptsExactlyTheValidPackageIds() {
    using JsonDocument fixture = Conformance.Json("package-id", "cases.json");

    // REQ-PKG-001, INV-SDK-001: IsValidId reports rejection as false.
    Assert.All(fixture.RootElement.GetProperty("valid").EnumerateArray(),
        id => Assert.True(IdsApi.IsValidId(id.GetString()!), id.GetString()));
    Assert.All(fixture.RootElement.GetProperty("invalid").EnumerateArray(),
        id => Assert.False(IdsApi.IsValidId(id.GetString()!), id.GetString()));
    Assert.True(IdsApi.IsValidId("github.com/LiteLDev/LeviOptimize"));
    Assert.False(IdsApi.IsValidId("github.com/LiteLDev/Levi Optimize"));
    Assert.False(IdsApi.IsValidId("HTTPS://github.com/LiteLDev/LeviOptimize"));
  }

  [Fact]
  public void ClassifyDependency_MatchesEveryFieldAndRejectsInvalidEntries() {
    using JsonDocument fixture = Conformance.Json("ids", "depkinds.json");
    foreach (JsonElement item in fixture.RootElement.GetProperty("cases").EnumerateArray()) {
      string key = item.GetProperty("key").GetString()!;
      DependencyKey expected = new(
          key,
          item.GetProperty("kind").GetString()!,
          item.GetProperty("short").GetBoolean(),
          item.GetProperty("expanded").GetString()!,
          Conformance.StringOrNull(item, "id"),
          Conformance.StringOrNull(item, "variant"),
          Conformance.StringOrNull(item, "buildHint"),
          Conformance.StringOrNull(item, "canonical"));

      // REQ-PKG-002, INV-SDK-001
      Assert.Equal(expected, IdsApi.ClassifyDependency(key, item.GetProperty("value").GetString()!));
    }

    foreach (JsonElement item in fixture.RootElement.GetProperty("invalid").EnumerateArray()) {
      string key = item.GetProperty("key").GetString()!;
      string value = item.GetProperty("value").GetString()!;
      // REQ-PKG-002, REQ-SDK-001
      LipException error = Assert.ThrowsAny<LipException>(
          () => IdsApi.ClassifyDependency(key, value));
      Assert.Equal(ErrorCodes.PkgInvalidArgument, error.Code);
    }
  }

  [Theory]
  [InlineData("@library", "^1.0.0")]
  [InlineData("@modpack", "1.0.0")]
  [InlineData("minecraft#android", "*")]
  [InlineData("bds#client", "*")]
  public void Parse_InvalidDependency_RejectsThePackage(string key, string value) {
    byte[] manifest = Encoding.UTF8.GetBytes($$"""
        format = 4
        id = "example.com/pack"
        version = "1.0.0"
        [[variants.""]]
        side = "server"
        platform = "win-x64"
        [variants."".deps]
        "{{key}}" = "{{value}}"
        """);

    // REQ-PKG-002, REQ-SDK-001: the enclosing document is an invalid package.
    LipException error = Assert.ThrowsAny<LipException>(() => PackageFileApi.Parse(manifest));
    Assert.Equal(ErrorCodes.PkgInvalidPackage, error.Code);
  }

  [Fact]
  public void ParseGame_MatchesExamplesAndRealServerAndClientBuilds() {
    using JsonDocument fixture = Conformance.Json("versions", "game.json");
    JsonElement.ArrayEnumerator examples = fixture.RootElement.GetProperty("parse").EnumerateArray();
    IEnumerable<JsonElement> builds = fixture.RootElement.GetProperty("files").EnumerateArray()
        .SelectMany(file => file.GetProperty("builds").EnumerateArray());

    // REQ-VER-001, INV-SDK-001: ParseGame itself has no build hint or preview context.
    foreach (JsonElement item in examples.Concat(builds)) {
      string build = item.GetProperty("build").GetString()!;
      string? release = Conformance.StringOrNull(item, "release");
      string? patch = Conformance.StringOrNull(item, "patch");
      GameVersion? expected = release is null ? null : new GameVersion(build, release, patch, "");
      Assert.Equal(expected, VersionsApi.ParseGame(build));
    }
  }

  private static DeepLink Link(JsonElement item) => new(
      "install",
      item.GetProperty("modulePath").GetString()!,
      Conformance.StringOrNull(item, "version") ?? "",
      item.GetProperty("variant").GetString()!,
      Conformance.StringOrNull(item, "side") ?? "");

  [Fact]
  public void ParseLink_MatchesTheLinkAndPackageArgumentOrRejectsTheInput() {
    using JsonDocument fixture = Conformance.Json("deeplink", "cases.json");
    foreach (JsonElement item in fixture.RootElement.GetProperty("valid").EnumerateArray()) {
      DeepLink link = IdsApi.ParseLink(item.GetProperty("uri").GetString()!);

      // REQ-URI-001, INV-SDK-001, INV-URI-001
      Assert.Equal(Link(item), link);
      Assert.Equal(item.GetProperty("packageArgument").GetString(), link.PackageArgument());
      Assert.Equal(link, IdsApi.ParseLink(IdsApi.FormatLink(link)));
    }

    foreach (JsonElement item in fixture.RootElement.GetProperty("invalid").EnumerateArray()) {
      string uri = item.GetProperty("uri").GetString()!;
      // REQ-URI-001, REQ-SDK-001: this includes whitespace at either end of the URI.
      LipException error = Assert.ThrowsAny<LipException>(() => IdsApi.ParseLink(uri));
      Assert.Equal(ErrorCodes.PkgInvalidArgument, error.Code);
    }
  }

  [Fact]
  public void FormatLink_WritesCanonicalParametersAndRoundTripsEveryField() {
    using JsonDocument fixture = Conformance.Json("deeplink", "cases.json");
    foreach (JsonElement item in fixture.RootElement.GetProperty("format").EnumerateArray()) {
      DeepLink original = Link(item);
      string uri = IdsApi.FormatLink(original);

      // REQ-URI-001, INV-URI-001, INV-SDK-001
      Assert.Equal(item.GetProperty("uri").GetString(), uri);
      Assert.Equal(original, IdsApi.ParseLink(uri));
    }
  }

  [Theory]
  [InlineData(" example.com/mod")]
  [InlineData("example.com/mod ")]
  [InlineData("example.com/my mod")]
  [InlineData("\texample.com/mod")]
  [InlineData("example.com/mod\n")]
  public void FormatLink_RejectsWhitespaceInModulePath(string modulePath) {
    DeepLink link = new("install", modulePath, "", "", "");

    // REQ-URI-001, REQ-SDK-001: invalid module paths are not trimmed or encoded.
    LipException error = Assert.ThrowsAny<LipException>(() => IdsApi.FormatLink(link));
    Assert.Equal(ErrorCodes.PkgInvalidArgument, error.Code);
  }

  [Fact]
  public void LinkLengthLimit_IsInclusiveForParsingAndFormatting() {
    const string prefix = "levimc://install/";
    string path = "example.com/".PadRight(2048 - prefix.Length, 'a');
    DeepLink link = new("install", path, "", "", "");

    // REQ-URI-001, INV-URI-001
    Assert.Equal(prefix + path, IdsApi.FormatLink(link));
    Assert.Equal(link, IdsApi.ParseLink(prefix + path));

    // REQ-URI-001, REQ-SDK-001: both operations reject a 2049-character link.
    LipException parseError = Assert.ThrowsAny<LipException>(
        () => IdsApi.ParseLink(prefix + path + "a"));
    LipException formatError = Assert.ThrowsAny<LipException>(
        () => IdsApi.FormatLink(link with { ModulePath = path + "a" }));
    Assert.Equal(ErrorCodes.PkgInvalidArgument, parseError.Code);
    Assert.Equal(ErrorCodes.PkgInvalidArgument, formatError.Code);
  }
}
