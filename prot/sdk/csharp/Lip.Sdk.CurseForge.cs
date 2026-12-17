// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.CurseForge (prot/lip-sdk.3.scd, "curseforge").
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: every item of
// prot/lip-sdk.3.scd is declared here, and no public item outside it is part of the API
// (prot/lip-protocol.7.scd). What each operation does is defined by the pages of prot/ named in
// the doc comments.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task is asynchronous). A class none of whose constructors is part of the API lists an internal
// one, so that it gets no default one.

using Lip.Sdk.Host;

namespace Lip.Sdk.CurseForge;

/// <summary>
/// Operations of the module curseforge (prot/lip-sdk.3.scd, "curseforge";
/// prot/lip-package.7.scd, "CurseForge").
/// </summary>
public static class CurseForge {
  /// <summary>
  /// Opens a client of the CurseForge API with the API key that the host provides.
  /// </summary>
  public static CurseForgeClient Open(string apiKey, HostServices host) => throw null!;

  /// <summary>
  /// The package version string of a CurseForge file (fileId and releaseType).
  /// </summary>
  public static string FileVersion(long fileId, int releaseType) => throw null!;

  /// <summary>
  /// Groups files released together as one add-on, mapping each file id to the ids in its group.
  /// </summary>
  public static IReadOnlyDictionary<long, IReadOnlyList<long>> FileGroups(
      IReadOnlyList<CurseForgeFile> files) => throw null!;
}

/// <summary>
/// A client of the CurseForge API (prot/lip-sdk.3.scd, "curseforge").
/// </summary>
public sealed class CurseForgeClient {
  internal CurseForgeClient() => throw null!;

  public string ApiKey { get; }

  /// <summary>
  /// Lists the package versions of curseforge.com/&lt;project&gt; (prot/lip-package.7.scd,
  /// "CurseForge").
  /// </summary>
  public Task<IReadOnlyList<string>> PackagesAsync(
      long project,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Browses CurseForge projects in pages of 50, up to 10000 (prot/lip-tui.1.scd, "CurseForge").
  /// </summary>
  public Task<CurseForgeFeed> BrowseAsync(
      string? search,
      int sort,
      int index,
      CancellationToken cancellationToken = default) => throw null!;
}

/// <summary>
/// Metadata of one file of a CurseForge project, used by CurseForge.FileGroups.
/// </summary>
public sealed record CurseForgeFile(
    long Id,
    string FileName,
    int ReleaseType,
    IReadOnlyList<string> GameVersions,
    DateTimeOffset FileDate);

/// <summary>
/// One page of CurseForge browsing results (prot/lip-sdk.3.scd, "curseforge").
/// </summary>
public sealed record CurseForgeFeed(IReadOnlyList<CurseForgeProject> Items, long Total);

/// <summary>
/// A CurseForge project in a browsing feed (prot/lip-sdk.3.scd, "curseforge").
/// </summary>
public sealed record CurseForgeProject(
    string Id,
    string Name,
    string Summary,
    string Owner,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> GameVersions,
    long? Downloads,
    string Updated,
    string Created,
    string Url);
