using System.Text.Json.Serialization;

namespace Lip.Sdk.Internal.Migration.PackageManifests;

internal record PackageManifestV2Place {
  [JsonPropertyName("src")]
  public required string Src { get; set; }

  [JsonPropertyName("dest")]
  public required string Dest { get; set; }
}
