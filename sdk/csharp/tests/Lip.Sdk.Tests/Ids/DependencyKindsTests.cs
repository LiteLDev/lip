using System.Text.Json;

using DependencyKey = Lip.Sdk.Ids.InternalDependencyKey;

namespace Lip.Sdk.Tests.Ids;

/// The kinds of dependencies (protocol/lip-package.7.scd, "Dependency kinds"), package ids
/// (tests/sdk/conformance/package-id/cases.json) and deep links on the command line (protocol/lip-uri.7.scd).
public class DependencyKindsTests {
  [Theory]
  [InlineData("@modpack", DependencyKind.Fake, "@modpack", "", "")]
  [InlineData("@library", DependencyKind.Fake, "@library", "", "")]
  [InlineData("@other", DependencyKind.Ignored, "@other", "", "")]
  [InlineData("LeviLamina", DependencyKind.Short, "github.com/LiteLDev/LeviLamina", "", "")]
  [InlineData("LeviLamina#lua", DependencyKind.Short, "github.com/LiteLDev/LeviLamina", "lua", "")]
  [InlineData("minecraft", DependencyKind.Virtual, "github.com/LiteLDev/minecraft", "", "")]
  [InlineData("github.com/LiteLDev/minecraft", DependencyKind.Virtual,
      "github.com/LiteLDev/minecraft", "", "")]
  [InlineData("github.com/liteldev/MINECRAFT", DependencyKind.Virtual,
      "github.com/LiteLDev/minecraft", "", "")]
  [InlineData("minecraft#linux", DependencyKind.Virtual, "github.com/LiteLDev/minecraft", "linux",
      "linux")]
  [InlineData("github.com/LiteLDev/minecraft#windows", DependencyKind.Virtual,
      "github.com/LiteLDev/minecraft", "windows", "windows")]
  [InlineData("bds", DependencyKind.Virtual, "github.com/LiteLDev/minecraft", "", "")]
  [InlineData("github.com/LiteLDev/bds#linux", DependencyKind.Virtual,
      "github.com/LiteLDev/minecraft", "linux", "linux")]
  [InlineData("bds#windows", DependencyKind.Virtual, "github.com/LiteLDev/minecraft", "windows",
      "windows")]
  [InlineData("github.com/a/b#c", DependencyKind.Normal, "github.com/a/b", "c", "")]
  [InlineData("github.com/LiteLDev/LeviLamina", DependencyKind.Normal,
      "github.com/LiteLDev/LeviLamina", "", "")]
  internal void Classify_Key_GivesItsKind(
      string key, DependencyKind kind, string id, string variant, string buildHint) {
    DependencyKey classified = DependencyKinds.Classify(key);

    Assert.Equal(kind, classified.Kind);
    Assert.Equal(id, classified.Id);
    Assert.Equal(variant, classified.Variant);
    Assert.Equal(buildHint, classified.BuildHint);
    Assert.Equal(kind == DependencyKind.Virtual, classified.IsGame);
  }

  [Fact]
  public void Classify_Bds_IsTheLegacyAlias() {
    Assert.True(DependencyKinds.Classify("bds").IsLegacyAlias);
    Assert.False(DependencyKinds.Classify("minecraft").IsLegacyAlias);
  }

  [Theory]
  [InlineData("@modpack", "*", null)]
  [InlineData("@modpack", "1.0.0", "the value of '@modpack' must be \"*\", not '1.0.0'")]
  [InlineData("@library", "*", null)]
  [InlineData("@library", "1", "the value of '@library' must be \"*\", not '1'")]
  [InlineData("@x", "1.0.0", null)]
  [InlineData("@Modpack", "^1", null)]
  public void FakeProblem_Member_SaysWhy(string key, string range, string? problem) {
    Assert.Equal(problem, DependencyKinds.FakeProblem(key, range));
  }

