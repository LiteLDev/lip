namespace Lip.Sdk.Host;

/// A stage of a task of the SDK (prot/lip-sdk.3.scd, "Progress").
public enum ProgressStage {
  Task,
  Resolve,
  GitFetch,
  Download,
  Extract,
  Place,
  Scripts,
  Remove,
  CacheClean,
}

/// What the Current and Total of a progress count (prot/lip-sdk.3.scd, "Progress").
public enum ProgressUnit {
  Packages,
  Objects,
  Blobs,
  Bytes,
}

/// The progress of a task of the SDK (prot/lip-sdk.3.scd, "Progress"): Id names the task, Package
/// the package it is for, if any; Total 0 means unknown; Done is true once, when the task ends.
public sealed record Progress(
    string Id,
    ProgressStage Stage,
    string? Package,
    ProgressUnit Unit,
    long Current,
    long Total,
    bool Done);
