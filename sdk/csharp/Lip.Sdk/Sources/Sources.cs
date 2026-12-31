using System.IO.Abstractions;
using Flurl;
using Lip.Sdk.Git;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;

namespace Lip.Sdk.Sources;

/// Operations of the module sources (protocol/lip-sdk.3.scd, "sources"; protocol/lip-package.7.scd,
/// "Terms", "Remote repositories").
public static class Sources {
  /// Opens a directory archive at path.
  public static IArchiveSource Directory(string path) {
    ArgumentNullException.ThrowIfNull(path);
    IFileSystem fs = SdkTestHooks.FileSystemForPath(path);
    string full = fs.Path.GetFullPath(path);
    if (!fs.Directory.Exists(full)) {
      throw new LipException(
          ErrorCodes.PkgLocalNotFound, $"The directory '{path}' does not exist.");
    }

    return new SourceAdapter(new DirectorySource(fs, full));
  }

  /// Opens a ZIP archive at path.
  public static IArchiveSource Zip(string path) {
    ArgumentNullException.ThrowIfNull(path);
    IFileSystem fs = SdkTestHooks.FileSystemForPath(path);
    string full = fs.Path.GetFullPath(path);
    if (!fs.File.Exists(full)) {
      throw new LipException(
          ErrorCodes.PkgLocalNotFound, $"The ZIP archive '{path}' does not exist.");
    }

    Blob content;
    try {
      content = fs.FileInfo.New(full).Length >= BlobStore.DefaultLargeFrom
          ? new FileBlob(BlobStore.OpenShared(fs, full))
          : new MemoryBlob(fs.File.ReadAllBytes(full));
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed, $"Cannot read ZIP archive '{path}': {ex.Message}", ex);
    }

    ZipSource source = new(content, $"the ZIP archive '{path}'");
    try {
      // Validate ZIP structure up front.
      _ = source.Keys;
    }
    catch (InvalidDataException ex) {
      content.Dispose();
      throw new LipException(ErrorCodes.PkgInvalidPackage, ex.Message, ex);
    }

    return new SourceAdapter(source, content);
  }

  private sealed class SourceAdapter(ISource inner, IDisposable? owned = null)
      : IArchiveSource, IStreamArchiveReader {
    private bool _disposed;

    public IReadOnlyList<string> Files() {
      ObjectDisposedException.ThrowIf(_disposed, this);
      try {
        return [.. inner.Keys];
      }
      catch (LipException) {
        throw;
      }
      catch (Exception ex) {
        throw new LipException(ErrorCodes.PkgInvalidPackage, ex.Message, ex);
      }
    }

    public async Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default) {
      await using Stream stream = await OpenStreamAsync(file, cancellationToken);
      try {
        return await ArchiveStreams.ReadAll(stream, cancellationToken);
      }
      catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
        throw new LipException(ErrorCodes.PkgTaskCancelled, "Reading archive entry was cancelled.", ex);
      }
      catch (Exception ex) when (ex is not LipException) {
        throw new LipException(ErrorCodes.PkgOperationFailed, ex.Message, ex);
      }
    }

    public async Task<Stream> OpenStreamAsync(
        string file, CancellationToken cancellationToken = default) {
      ObjectDisposedException.ThrowIf(_disposed, this);
      cancellationToken.ThrowIfCancellationRequested();
      try {
        return await inner.OpenRead(file);
      }
      catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
        throw new LipException(ErrorCodes.PkgTaskCancelled, "Reading archive entry was cancelled.", ex);
      }
      catch (ArgumentException ex) {
        throw new LipException(ErrorCodes.PkgLocalNotFound, ex.Message, ex);
      }
      catch (LipException) {
        throw;
      }
      catch (Exception ex) {
        throw new LipException(ErrorCodes.PkgOperationFailed, ex.Message, ex);
      }
    }

    public void Dispose() {
      _disposed = true;
      owned?.Dispose();
    }
  }
}

/// A directory or ZIP archive source (protocol/lip-sdk.3.scd, "sources"), extending IArchiveReader.
public interface IArchiveSource : Host.IArchiveReader {
}

/// Reads the files of archives exchanged with the host (protocol/lip-sdk.3.scd, "host").
internal static class ArchiveStreams {
  /// The content of a file of a host's archive: through OpenStreamAsync when it has that.
  public static async Task<Stream> Open(
      Host.IArchiveReader archive, string file, CancellationToken cancellationToken) =>
      archive is IStreamArchiveReader streams
          ? await streams.OpenStreamAsync(file, cancellationToken)
          : new MemoryStream(await archive.OpenAsync(file, cancellationToken), writable: false);

