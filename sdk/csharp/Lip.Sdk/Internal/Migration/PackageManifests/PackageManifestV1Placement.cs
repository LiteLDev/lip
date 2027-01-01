using System.Text.Json.Serialization;

namespace Lip.Sdk.Internal.Migration.PackageManifests;

internal record PackageManifestV1Placement {
  [JsonPropertyName("source")]
  public required string Source { get; set; }

  [JsonPropertyName("destination")]
  public required string Destination { get; set; }

  [JsonPropertyName("GOOS")]
  public string? GOOS { get; set; }

  [JsonPropertyName("GOARCH")]
  public string? GOARCH { get; set; }
}
