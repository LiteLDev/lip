using System.Text;
using System.Text.Json;
using Lip.Sdk.Internal.Json;

namespace Lip.Sdk.Tests.Json;

/// Reading TOML (protocol/lip-protocol.7.scd, "TOML files"), verified against
/// tests/sdk/conformance/parse/tomlparse.jsonl.gz: what each input reads as, or how reading it fails.
///
/// A file that is not valid TOML is one that Tomlyn rejects, and the message that follows "The
/// file is not valid TOML: " is Tomlyn's, which tells where and why in words of its own: only
/// that the file is rejected so is compared. Every other message, lip's own, is compared whole.
public class TomlParseConformanceTests {
  private const string Syntax = "TomlFormatException: The file is not valid TOML: ";

  /// The version of .NET that lip is built for, and the fixture was recorded with.
  private const int TargetRuntime = 10;

  /// Inputs that read otherwise on a later version of .NET than lip is built for, which it is
  /// never published with: from .NET 11 on, Tomlyn reads the time 24:00, which .NET 10 does not
  /// parse, as midnight, which lip then rejects as a time.
  private static readonly HashSet<string> _laterRuntimeDiffers = ["a = 24:00"];

  [Fact]
  public void Parse_EveryFixtureInput_ReadsAsTheFixtureSays() {
    List<string> failures = [];
    int cases = 0;
    foreach (JsonDocument line in Conformance.JsonLines("parse", "tomlparse.jsonl.gz")) {
      using (line) {
        cases++;
        JsonElement row = line.RootElement;
        byte[] input = Convert.FromBase64String(row.GetProperty("in").GetString()!);
        string want = Outcome(
            row.GetProperty("kind").GetString()!, row.GetProperty("out").GetString()!);

        string got;
        try {
          using JsonDocument document = TomlJson.Parse(input);
          got = Outcome("OK", document.RootElement.GetRawText());
        }
        catch (Exception ex) {
          got = Outcome("ERR", $"{ex.GetType().Name}: {ex.Message}");
        }

        string text = Encoding.UTF8.GetString(input);
        if (got != want
            && !(Environment.Version.Major > TargetRuntime && _laterRuntimeDiffers.Contains(text))) {
          failures.Add($"TOML {JsonSerializer.Serialize(text)}\n  got:  {got}\n  want: {want}");
        }
      }
    }

    Conformance.AssertNone(failures, cases, 9000);
  }

  /// What is compared of a result: the JSON value read, the whole message of a failure other
  /// than Tomlyn's, or that Tomlyn rejects the file.
  private static string Outcome(string kind, string output) =>
      kind == "OK" ? $"OK {output}"
      : output.StartsWith(Syntax, StringComparison.Ordinal) ? "ERR not valid TOML"
      : $"ERR {output}";
}
