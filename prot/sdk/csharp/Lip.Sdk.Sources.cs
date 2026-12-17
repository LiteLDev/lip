// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Sources (prot/lip-sdk.3.scd, "sources").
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

namespace Lip.Sdk.Sources;

/// <summary>
/// Operations of the module sources (prot/lip-sdk.3.scd, "sources"; prot/lip-package.7.scd,
/// "Terms", "Remote repositories").
/// </summary>
public static class Sources {
  /// <summary>
  /// Opens a directory archive at path.
  /// </summary>
  public static IArchiveSource Directory(string path) => throw null!;

  /// <summary>
  /// Opens a ZIP archive at path.
  /// </summary>
  public static IArchiveSource Zip(string path) => throw null!;
}

/// <summary>
/// A directory or ZIP archive source (prot/lip-sdk.3.scd, "sources").
/// </summary>
public interface IArchiveSource : IDisposable {
  IReadOnlyList<string> Files();

  Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default);
}

/// <summary>
/// In-memory cache of git objects fetched by GitRemote; writes no file (prot/lip-sdk.3.scd,
/// "sources").
/// </summary>
public sealed class ObjectCache {
  public ObjectCache() => throw null!;
}

/// <summary>
/// A git repository over HTTPS using Git protocol version 2 with User-Agent
/// "git/2.0 (&lt;appName&gt;)" (prot/lip-sdk.3.scd, "sources").
/// </summary>
public sealed class GitRemote {
  public GitRemote(
      Uri url,
      HostServices host,
      string? githubProxy = null,
      ObjectCache? cache = null) => throw null!;

  public Uri Url { get; }

  public HostServices Host { get; }

  public string? GithubProxy { get; }

  public ObjectCache? Cache { get; }

  public Task<IReadOnlyDictionary<string, string>> ListRefsAsync(
      IReadOnlyList<string> prefixes,
      CancellationToken cancellationToken = default) => throw null!;

  public Task<IReadOnlyList<string>> ListTreeAsync(
      string commit,
      CancellationToken cancellationToken = default) => throw null!;

  public Task<IReadOnlyDictionary<string, byte[]>> FetchBlobsAsync(
      string commit,
      IReadOnlyList<string> paths,
      CancellationToken cancellationToken = default) => throw null!;
}
