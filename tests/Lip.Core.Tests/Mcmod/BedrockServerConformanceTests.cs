using System.Text.Json;
using Lip.Core.Mcmod;
using Semver;

namespace Lip.Core.Tests.Mcmod;

/// The packages of the server that a builds list names (protocol/lip-package.md, "The server"),
/// verified against conformance/server/packages.json, which holds those of the real builds list
/// conformance/server/bds-versions.json.
public class BedrockServerConformanceTests {
  [Fact]
  public void Parse_RealBuildsList_NamesThePackagesTheFixtureSays() {
    using JsonDocument fixture = Conformance.Json("server", "packages.json");
    string file = fixture.RootElement.GetProperty("file").GetString()!;
    BedrockServer server =
        BedrockServer.Parse(File.ReadAllText(Conformance.PathOf(file.Split('/'))));

    JsonElement[] packages = [.. fixture.RootElement.GetProperty("packages").EnumerateArray()];
    Assert.Equal(
        packages.Select(p => p.GetProperty("version").GetString()!),
        server.Versions.Select(v => v.ToString()));
    foreach (JsonElement package in packages) {
      SemVersion version = SemVersion.Parse(
          package.GetProperty("version").GetString()!, SemVersionStyles.Strict);
      JsonElement variants = server.PackageFile(version).GetProperty("variants");
      Dictionary<string, string> expected = package.GetProperty("variants").EnumerateObject()
          .ToDictionary(v => v.Name, v => v.Value.GetString()!, StringComparer.Ordinal);
      Assert.Equal(
          expected.Keys.Order(StringComparer.Ordinal),
          variants.EnumerateObject().Select(v => v.Name).Order(StringComparer.Ordinal));
      foreach ((string variant, string build) in expected) {
        string url = variants.GetProperty(variant)[0].GetProperty("assets")[0]
            .GetProperty("urls")[0].GetString()!;
        Assert.True(
            url.EndsWith($"/bedrock-server-{build}.zip", StringComparison.Ordinal),
            $"{version} '{variant}': {url}");
      }
    }
  }
}
