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

/// <summary>A git repository over HTTPS.</summary>
public sealed class GitRemote {
  public GitRemote(Uri url, HostServices host) => throw null!;

  public Uri Url { get; }

  public HostServices Host { get; }

  public Task<IReadOnlyDictionary<string, string>> ListRefsAsync(
      IReadOnlyList<string> prefixes,
      CancellationToken cancellationToken = default) => throw null!;
}
