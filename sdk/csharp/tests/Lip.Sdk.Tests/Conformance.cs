using System.IO.Compression;
using System.Text.Json;

namespace Lip.Sdk.Tests;

/// The fixtures of tests/sdk/conformance/ (tests/sdk/conformance/README.md), which Lip.Sdk.Tests.csproj links into
/// the output directory below conformance/.
internal static class Conformance {
  /// The absolute path of a fixture, by its path below tests/sdk/conformance/.
  public static string PathOf(params string[] parts) =>
      Path.Join([AppContext.BaseDirectory, "conformance", .. parts]);

  /// A JSON fixture. The caller disposes it.
  public static JsonDocument Json(params string[] parts) =>
      JsonDocument.Parse(File.ReadAllText(PathOf(parts)));

  /// The lines of a JSON Lines fixture, gzipped when its name ends with .gz, each read as JSON.
  /// The caller disposes them.
  public static IEnumerable<JsonDocument> JsonLines(params string[] parts) {
    string path = PathOf(parts);
    using Stream file = File.OpenRead(path);
    using Stream stream = path.EndsWith(".gz", StringComparison.Ordinal)
        ? new GZipStream(file, CompressionMode.Decompress)
        : file;
    using StreamReader reader = new(stream);
    while (reader.ReadLine() is { } line) {
      if (line.Length > 0) {
        yield return JsonDocument.Parse(line);
      }
    }
  }

  /// A string member, or null when it is null.
  public static string? StringOrNull(JsonElement element, string name) =>
      element.GetProperty(name).ValueKind == JsonValueKind.Null
          ? null
          : element.GetProperty(name).GetString();

  /// Fails, with the first of failures, unless there is none of them, or when fewer than least
  /// cases were checked (checkedCases), as when the fixture is not the one expected.
  public static void AssertNone(List<string> failures, int checkedCases, int least) {
    Assert.True(checkedCases >= least, $"Only {checkedCases} cases of the fixture were read.");
    Assert.True(
        failures.Count == 0,
        $"{failures.Count} of {checkedCases} cases fail:\n"
        + string.Join("\n\n", failures.Take(20)));
  }
}
