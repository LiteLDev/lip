using System.Text.Json.Serialization;

namespace Lip.Sdk.Host;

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

/// The progress of a task of the SDK (protocol/lip-sdk.3.scd, "Progress"), measured from counted
/// work, never from elapsed time: Id names the task (the bar), and records of the same Id replace
/// each other; Package the package it is for ("<identity>@<version>"), if any; Current how much is
/// done; Total how much there is, 0 when it is not known; Done is true once, when the task ends,
/// whether it completed or was given up. Its JSON form has these seven members.
public sealed record Progress(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("stage")] ProgressStage Stage,
    [property: JsonPropertyName("package")] string? Package,
    [property: JsonPropertyName("unit")] ProgressUnit Unit,
    [property: JsonPropertyName("current")] long Current,
    [property: JsonPropertyName("total")] long Total,
    [property: JsonPropertyName("done")] bool Done) {
  /// Current out of Total in [0, 100]; for an unknown total, 100 when Done and 0 otherwise.
  [JsonIgnore]
  internal double Percentage =>
      Total > 0 ? Math.Clamp(100.0 * Current / Total, 0, 100) : Done ? 100 : 0;
}
