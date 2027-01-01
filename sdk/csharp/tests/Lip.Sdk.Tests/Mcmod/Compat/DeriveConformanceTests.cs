using System.Text;
using System.Text.Json;
using Lip.Sdk.Internal.Json;
using Lip.Sdk.Internal.Mcmod;
using Semver;

namespace Lip.Sdk.Tests.Mcmod.Compat;

/// The package file derived from a tooth.json (protocol/lip-compatibility.7.scd, "tooth.json"),
/// verified against tests/sdk/conformance/migrate/derive.jsonl.gz: for each tooth.json and environment
/// (with the tag version, when given, as the version of the package), the package file written
/// as TOML, or the kind of failure: "format" for a package format error, "other" for any other.
public class DeriveConformanceTests {
  [Fact]
  public void Derive_EveryFixtureToothJson_GivesWhatTheFixtureSays() {
    List<string> failures = [];
    int rows = 0;
    int cases = 0;
    foreach (JsonDocument line in Conformance.JsonLines("migrate", "derive.jsonl.gz")) {
      using (line) {
        rows++;
        JsonElement row = line.RootElement;
        string name = row.GetProperty("name").GetString()!;
        byte[] tooth = Encoding.UTF8.GetBytes(row.GetProperty("tooth").GetString()!);
        foreach (JsonElement result in row.GetProperty("results").EnumerateArray()) {
          cases++;
          string side = result.GetProperty("side").GetString()!;
          string platform = result.GetProperty("platform").GetString()!;
          string? tag = result.TryGetProperty("tag", out JsonElement t) ? t.GetString() : null;
          string? toml = result.TryGetProperty("toml", out JsonElement m) ? m.GetString() : null;
          string? err = result.TryGetProperty("err", out JsonElement e) ? e.GetString() : null;
          string where = $"{name} {side} {platform}" + (tag is null ? "" : $" tag {tag}");

          string got;
          try {
            Assert.True(McmodSideExtensions.TryParse(side, out McmodSide parsed), where);
            PackageFileDocument file = PackageDocument.ParseToothJson(tooth).ReadFor(
                new LipEnvironment(parsed, platform),
                tag is null ? null : SemVersion.Parse(tag, SemVersionStyles.Strict));
            got = TomlJson.Serialize(file.Json);
          }
          catch (PackageFormatException) {
            got = "error: format";
          }
          catch (Exception ex) when (ex is not Xunit.Sdk.XunitException) {
            got = "error: other";
          }

          string want = toml ?? $"error: {err}";
          if (got != want) {
            failures.Add($"{where}:\n  got:\n{got}\n  want:\n{want}");
          }
        }
      }
    }

    Assert.True(rows >= 400, $"Only {rows} rows of the fixture were read.");
    Conformance.AssertNone(failures, cases, 2000);
  }
}
