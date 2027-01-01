using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lip.Sdk.Internal.Migration.PackageManifests;

internal record PackageManifestV1Information {
  [JsonExtensionData]
  public Dictionary<string, JsonElement>? Data { get; set; }
}