  [Theory]
  [InlineData("@modpack", false)]
  [InlineData("@library", false)]
  [InlineData("@x", true)]
  [InlineData("@", true)]
  [InlineData("minecraft", false)]
  public void IsIgnored_Key_IsTrueForUndefinedFakeKeys(string key, bool ignored) {
    Assert.Equal(ignored, DependencyKinds.IsIgnored(key));
    Assert.Equal(ignored, DependencyKinds.Classify(key).IsIgnored);
  }

  [Theory]
  [InlineData("minecraft", true)]
  [InlineData("minecraft#windows", true)]
  [InlineData("minecraft#linux", true)]
  [InlineData("bds#linux", true)]
  [InlineData("minecraft#client", false)]
  [InlineData("github.com/LiteLDev/bds#arm64", false)]
  [InlineData("LeviLamina#anything", true)]
  [InlineData("@x", true)]
  public void VirtualProblem_Key_AcceptsOnlyTheBuildsOfTheGame(string key, bool valid) {
    Assert.Equal(valid, DependencyKinds.VirtualProblem(key) is null);
  }

  [Theory]
  [InlineData("github.com/LiteLDev/LeviLamina", new string[0], true)]
  [InlineData("github.com/liteldev/crashlogger", new string[0], true)]
  [InlineData("github.com/LiteLDev/bedrock-runtime-data", new string[0], true)]
  [InlineData("github.com/LiteLDev/PeEditor", new[] { "minecraft" }, true)]
  [InlineData("github.com/LiteLDev/PreLoader", new string[0], true)]
  [InlineData("github.com/LiteLDev/LegacyScriptEngine", new string[0], false)]
  [InlineData("github.com/a/b", new[] { "@library" }, true)]
  [InlineData("github.com/a/b", new[] { "@Library", "@modpack" }, false)]
  public void HasLibrary_Entry_IsWrittenOrTransitional(string id, string[] keys, bool library) {
    Assert.Equal(library, DependencyKinds.HasLibrary(id, keys));
  }

  [Fact]
  public void Classify_BdsWithABuild_IsMinecraftWithIt() {
    DependencyKey bds = DependencyKinds.Classify("bds#linux");
    DependencyKey minecraft = DependencyKinds.Classify("minecraft#linux");

    Assert.Equal((minecraft.Id, minecraft.Variant, minecraft.BuildHint),
        (bds.Id, bds.Variant, bds.BuildHint));
    Assert.Equal("github.com/LiteLDev/minecraft#linux", DependencyKinds.GameKey(bds.Variant));
    Assert.Equal("github.com/LiteLDev/minecraft", DependencyKinds.GameKey(""));
    Assert.Equal("github.com/LiteLDev/minecraft#linux", bds.Canonical);
  }

  [Fact]
  public void IsValid_PackageIdFixture_AcceptsExactlyTheValidOnes() {
    using JsonDocument fixture = Conformance.Json("package-id", "cases.json");
    foreach (JsonElement id in fixture.RootElement.GetProperty("valid").EnumerateArray()) {
      Assert.True(PackageIds.IsValid(id.GetString()!), id.GetString());
    }

    foreach (JsonElement id in fixture.RootElement.GetProperty("invalid").EnumerateArray()) {
      Assert.False(PackageIds.IsValid(id.GetString()!), id.GetString());
    }
  }

  [Theory]
  [InlineData("github.com/a/b#c@1.0.0", "github.com/a/b", "c", "1.0.0")]
  [InlineData("github.com/a/b@1.0.0", "github.com/a/b", "", "1.0.0")]
  [InlineData("github.com/a/b", "github.com/a/b", "", null)]
  public void ParseSpec_Spec_SplitsIt(string spec, string id, string variant, string? version) {
    Assert.Equal((id, variant, version), PackageIds.ParseSpec(spec));
    Assert.Equal(spec, PackageIds.FormatSpec(id, variant, version));
  }

