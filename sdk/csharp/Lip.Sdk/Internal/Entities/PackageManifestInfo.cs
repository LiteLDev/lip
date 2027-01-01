using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Lip.Sdk.Internal.Entities;

/// The info of a tooth.json of format 3; a member is null when the tooth.json does not have it.
internal partial record PackageManifestInfo {
  [JsonPropertyName("name")]
  public string? Name { get; init; }

  [JsonPropertyName("description")]
  public string? Description { get; init; }

  [JsonPropertyName("tags")]
  public List<string>? Tags {
    get;
    init {
      string? invalidTag = value?.FirstOrDefault(tag => !TagRegex().IsMatch(tag));
      field = (invalidTag is null)
          ? value
          : throw new FormatException(
              $"In tooth.json, the tag '{invalidTag}' in info.tags is not valid: a tag is "
              + "lowercase letters, digits and '-', optionally followed by ':' and more of them, "
              + "e.g. type:mod.");
    }
  }

  [GeneratedRegex(@"^[a-z0-9-]+(:[a-z0-9-]+)?$")]
  private static partial Regex TagRegex();

  [JsonPropertyName("avatar_url")]
  public string? AvatarUrl { get; init; }
}
