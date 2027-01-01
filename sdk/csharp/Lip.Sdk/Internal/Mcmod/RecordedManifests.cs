using System.Collections.Concurrent;
using System.Text.Json;

namespace Lip.Sdk.Internal.Mcmod;

/// The package files that the state file records, parsed once per operation: an operation reads
/// the entry of an installed package several times. Outside a scope (Begin), each is parsed
/// anew.
internal sealed class RecordedManifests {
  private static readonly AsyncLocal<RecordedManifests?> s_current = new();

  private readonly ConcurrentDictionary<JsonElement, PackageFileDocument> _parsed = new();

  /// Starts reusing the package files parsed in the calling flow. Call it in the method of the
  /// operation itself, so that what that method awaits sees the scope.
  public static void Begin() => s_current.Value = new RecordedManifests();

  /// PackageFileParser.Parse of a recorded package file.
  public static PackageFileDocument Parse(JsonElement manifest) {
    if (s_current.Value is not { } scope || manifest.ValueKind != JsonValueKind.Object) {
      return PackageFileParser.Parse(manifest);
    }

    if (!scope._parsed.TryGetValue(manifest, out PackageFileDocument? document)) {
      document = PackageFileParser.Parse(manifest);
      scope._parsed[manifest] = document;
    }

    return document;
  }
}
