using System.Text.Json;
using Lip.Sdk.Internal.Mcmod;
using Semver;

namespace Lip.Sdk.Tests.Mcmod;

/// The versions of the game that a builds list names, with the build of each platform,
/// verified against tests/sdk/conformance/server/packages.json, which holds those of the real builds list
/// tests/sdk/conformance/server/bds-versions.json.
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
      Dictionary<string, string> expected = package.GetProperty("variants").EnumerateObject()
          .ToDictionary(v => v.Name, v => v.Value.GetString()!, StringComparer.Ordinal);
      foreach ((string variant, string build) in expected) {
        Assert.Equal(
            build,
            server.Build(variant == VirtualGame.LinuxBuild ? "linux-x64" : "win-x64", version));
      }
    }
  }
}
