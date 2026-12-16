using System.Text.Json.Serialization;

namespace Lip.Sdk;

/// The phase of an operation that a progress bar measures (lip-sdk(3), "Progress"). Its JSON form
/// is the name in snake case: "task", "resolve", "git_fetch", "download", "extract", "place",
/// "scripts", "remove", "cache_clean".
[JsonConverter(typeof(JsonStringEnumConverter<ProgressStage>))]
public enum ProgressStage {
  /// The whole operation: packages applied out of the plan.
  [JsonStringEnumMemberName("task")]
  Task,

  /// Resolving the requested packages and solving dependencies.
  [JsonStringEnumMemberName("resolve")]
  Resolve,

  /// Receiving one git pack: objects or blobs received.
  [JsonStringEnumMemberName("git_fetch")]
  GitFetch,

  /// Downloading one URL: bytes received out of its length.
  [JsonStringEnumMemberName("download")]
  Download,

  /// Decompressing an archive before it can be read.
  [JsonStringEnumMemberName("extract")]
  Extract,

  /// Copying the files of a package into the workspace.
  [JsonStringEnumMemberName("place")]
  Place,

  /// Running the scripts of a package.
  [JsonStringEnumMemberName("scripts")]
  Scripts,

  /// Removing the files of a package.
  [JsonStringEnumMemberName("remove")]
  Remove,

  /// Deleting the download cache.
  [JsonStringEnumMemberName("cache_clean")]
  CacheClean,
}

/// What Progress.Current and Progress.Total count (lip-sdk(3), "Progress"). Its JSON form is the
/// name in lowercase: "packages", "objects", "blobs", "bytes", "files", "commands".
[JsonConverter(typeof(JsonStringEnumConverter<ProgressUnit>))]
public enum ProgressUnit {
  [JsonStringEnumMemberName("packages")]
  Packages,

  [JsonStringEnumMemberName("objects")]
  Objects,

  [JsonStringEnumMemberName("blobs")]
  Blobs,

  [JsonStringEnumMemberName("bytes")]
  Bytes,

  [JsonStringEnumMemberName("files")]
  Files,

  [JsonStringEnumMemberName("commands")]
  Commands,
}

/// One measured progress update (lip-sdk(3), "Progress"). Every value comes from counted work,
/// never from elapsed time.
///
/// Id identifies one bar: updates with the same Id replace each other. Package is the package the
/// bar belongs to ("id@version"), or "" when none. Current is the amount done so far, Total the
/// amount known to exist; Total 0 means that the total is unknown. Done marks the last update of
/// the bar, whether it completed or was abandoned (e.g. a failed download attempt). Message
/// describes the bar in English, e.g. "Downloading &lt;url&gt;", for a host that shows it; it is
/// not part of the JSON form, whose members are the other seven.
public sealed record Progress(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("stage")] ProgressStage Stage,
    [property: JsonPropertyName("package")] string Package,
    [property: JsonPropertyName("unit")] ProgressUnit Unit,
    [property: JsonPropertyName("current")] long Current,
    [property: JsonPropertyName("total")] long Total,
    [property: JsonPropertyName("done")] bool Done,
    [property: JsonIgnore] string Message = "") {
  /// Current out of Total in [0, 100]; for an unknown total, 100 when Done and 0 otherwise.
  [JsonIgnore]
  public double Percentage =>
      Total > 0 ? Math.Clamp(100.0 * Current / Total, 0, 100) : Done ? 100 : 0;
}
