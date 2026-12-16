using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Json;

namespace Lip.Sdk.Mcmod;

/// Reads the dependencies of a package file whatever fake dependencies it has
/// (prot/lip-package.7.scd, "Dependency kinds"): "@library" marks a library and any other key
/// that starts with '@', but "@modpack", is ignored, so neither changes what a package depends on.
internal static class FakeDependencies {
  /// The package file of a manifest of a state file without the keys of "deps" that start with
  /// '@' other than "@modpack". Throws PackageFormatException as PackageFileParser.Parse does.
  internal static PackageFile Parse(JsonElement manifest) {
    if (JsonNode.Parse(manifest.GetRawText()) is not JsonObject root
        || root["variants"] is not JsonObject variants) {
      return PackageFileParser.Parse(manifest);
    }

    bool changed = false;
    foreach (JsonNode? entries in variants.Select(v => v.Value)) {
      foreach (JsonObject deps in (entries as JsonArray ?? [])
          .Select(e => (e as JsonObject)?["deps"]).OfType<JsonObject>()) {
        foreach (string key in deps.Select(d => d.Key)
            .Where(k => k.StartsWith('@') && k != VirtualDependency.Modpack).ToList()) {
          deps.Remove(key);
          changed = true;
        }
      }
    }

    return changed
        ? PackageFileParser.Parse(JsonSerializer.SerializeToElement<JsonNode>(root, LipJsonContext.Default.JsonNode))
        : PackageFileParser.Parse(manifest);
  }
}
