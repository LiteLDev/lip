using System.Text.Json;
using Lip.Sdk.Internal.Mcmod;

namespace Lip.Sdk.Tests.Mcmod;

// REQ-URI-001, INV-URI-001
/// Links of the scheme levimc (protocol/lip-uri.7.scd), read and written, verified against
/// tests/sdk/conformance/deeplink/cases.json.
public class LipUriTests {
  private static JsonDocument LoadFixture() =>
      JsonDocument.Parse(File.ReadAllText(
          Path.Join(AppContext.BaseDirectory, "conformance", "deeplink", "cases.json")));

  public static TheoryData<string, string, string, string?, string, string?, string> ValidCases() {
    TheoryData<string, string, string, string?, string, string?, string> data = [];
    using JsonDocument fixture = LoadFixture();
    foreach (JsonElement item in fixture.RootElement.GetProperty("valid").EnumerateArray()) {
      data.Add(
          item.GetProperty("uri").GetString()!,
          item.GetProperty("action").GetString()!,
          item.GetProperty("modulePath").GetString()!,
          item.GetProperty("version").ValueKind == JsonValueKind.Null
              ? null
              : item.GetProperty("version").GetString(),
          item.GetProperty("variant").GetString()!,
          item.GetProperty("side").ValueKind == JsonValueKind.Null
              ? null
              : item.GetProperty("side").GetString(),
          item.GetProperty("packageArgument").GetString()!);
    }

    return data;
  }

  public static TheoryData<string> InvalidCases() {
    TheoryData<string> data = [];
    using JsonDocument fixture = LoadFixture();
    foreach (JsonElement item in fixture.RootElement.GetProperty("invalid").EnumerateArray()) {
      data.Add(item.GetProperty("uri").GetString()!);
    }

    return data;
  }

  public static TheoryData<string, string?, string, string?, string> FormatCases() {
    TheoryData<string, string?, string, string?, string> data = [];
    using JsonDocument fixture = LoadFixture();
    foreach (JsonElement item in fixture.RootElement.GetProperty("format").EnumerateArray()) {
      data.Add(
          item.GetProperty("modulePath").GetString()!,
          item.GetProperty("version").ValueKind == JsonValueKind.Null
              ? null
              : item.GetProperty("version").GetString(),
          item.GetProperty("variant").GetString()!,
          item.GetProperty("side").ValueKind == JsonValueKind.Null
              ? null
              : item.GetProperty("side").GetString(),
          item.GetProperty("uri").GetString()!);
    }

    return data;
  }

  [Theory]
  [MemberData(nameof(FormatCases))]
  public void Format_Package_IsTheCanonicalLink(
      string modulePath, string? version, string variant, string? side, string link) {
    Assert.Equal(link, LipUri.Format(modulePath, version, variant, side));
  }

  [Theory]
  [MemberData(nameof(FormatCases))]
  public void ToString_CanonicalLink_ReadsBackAsItself(
      string modulePath, string? version, string variant, string? side, string link) {
    LipUri uri = LipUri.Parse(link);

    Assert.Equal(modulePath, uri.ModulePath);
    Assert.Equal(version, uri.Version);
    Assert.Equal(variant, uri.Variant);
    Assert.Equal(side, uri.Side);
    Assert.Equal(link, uri.ToString());
  }

  // The canonical form of a valid link is that of what it names, and reads back as it.
  [Theory]
  [MemberData(nameof(ValidCases))]
  public void ToString_ValidLink_ReadsBackAsTheSamePackage(
      string link,
      string action,
      string modulePath,
      string? version,
      string variant,
      string? side,
      string argument) {
    LipUri uri = LipUri.Parse(link);

    LipUri canonical = LipUri.Parse(uri.ToString());

    Assert.Equal(action, canonical.Action);
    Assert.Equal(argument, canonical.PackageArgument);
    Assert.Equal(modulePath, canonical.ModulePath);
    Assert.Equal(version, canonical.Version);
    Assert.Equal(variant, canonical.Variant);
    Assert.Equal(side, canonical.Side);
    Assert.Equal(LipUri.Format(modulePath, version, variant, side), uri.ToString());
  }

  [Theory]
  [InlineData("github.com/a/b", "", "", null)]
  [InlineData("github.com/a/b", "v1.0.0", "", null)]
  [InlineData("github.com/a/b", null, "", "Server")]
  [InlineData("Github.com/a/b", null, "", null)]
  [InlineData("github.com/a/b#lua", null, "", null)]
  [InlineData("github.com/a/b", null, "a b", null)]
  public void Format_WhatNoLinkNames_Throws(
      string modulePath, string? version, string variant, string? side) {
    Assert.Throws<ArgumentException>(() => LipUri.Format(modulePath, version, variant, side));
  }

  [Theory]
  [MemberData(nameof(ValidCases))]
  public void TryParse_ValidLink_ReturnsThePackage(
      string link,
      string action,
      string modulePath,
      string? version,
      string variant,
      string? side,
      string argument) {
    Assert.True(LipUri.TryParse(link, out LipUri? uri, out string? error), error);

    Assert.Equal(action, uri.Action);
    Assert.Equal(modulePath, uri.ModulePath);
    Assert.Equal(version, uri.Version);
    Assert.Equal(variant, uri.Variant);
    Assert.Equal(side, uri.Side);
    Assert.Equal(side == LipUri.ClientSide, uri.IsForClient);
    Assert.Equal(argument, uri.PackageArgument);
    Assert.DoesNotContain("side", uri.PackageArgument);
  }

  [Theory]
  [MemberData(nameof(InvalidCases))]
  public void TryParse_InvalidLink_ReturnsWhy(string link) {
    Assert.False(LipUri.TryParse(link, out LipUri? uri, out string? error));

    Assert.Null(uri);
    Assert.False(string.IsNullOrEmpty(error));
  }

  [Fact]
  public void TryParse_TooLongLink_IsInvalid() {
    using JsonDocument fixture = LoadFixture();
    Assert.Equal(LipUri.MaxLength, fixture.RootElement.GetProperty("maxLength").GetInt32());

    string link = "levimc://install/github.com/a/" + new string('b', LipUri.MaxLength);

    Assert.False(LipUri.TryParse(link, out _, out string? error));
    Assert.Contains($"{LipUri.MaxLength}", error);
  }

  [Fact]
  public void TryParse_VersionWithLeadingV_SaysToDropIt() {
    Assert.False(LipUri.TryParse(
        "levimc://install/github.com/a/b?version=v1.2.3", out _, out string? error));

    Assert.Contains("'1.2.3'", error);
  }

  [Fact]
  public void TryParse_UnknownAction_NamesIt() {
    Assert.False(LipUri.TryParse("levimc://uninstall/github.com/a/b", out _, out string? error));

    Assert.Contains("'uninstall'", error);
  }

  [Fact]
  public void Parse_InvalidLink_ThrowsFormatException() {
    FormatException ex = Assert.Throws<FormatException>(() => LipUri.Parse("levimc://install/"));

    Assert.Contains("'levimc://install/'", ex.Message);
  }
}