  [Theory]
  [InlineData(new[] { "--uri", "levimc://install/x.y/z" }, "levimc://install/x.y/z")]
  [InlineData(new[] { "--URI=levimc://install/x.y/z" }, "levimc://install/x.y/z")]
  [InlineData(new[] { "a", "LEVIMC://install/x.y/z" }, "LEVIMC://install/x.y/z")]
  [InlineData(new[] { "--uri" }, "")]
  [InlineData(new[] { " levimc://install/x.y/z" }, null)]
  public void FromArgs_CommandLine_GivesItsLink(string[] args, string? link) {
    Assert.Equal(link, LipUri.FromArgs(args));
  }

  /// tests/sdk/conformance/ids/depkinds.json: the kind of each key, and the members that are not valid.
  [Fact]
  public void DepkindsFixture_Keys_HaveTheirKinds() {
    using JsonDocument fixture = Conformance.Json("ids", "depkinds.json");
    List<string> failures = [];
    int count = 0;
    foreach (JsonElement c in fixture.RootElement.GetProperty("cases").EnumerateArray()) {
      count++;
      string key = c.GetProperty("key").GetString()!;
      string value = c.GetProperty("value").GetString()!;
      DependencyKey k = DependencyKinds.Classify(key);
      string kind = k.Kind switch {
        DependencyKind.Fake => "fake",
        DependencyKind.Ignored => "ignored",
        DependencyKind.Virtual => "virtual",
        _ => "normal",
      };
      bool fake = k.Kind is DependencyKind.Fake or DependencyKind.Ignored;
      string got = string.Join(" | ", kind, k.IsShortKey, k.Expanded, fake ? null : k.Id,
          k.Kind is DependencyKind.Normal or DependencyKind.Short ? k.Variant : null,
          k.IsGame ? k.BuildHint : null, k.Canonical, DependencyKinds.Problem(key, value) is null);
      string want = string.Join(" | ", c.GetProperty("kind").GetString(),
          c.GetProperty("short").GetBoolean(), c.GetProperty("expanded").GetString(),
          Conformance.StringOrNull(c, "id"), Conformance.StringOrNull(c, "variant"),
          Conformance.StringOrNull(c, "buildHint"), Conformance.StringOrNull(c, "canonical"), true);
      if (got != want) {
        failures.Add($"'{key}' = '{value}': {got}, not {want}");
      }
    }

    foreach (JsonElement c in fixture.RootElement.GetProperty("invalid").EnumerateArray()) {
      count++;
      string key = c.GetProperty("key").GetString()!;
      string value = c.GetProperty("value").GetString()!;
      if (DependencyKinds.Problem(key, value) is null) {
        failures.Add($"'{key}' = '{value}' is accepted");
      }
    }

    Conformance.AssertNone(failures, count, 48);
  }

  /// tests/sdk/conformance/ids/library.json: the transitional list, and whether each package is a
  /// library.
  [Fact]
  public void LibraryFixture_Packages_AreLibrariesWrittenOrTransitional() {
    using JsonDocument fixture = Conformance.Json("ids", "library.json");
    Assert.Equal(
        fixture.RootElement.GetProperty("implicitLibrary").EnumerateArray().Select(e => e.GetString()!),
        DependencyKinds.ImplicitLibraries);
    List<string> failures = [];
    int count = 0;
    foreach (JsonElement c in fixture.RootElement.GetProperty("cases").EnumerateArray()) {
      count++;
      string id = c.GetProperty("id").GetString()!;
      string[] keys = [.. c.GetProperty("deps").EnumerateObject().Select(p => p.Name)];
      bool want = c.GetProperty("library").GetBoolean();
      if (DependencyKinds.HasLibrary(id, keys) != want) {
        failures.Add($"{id} with {string.Join(", ", keys)}: not {want}");
      }
    }

    Conformance.AssertNone(failures, count, 18);
  }
}