  public static async Task<byte[]> ReadAll(Stream stream, CancellationToken cancellationToken) {
    using MemoryStream ms = stream.CanSeek && stream.Length <= Array.MaxLength
        ? new MemoryStream((int)stream.Length)
        : new MemoryStream();
    await stream.CopyToAsync(ms, cancellationToken);
    return ms.Length == ms.Capacity ? ms.GetBuffer() : ms.ToArray();
  }
}

/// Adapts an internal ISource to the public Lip.Sdk.Host.IArchiveReader interface.
internal sealed class SourceArchiveReader(ISource inner, IReadOnlyList<string>? files = null)
    : IStreamArchiveReader {
  private readonly ISource _inner = inner;
  private readonly IReadOnlyList<string> _files = files ?? [.. inner.Keys];

  /// The source that this reader gives.
  public ISource Inner => _inner;

  public IReadOnlyList<string> Files() => _files;

  public async Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default) {
    cancellationToken.ThrowIfCancellationRequested();
    await using Stream stream = await _inner.OpenRead(file);
    return await ArchiveStreams.ReadAll(stream, cancellationToken);
  }

  public Task<Stream> OpenStreamAsync(string file, CancellationToken cancellationToken = default) {
    cancellationToken.ThrowIfCancellationRequested();
    return _inner.OpenRead(file);
  }

  public void Dispose() { }
}

/// Adapts a host Lip.Sdk.Host.IArchiveReader to the internal ISource interface.
internal sealed class ArchiveReaderSource(Host.IArchiveReader inner) : ISource {
  private readonly Host.IArchiveReader _inner = inner;

  public IEnumerable<string> Keys => _inner.Files();

  public Task<Stream> OpenRead(string key) =>
      ArchiveStreams.Open(_inner, key, OperationScope.Token);
}

/// A composite ISource combining an explicit manifest with optional additional archive files.
internal sealed class ProvidedPackageSource(byte[] manifest, Host.IArchiveReader? archive) : ISource {
  private readonly byte[] _manifest = manifest;
  private readonly Host.IArchiveReader? _archive = archive;

  public IEnumerable<string> Keys {
    get {
      yield return Mcmod.PackageFormat.FileName;
      if (_archive is null) {
        yield break;
      }

      foreach (string file in _archive.Files()) {
        if (!string.Equals(file, Mcmod.PackageFormat.FileName, StringComparison.Ordinal)) {
          yield return file;
        }
      }
    }
  }

  public async Task<Stream> OpenRead(string key) {
    if (string.Equals(key, Mcmod.PackageFormat.FileName, StringComparison.Ordinal)) {
      return new MemoryStream(_manifest, writable: false);
    }

    if (_archive is null) {
      throw new FileNotFoundException($"The package has no file '{key}'.");
    }

    return await ArchiveStreams.Open(_archive, key, OperationScope.Token);
  }
}

/// In-memory cache of git objects fetched by GitRemote; writes no file (protocol/lip-sdk.3.scd,
/// "sources").
public sealed class ObjectCache {
  internal GitObjectCache Inner { get; } = new();

  public ObjectCache() { }
}

/// A git repository over HTTPS using Git protocol version 2 with User-Agent
/// "git/2.0 (&lt;appName&gt;)" (protocol/lip-sdk.3.scd, "sources").
public sealed class GitRemote {
  private readonly GitRemoteClient _client;

  public GitRemote(
      Uri url,
      HostServices host,
      string? githubProxy = null,
      ObjectCache? cache = null) {
    ArgumentNullException.ThrowIfNull(url);
    ArgumentNullException.ThrowIfNull(host);
    ArgumentNullException.ThrowIfNull(host.Environment);
    if (githubProxy is { Length: > 0 } && !Config.Config.IsValidGithubProxy(githubProxy)) {
      throw new LipException(
          ErrorCodes.PkgInvalidGithubProxy,
          $"'{githubProxy}' is not a valid GitHub proxy URL.");
    }

    Url = url;
    Host = host;
    GithubProxy = githubProxy;
    Cache = cache;
    Url? proxyUrl = string.IsNullOrEmpty(githubProxy) ? null : Flurl.Url.Parse(githubProxy);
    _client = new GitRemoteClient(proxyUrl, cache?.Inner, host.Environment);
  }

