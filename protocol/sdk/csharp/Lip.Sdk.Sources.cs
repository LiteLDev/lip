// The declarations of the lip SDK for C#. What they do is defined by protocol/lip-sdk.3.scd.

using Lip.Sdk.Host;

namespace Lip.Sdk.Sources;

/// <summary>Operations of the module sources.</summary>
public static class Sources {
  /// <summary>Opens a directory archive at path.</summary>
  public static IArchiveSource Directory(string path) => throw null!;

  /// <summary>Opens a ZIP archive at path.</summary>
  public static IArchiveSource Zip(string path) => throw null!;
}

/// <summary>A directory or ZIP archive source, extending IArchiveReader.</summary>
public interface IArchiveSource : IArchiveReader {
}

/// <summary>In-memory cache of git objects fetched by GitRemote; writes no file.</summary>
public sealed class ObjectCache {
  public ObjectCache() => throw null!;
}

/// <summary>A git repository over HTTPS.</summary>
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
