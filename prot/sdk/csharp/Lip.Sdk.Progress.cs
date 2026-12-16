// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk (progress).
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: the public types and
// members that carry out what the clients of the SDK need (the lip command-line program, and the
// capabilities that the launchers LeviLauncher and LeviLauncher-Android need of all SDKs of lip),
// with every public type that their signatures reach. A public type or member of Lip.Sdk that
// these files do not declare is not part of the API (prot/lip-protocol.7.scd). What the SDK does
// is defined by the other pages of prot/; the doc comments name them.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task or ValueTask is asynchronous). Of the attributes, only those that change how the API is
// called (nullability, [Flags], [Obsolete]) are kept. A type lists its public properties and
// fields, but of its methods and constructors only those that are part of the API; a class
// none of whose constructors is part of the API lists an internal one, so that it gets no
// default one.

namespace Lip.Sdk;

/// <summary>
/// The phase of an operation that a progress bar measures (lip-sdk(3), "Progress"). Its JSON form
/// is the name in snake case: "task", "resolve", "git_fetch", "download", "extract", "place",
/// "scripts", "remove", "cache_clean".
/// </summary>
public enum ProgressStage {
  /// <summary>
  /// The whole operation: packages applied out of the plan.
  /// </summary>
  Task,

  /// <summary>
  /// Resolving the requested packages and solving dependencies.
  /// </summary>
  Resolve,

  /// <summary>
  /// Receiving one git pack: objects or blobs received.
  /// </summary>
  GitFetch,

  /// <summary>
  /// Downloading one URL: bytes received out of its length.
  /// </summary>
  Download,

  /// <summary>
  /// Decompressing an archive before it can be read.
  /// </summary>
  Extract,

  /// <summary>
  /// Copying the files of a package into the workspace.
  /// </summary>
  Place,

  /// <summary>
  /// Running the scripts of a package.
  /// </summary>
  Scripts,

  /// <summary>
  /// Removing the files of a package.
  /// </summary>
  Remove,

  /// <summary>
  /// Deleting the download cache.
  /// </summary>
  CacheClean,
}

/// <summary>
/// What Progress.Current and Progress.Total count (lip-sdk(3), "Progress"). Its JSON form is the
/// name in lowercase: "packages", "objects", "blobs", "bytes", "files", "commands".
/// </summary>
public enum ProgressUnit {
  Packages,
  Objects,
  Blobs,
  Bytes,
  Files,
  Commands,
}

/// <summary>
/// One measured progress update (lip-sdk(3), "Progress"). Every value comes from counted work,
/// never from elapsed time.
///
/// Id identifies one bar: updates with the same Id replace each other. Package is the package the
/// bar belongs to ("id@version"), or "" when none. Current is the amount done so far, Total the
/// amount known to exist; Total 0 means that the total is unknown. Done marks the last update of
/// the bar, whether it completed or was abandoned (e.g. a failed download attempt). Message
/// describes the bar in English, e.g. "Downloading &lt;url&gt;", for a host that shows it; it is
/// not part of the JSON form, whose members are the other seven.
/// </summary>
public sealed record Progress(
    string Id,
    ProgressStage Stage,
    string Package,
    ProgressUnit Unit,
    long Current,
    long Total,
    bool Done,
    string Message = "") {
  /// <summary>
  /// Current out of Total in [0, 100]; for an unknown total, 100 when Done and 0 otherwise.
  /// </summary>
  public double Percentage => throw null!;
}