  public Uri Url { get; }

  public HostServices Host { get; }

  public string? GithubProxy { get; }

  public ObjectCache? Cache { get; }

  public async Task<IReadOnlyDictionary<string, string>> ListRefsAsync(
      IReadOnlyList<string> prefixes,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(prefixes);
    HostEnvironment.Use(Host.Environment);
    OperationScope.UseToken(cancellationToken);
    try {
      cancellationToken.ThrowIfCancellationRequested();
      IReadOnlyList<GitRemoteRef> refs = await _client.ListRefs(
          Flurl.Url.Parse(Url.AbsoluteUri), prefixes);
      cancellationToken.ThrowIfCancellationRequested();
      Dictionary<string, string> result = new(StringComparer.Ordinal);
      foreach (GitRemoteRef r in refs) {
        result[r.Name] = r.PeeledObjectId ?? r.ObjectId;
      }

      return result;
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Listing git refs was cancelled.", ex);
    }
    catch (LipException) {
      throw;
    }
    catch (Exception ex) {
      throw new LipException(ErrorCodes.PkgDownloadFailed, ex.Message, ex);
    }
  }

  public async Task<IReadOnlyList<string>> ListTreeAsync(
      string commit,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(commit);
    HostEnvironment.Use(Host.Environment);
    OperationScope.UseToken(cancellationToken);
    try {
      cancellationToken.ThrowIfCancellationRequested();
      IReadOnlyList<GitTreeEntry> entries = await _client.ListTree(
          Flurl.Url.Parse(Url.AbsoluteUri), commit);
      cancellationToken.ThrowIfCancellationRequested();
      return [.. entries.Select(e => e.Path)];
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Listing git tree was cancelled.", ex);
    }
    catch (ArgumentException ex) {
      throw new LipException(ErrorCodes.PkgInvalidArgument, ex.Message, ex);
    }
    catch (LipException) {
      throw;
    }
    catch (Exception ex) {
      throw new LipException(ErrorCodes.PkgDownloadFailed, ex.Message, ex);
    }
  }

  public async Task<IReadOnlyDictionary<string, byte[]>> FetchBlobsAsync(
      string commit,
      IReadOnlyList<string> paths,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(commit);
    ArgumentNullException.ThrowIfNull(paths);
    HostEnvironment.Use(Host.Environment);
    OperationScope.UseToken(cancellationToken);
    try {
      cancellationToken.ThrowIfCancellationRequested();
      Url repoUrl = Flurl.Url.Parse(Url.AbsoluteUri);
      IReadOnlyList<GitTreeEntry> tree = await _client.ListTree(repoUrl, commit);
      Dictionary<string, GitTreeEntry> byPath = tree.ToDictionary(
          e => e.Path, StringComparer.Ordinal);
      Dictionary<string, List<string>> pathsByBlobId = new(StringComparer.Ordinal);
      foreach (string path in paths) {
        if (byPath.TryGetValue(path, out GitTreeEntry? entry)) {
          if (!pathsByBlobId.TryGetValue(entry.ObjectId, out List<string>? list)) {
            pathsByBlobId[entry.ObjectId] = list = [];
          }

          list.Add(path);
        }
      }

      Dictionary<string, byte[]> result = new(StringComparer.Ordinal);
      if (pathsByBlobId.Count == 0) {
        return result;
      }

      await _client.FetchBlobs(repoUrl, [.. pathsByBlobId.Keys], async (objectId, stream) => {
        cancellationToken.ThrowIfCancellationRequested();
        using MemoryStream ms = new();
        await stream.CopyToAsync(ms, cancellationToken);
        byte[] bytes = ms.ToArray();
        if (pathsByBlobId.TryGetValue(objectId, out List<string>? matchingPaths)) {
          foreach (string p in matchingPaths) {
            result[p] = bytes;
          }
        }
      });
      return result;
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Fetching git blobs was cancelled.", ex);
    }
    catch (ArgumentException ex) {
      throw new LipException(ErrorCodes.PkgInvalidArgument, ex.Message, ex);
    }
    catch (LipException) {
      throw;
    }
    catch (Exception ex) {
      throw new LipException(ErrorCodes.PkgDownloadFailed, ex.Message, ex);
    }
  }
}
