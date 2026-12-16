using System.Text.Json;

namespace Lip.Sdk.Tests.Ids;

/// The kinds of dependencies (prot/lip-package.7.scd, "Dependency kinds"), package ids
/// (conformance/package-id/cases.json) and deep links on the command line (prot/lip-uri.7.scd).
public class DependencyKindsTests {
  [Theory]
  [InlineData("@modpack", DependencyKind.Fake, "@modpack", "", "")]
  [InlineData("@other", DependencyKind.Fake, "@other", "", "")]
  [InlineData("LeviLamina", DependencyKind.Short, "github.com/LiteLDev/LeviLamina", "", "")]
  [InlineData("LeviLamina#lua", DependencyKind.Short, "github.com/LiteLDev/LeviLamina", "lua", "")]
  [InlineData("minecraft", DependencyKind.Virtual, "github.com/LiteLDev/minecraft", "", "")]
  [InlineData("github.com/LiteLDev/minecraft", DependencyKind.Virtual,
      "github.com/LiteLDev/minecraft", "", "")]
  [InlineData("github.com/liteldev/MINECRAFT", DependencyKind.Virtual,
      "github.com/LiteLDev/minecraft", "", "")]
  [InlineData("bds", DependencyKind.Virtual, "github.com/LiteLDev/minecraft", "", "")]
  [InlineData("github.com/LiteLDev/bds#linux", DependencyKind.Virtual,
      "github.com/LiteLDev/minecraft", "", "linux")]
  [InlineData("bds#windows", DependencyKind.Virtual, "github.com/LiteLDev/minecraft", "",
      "windows")]
  [InlineData("github.com/a/b#c", DependencyKind.Normal, "github.com/a/b", "c", "")]
  [InlineData("github.com/LiteLDev/LeviLamina", DependencyKind.Normal,
      "github.com/LiteLDev/LeviLamina", "", "")]
  public void Classify_Key_GivesItsKind(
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
  [InlineData("@x", "*", "'@x' is not a fake dependency: the only one is '@modpack'")]
  public void FakeProblem_Member_SaysWhy(string key, string range, string? problem) {
    Assert.Equal(problem, DependencyKinds.FakeProblem(key, range));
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
}
