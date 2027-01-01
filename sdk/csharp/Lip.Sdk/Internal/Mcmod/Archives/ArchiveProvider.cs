using System.Collections.Concurrent;
using System.IO.Abstractions;
using System.Runtime.ExceptionServices;
using Flurl;
using Lip.Sdk.Internal.Git;
using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Mcmod.Compat;
using Lip.Sdk.Internal.Services;
using Lip.Sdk.Internal.Sources;
using Semver;

namespace Lip.Sdk.Internal.Mcmod;

/// Obtains archives of sources and assets (protocol/lip-package.7.scd, "Sources" and "Resolution" step
/// 1; protocol/lip-workspace.7.scd, "Installing and uninstalling" step 2 and "Operations").
///
/// Downloaded ZIP archives and assets are cached under the key of their URL (CacheKeys.Http), so a
/// URL is downloaded once until Forget, and read into memory when opened, or from its file when
/// large. Local ZIP files are copied, not cached. Local directories are read where they are. git archives are lazy
/// GitTreeSources: only the tree is listed, and only the blobs read are fetched, on every read,
/// never through the cache. A ref (branch, tag) is resolved with ls-refs; a rev must be a full
/// commit id, since an abbreviated one cannot be resolved without fetching the history.
///
/// Local paths that the Core SDK does not natively recognize (*.toml, *.mcmodpack, or ZIP/directory
/// archives with lip.toml or tooth.json at their root) are delegated to ISourceProvider
/// (protocol/lip-sdk.3.scd, "Host interfaces").
internal class ArchiveProvider(
    IGitRemoteClient gitRemoteClient,
    ICacheService cacheService,
    IFileSystem fileSystem,
    IFileDownloader fileDownloader,
    ArchiveMemory? memory = null,
    ISourceProvider? sourceProvider = null) : IArchiveProvider {
  private const string _headsRefPrefix = "refs/heads/";
  private const string _tagsRefPrefix = "refs/tags/";
  private const string _versionTagRefPrefix = $"{_tagsRefPrefix}v";

  private readonly IGitRemoteClient _gitRemoteClient = gitRemoteClient;
  private readonly ICacheService _cacheService = cacheService;
  private readonly IFileSystem _fileSystem = fileSystem;
  private readonly IFileDownloader _fileDownloader = fileDownloader;
  private readonly ISourceProvider? _sourceProvider = sourceProvider;

  private readonly ArchiveMemory _memory = memory ?? new ArchiveMemory();

  /// Whether the provider reads from the network through clients made for use side by side.
  internal bool ReadsAhead =>
      _gitRemoteClient is GitRemoteClient && _fileDownloader is FileDownloader;

  /// Whether the archives opened are kept for the rest of the operation, so that what was read
  /// before the workspace lock was taken is reused under it.
  internal bool Memoize { get; set; }

  private readonly SharedWorkTable<string, ZipSource> _zips = new(keep: true);
  private readonly SharedWorkTable<string, ArchiveHandle> _locals = new(keep: true);
  private readonly SharedWorkTable<string, ArchiveHandle> _commits = new(keep: true);

  /// The environment passed to ISourceProvider.ReadLocalAsync for local content packages.
  internal LipEnvironment? ContentEnvironment { get; set; }

  public async Task<ArchiveHandle> Open(Ref target) {
    return target.Kind switch {
      RefKind.Url => await OpenUrl(target.Target),
      RefKind.File => Memoize
          ? await _locals.Run(
              target.Target, _ => OpenLocal(target.Target, target.LocalPath), OperationScope.Token)
          : await OpenLocal(target.Target, target.LocalPath),
      _ => throw new ArgumentException(
          $"Internal error: {target} is a remote repository, which lip opens by version or"
          + " commit, not as a URL or local path."),
    };
  }

  public async Task<string> ResolveGitRef(string spec, GitRef gitRef) {
    if (gitRef.Kind == GitRefKind.Rev) {
      return gitRef.Name;
    }

    string repoUrl = GetRepoUrl(spec);
    string refName = gitRef.Kind switch {
      GitRefKind.Version => $"{_versionTagRefPrefix}{gitRef.Name}",
      GitRefKind.Branch => _headsRefPrefix + gitRef.Name,
      _ => _tagsRefPrefix + gitRef.Name,
    };

    string what = gitRef.Kind switch {
      GitRefKind.Version => $"version {gitRef.Name} (tag v{gitRef.Name})",
      GitRefKind.Branch => $"branch '{gitRef.Name}'",
      _ => $"tag '{gitRef.Name}'",
    };

    IReadOnlyList<GitRemoteRef> refs;
    try {
      refs = await _gitRemoteClient.ListRefs(repoUrl, [refName]);
    }
    catch (Exception ex) when (IsUnavailable(ex)) {
      throw new ArchiveUnavailableException(
          $"Could not look up the {what} of {spec} ({repoUrl}).", ex);
    }

    // ref-prefix also matches longer names (e.g. "main" matches "main-old").
    GitRemoteRef found = refs.FirstOrDefault(r => r.Name == refName)
        ?? throw new ArchiveUnavailableException(
            $"{spec} has no {what}. Check the spelling, and that it exists in the repository"
            + $" {repoUrl}.");
    string commit = found.PeeledObjectId ?? found.ObjectId;
    RunTrace.Write("git", $"{spec}: {refName} is the commit {commit}");
    return commit;
  }

  public Task<ArchiveHandle> OpenCommit(string spec, string commit) {
    string normalized = GitRef.Rev(commit).Name;
    return OpenGit($"{spec}@rev:{normalized}", spec, normalized);
  }

  public async Task<IReadOnlyList<SpecVersion>> ListVersions(string spec) {
    return [.. (await GetTaggedVersions(spec)).Select(v => v.Version)];
  }

  public async Task<string?> VersionCommit(string spec, SpecVersion version) =>
      (await GetTaggedVersions(spec)).FirstOrDefault(v => v.Version.Tag == version.Tag)?.Commit
          .ToLowerInvariant();

  public async Task<ArchiveHandle> OpenVersion(string spec, SpecVersion version) {
    TaggedVersion tagged = (await GetTaggedVersions(spec))
        .FirstOrDefault(v => v.Version.Tag == version.Tag)
        ?? throw new ArchiveUnavailableException(
            $"{spec} has no version tag {version.Tag} (any more). Check the version.");

    return await OpenGit($"{spec}@{version.Version}", spec, tagged.Commit.ToLowerInvariant());
  }

  public async Task Forget(string url) {
    url = WithoutFragment(url);
    // Once per ArchiveMemory: what was downloaded since the URL was forgotten is not forgotten
    // again by the next provider.
    if (!_memory.Forgotten.TryAdd(url, true)) {
      RunTrace.Write("cache", $"{url} was forgotten already");
      return;
    }

    _zips.Forget(url);
    IFileInfo? file = await _cacheService.TryGetFile(CacheKeys.Http(url));
    if (file is null) {
      RunTrace.Write("cache", $"{url} is not cached: nothing to forget");
    } else {
      RunTrace.Write(
          "cache", $"Forgetting the cached download of {url}: deleting {file.FullName}");
      DeleteCached(file, url);
    }
  }

  public async Task<ISource> OpenAsset(IReadOnlyList<string> urls) {
    if (urls.Count == 0) {
      throw new ArchiveUnavailableException(
          "The asset lists no URLs to download it from, so the package is broken. Report this to"
          + " the package author.");
    }

    List<Exception> failures = [];
    foreach (string url in urls) {
      try {
        if (!url.StartsWith("https://", StringComparison.Ordinal)) {
          throw new ArchiveUnavailableException(
              $"The asset URL {url} is not an https URL: lip downloads assets only over https.");
        }

        RunTrace.Write("archive", $"Opening the asset {url}");
        return await DownloadZip(url);
      }
      catch (ArchiveUnavailableException ex) {
        RunTrace.Write("archive", $"Cannot use the asset URL {url}: {ex.Message}");
        failures.Add(ex);
      }
    }

    if (failures.Count == 1) {
      ExceptionDispatchInfo.Throw(failures[0]);
    }

    throw new ArchiveUnavailableException(
        $"Could not download the asset from any of its {urls.Count} URLs"
        + $" ({string.Join(", ", urls)}).",
        new AggregateException("Every URL of the asset failed.", failures));
  }
  /// The git repository URL of a remote repository (protocol/lip-package.7.scd, "Remote
  /// repositories"), without any GitHub proxy applied.
  public static string GetRepoUrl(string spec) => $"https://{spec}.git";

  private async Task<ArchiveHandle> OpenUrl(string url) {
    RunTrace.Write("archive", $"Opening the ZIP archive {url}");
    return new ArchiveHandle(url, await DownloadZip(url));
  }

  /// The ZIP archive of a URL, from its cached download keyed by the URL without its fragment
  /// (protocol/lip-userspace.7.scd, "Cache"). A cached copy that is not a ZIP archive (e.g.
  /// truncated) is deleted and downloaded again, once ("Repairing"): a download that is not a ZIP
  /// archive either fails.
  ///
  /// The download is read into memory once and validated there, so that what is installed is
  /// exactly what was validated, even if another process deletes or replaces the cache entry
  /// meanwhile.
  ///
  private Task<ZipSource> DownloadZip(string url) {
    url = WithoutFragment(url);
    return Memoize
        ? _zips.Run(url, _ => ReadZip(url), OperationScope.Token)
        : ReadZip(url);
  }

  private async Task<ZipSource> ReadZip(string url) {
    IFileInfo? file = await _cacheService.TryGetFile(CacheKeys.Http(url));
    if (file is not null) {
      try {
        Blob content = ReadCached(file);
        try {
          ValidateZip(content, $"The cached download of {url} ({file.FullName})");
        }
        catch {
          content.Dispose();
          throw;
        }

        RunTrace.Write("cache", $"Using the cached download of {url}: {file.FullName}");
        return CachedZipSource(url, file, content);
      }
      catch (ArchiveUnavailableException ex) {
        RunTrace.Write("cache", $"The cached download of {url} is damaged, downloading it again:"
            + $" {ex.Message}");
        DeleteCached(file, url);
      }
      catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) {
        RunTrace.Write("cache", $"The cached download of {url} was deleted meanwhile,"
            + " downloading it again");
      }
      catch (Exception ex) when (FileSystemExtensions.IsFileError(ex)) {
        RunTrace.Write("cache", $"Cannot read the cached download of {url} ({file.FullName}):"
            + $" {ex.GetType().Name}: {ex.Message}");
        throw new ArchiveUnavailableException(
            $"Could not read the cached download of {url} ({file.FullName}). Close any program"
            + " using the file or clear the cache, then try again.", ex);
      }
    } else {
      RunTrace.Write("cache", $"{url} is not cached yet");
    }

    // Download validates what it downloads; the content read back is validated again, since
    // another process may have replaced the file meanwhile.
    IFileInfo downloaded = await Download(url);
    Blob downloadedContent;
    try {
      downloadedContent = ReadCached(downloaded);
    }
    catch (Exception ex) when (IsUnavailable(ex)) {
      throw new ArchiveUnavailableException(
          $"Could not read the download of {url} ({downloaded.FullName}). Close any program using"
          + " the file or clear the cache, then try again.", ex);
    }

    try {
      ValidateZip(downloadedContent, $"The download of {url} ({downloaded.FullName})");
    }
    catch {
      downloadedContent.Dispose();
      throw;
    }

    return CachedZipSource(url, downloaded, downloadedContent);
  }

  /// A small download in memory; a large one through a handle held open for the operation,
  /// which keeps what was validated even if the entry is deleted or replaced meanwhile.
  private Blob ReadCached(IFileInfo file) =>
      BlobStore.Current is { } store && file.Length >= store.LargeFrom
          ? new FileBlob(BlobStore.OpenShared(_fileSystem, file.FullName))
          : new MemoryBlob(_fileSystem.File.ReadAllBytes(file.FullName));

  private static string WithoutFragment(string url) => url.Split('#', 2)[0];

  private static ZipSource CachedZipSource(string url, IFileInfo file, Blob content) =>
      new(BlobStore.Hold(content), $"the download of {url} ({file.FullName})",
          cachedDownload: true);

  private static void ValidateZip(Blob content, string subject) {
    using Stream stream = content is MemoryBlob memory
        ? new MemoryStream(memory.Bytes, writable: false)
        : new BufferedStream(content.Open(), 16384);
    ZipValidator.Validate(stream, subject);
  }

  /// Deletes the cached download of a URL. Throws IOException or UnauthorizedAccessException
  /// naming the file when it cannot be deleted.
  private static void DeleteCached(IFileInfo file, string url) {
    try {
      file.Delete();
    }
    catch (Exception ex) when (FileSystemExtensions.IsFileError(ex)) {
      throw FileSystemExtensions.WrapFileError(
          $"Could not delete the cached download of {url} ({file.FullName}). Stop other lip"
          + " processes and programs that may use it, or delete the file yourself, then try"
          + " again.", ex);
    }
  }

  /// Opens a local directory.
  private ArchiveHandle OpenDirectory(string key, string path) {
    string full = _fileSystem.Path.TrimEndingDirectorySeparator(_fileSystem.Path.GetFullPath(path));
    RunTrace.Write("archive", $"Opening the local directory {full}");
    return new ArchiveHandle(key, new DirectorySource(_fileSystem, full));
  }

  /// Whether a local file is a local package file (protocol/lip-package.7.scd, "Local paths").
  private static bool IsPackageFile(string path) =>
      path.EndsWith(".toml", StringComparison.OrdinalIgnoreCase);

  /// Opens a local package file: the archive whose only file is lip.toml, with its bytes.
  private ArchiveHandle OpenPackageFile(string key, string path) {
    byte[] content = ReadLocalFile(path);
    RunTrace.Write("archive", $"Opening the local package file {path} ({content.Length} bytes)");
    return new ArchiveHandle(
        key, new SingleFileSource(PackageFormat.FileName, content), PackageFile: path);
  }

  /// Whether an archive is natively recognized as a LeviMC package: lip.toml or tooth.json at root.
  internal static bool IsPackage(ISource source) =>
      source.Keys.Any(k => k is PackageFormat.FileName or ToothCompat.ToothFileName);

  /// Opens a local path (protocol/lip-package.7.scd, "Local paths"): a local package file (*.toml),
  /// a modpack file (*.mcmodpack), a LeviMC package (a ZIP file or a directory with lip.toml or
  /// tooth.json at its root), or else delegated to ISourceProvider.ReadLocalAsync.
  private async Task<ArchiveHandle> OpenLocal(string key, string path) {
    if (_fileSystem.Directory.Exists(path)) {
      ArchiveHandle directory = OpenDirectory(key, path);
      if (IsPackage(directory.Source)) {
        return directory;
      }

      return await OpenProvidedLocal(
          key, path, directory.Source.Keys, $"The local directory {path}");
    }

    if (IsPackageFile(path)) {
      return OpenPackageFile(key, path);
    }

    if (GameDependency.IsModpackFile(Ref.FromFile(path))) {
      return await OpenFile(key, path);
    }

    // Read file once; if it is a valid ZIP with lip.toml or tooth.json at root, open natively.
    Blob content = await SnapshotLocalFile(path);
    string subject = $"The local file {path}";
    ZipSource? zip = null;
    ArchiveUnavailableException? zipError = null;
    try {
      ValidateZip(content, subject);

      zip = new ZipSource(content, $"the local file {path}");
    }
    catch (ArchiveUnavailableException ex) {
      zipError = ex;
    }

    if (zip is not null && IsPackage(zip)) {
      // If the host SourceProvider wants to override non-native extensions (e.g. .mcpack even if
      // containing a lip.toml), let native LeviMC packages win per lip-sdk(3) ("For local paths
      // that the SDK does not recognize as a local package file (*.toml), modpack file
      // (*.mcmodpack) or LeviMC package (lip.toml or tooth.json at root), the SDK calls readLocal").
      return new ArchiveHandle(key, zip);
    }

    if (_sourceProvider is not null) {
      if (await TryOpenProvidedLocal(key, path, subject) is { } provided) {
        content.Dispose();
        return provided;
      }
    }

    if (zipError is not null) {
      ExceptionDispatchInfo.Throw(zipError);
    }

    throw ArchiveReader.NotAPackage(subject, zip?.Keys ?? []);
  }

  private async Task<ArchiveHandle> OpenProvidedLocal(
      string key, string path, IEnumerable<string> keys, string subject) {
    if (_sourceProvider is not null
        && await TryOpenProvidedLocal(key, path, subject) is { } provided) {
      return provided;
    }

    throw ArchiveReader.NotAPackage(subject, keys);
  }

  private async Task<ArchiveHandle?> TryOpenProvidedLocal(
      string key, string path, string subject) {
    LipEnvironment env = ContentEnvironment ?? new LipEnvironment(McmodSide.Server, McmodService.Platform);
    string fullPath = _fileSystem.Path.GetFullPath(path);
    ProvidedPackage? provided;
    try {
      provided = await _sourceProvider!.ReadLocalAsync(
          fullPath, env.Side.ToSpecString(), env.Platform, OperationScope.Token);
    }
    catch (LipException) {
      throw;
    }
    catch (Exception ex) when (IsUnavailable(ex)) {
      throw new ArchiveUnavailableException($"Could not read {Lower(subject)}.", ex);
    }

    if (provided is null) {
      return null;
    }

    if (provided.LocalStore) {
      try {
        Blob archive = await LocalArchiveBuilder.BuildBlobAsync(
            provided.Manifest, provided.Archive, OperationScope.Token);
        RunTrace.Write("archive", $"{subject} resolved via SourceProvider (local store, {archive.Length} bytes)");
        ArchiveHandle handle = new(key, new ZipSource(archive, Lower(subject)));
        return archive is MemoryBlob memory
            ? handle with { Content = memory.Bytes }
            : handle with {
              StoredContent = (archive,
                  await Lock.LocalContentStore.HashAsync(archive, OperationScope.Token)),
            };
      }
      finally {
        provided.Archive?.Dispose();
      }
    }

    return new ArchiveHandle(key, new ProvidedPackageSource(provided.Manifest, provided.Archive));
  }

  private static string Lower(string subject) => char.ToLowerInvariant(subject[0]) + subject[1..];

  /// Opens a local ZIP file.
  private async Task<ArchiveHandle> OpenFile(string key, string path) {
    // Read once, so that the files installed are exactly the bytes validated and hashed, even if
    // the file changes meanwhile.
    Blob content = await SnapshotLocalFile(path);
    RunTrace.Write("archive", $"Opening the local ZIP file {path} ({content.Length} bytes)");
    ValidateZip(content, $"The local file {path}");
    return new ArchiveHandle(key, new ZipSource(content, $"the local file {path}"));
  }

  /// A copy of a local file: in memory when small, otherwise in a temporary file of the cache.
  private async Task<Blob> SnapshotLocalFile(string path) {
    if (BlobStore.Current is { } store) {
      try {
        IFileInfo file = _fileSystem.FileInfo.New(path);
        if (file.Exists && file.Length >= store.LargeFrom) {
          await using Stream input = BlobStore.OpenShared(_fileSystem, path);
          (string, Stream) temporary = store.CreateTemporary();
          try {
            await input.CopyToAsync(temporary.Item2, OperationScope.Token);
          }
          catch {
            store.Discard(temporary);
            throw;
          }

          return store.Seal(temporary);
        }
      }
      catch (Exception ex) when (ex is not (FileNotFoundException or DirectoryNotFoundException)
          && IsUnavailable(ex)) {
        throw new ArchiveUnavailableException($"Could not read the local file {path}.", ex);
      }
      catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) {
        // Reported as for a small file.
      }
    }

    return new MemoryBlob(ReadLocalFile(path));
  }

  /// The bytes of a local file. Throws ArchiveUnavailableException when it cannot be read.
  private byte[] ReadLocalFile(string path) {
    try {
      return _fileSystem.File.ReadAllBytes(path);
    }
    catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) {
      throw new ArchiveUnavailableException(
          $"There is no file or directory {path}. Check the path; a relative path is relative"
          + " to the current directory.", ex);
    }
    catch (Exception ex) when (IsUnavailable(ex)) {
      throw new ArchiveUnavailableException($"Could not read the local file {path}.", ex);
    }
  }

  private async Task<ArchiveHandle> OpenGit(string key, string spec, string commit) {
    if (!Memoize) {
      return await OpenTree(key, spec, commit);
    }

    ArchiveHandle shared = await _commits.Run(
        $"{spec} {commit}", _ => OpenTree(key, spec, commit), OperationScope.Token);
    return shared.Key == key ? shared : shared with { Key = key };
  }

  private async Task<ArchiveHandle> OpenTree(string key, string spec, string commit) {
    string repoUrl = GetRepoUrl(spec);
    RunTrace.Write("archive", $"Opening the git archive {key}: commit {commit} of {repoUrl}");
    try {
      // Lists the tree up front, so a missing commit fails here rather than on first access.
      // Only regular files are exposed: symlinks and gitlinks are not part of git archives.
      GitTreeSource source = await GitTreeSource.Create(_gitRemoteClient, repoUrl, commit);
      return new ArchiveHandle(key, source, commit);
    }
    catch (Exception ex) when (IsUnavailable(ex)) {
      throw new ArchiveUnavailableException(
          $"Could not get the files of {key} (the commit {commit} of {repoUrl}).", ex);
    }
  }

  // Failures (e.g. network errors) are not kept, so that later calls can retry.
  private Task<IReadOnlyList<TaggedVersion>> GetTaggedVersions(string spec) =>
      _memory.Tags.Run(spec, _ => ListTaggedVersions(spec), OperationScope.Token);

  private async Task<IReadOnlyList<TaggedVersion>> ListTaggedVersions(string spec) {
    string repoUrl = GetRepoUrl(spec);

    IReadOnlyList<GitRemoteRef> refs;
    try {
      refs = await _gitRemoteClient.ListRefs(repoUrl, [_versionTagRefPrefix]);
    }
    catch (Exception ex) when (IsUnavailable(ex)) {
      throw new ArchiveUnavailableException(
          $"Could not list the versions of {spec} (the tags of {repoUrl}).", ex);
    }

    List<TaggedVersion> versions = [];
    foreach (GitRemoteRef gitRef in refs) {
      if (ParseVersionTag(gitRef.Name) is SemVersion version) {
        string tag = gitRef.Name[_tagsRefPrefix.Length..];
        versions.Add(new(new SpecVersion(version, tag), gitRef.PeeledObjectId ?? gitRef.ObjectId));
      }
    }

    RunTrace.Write("git", $"{spec}: {refs.Count} refs below {_versionTagRefPrefix},"
        + $" {versions.Count} of them version tags");
    return [.. versions
        .OrderByDescending(v => v.Version.Version, SemVersion.PrecedenceComparer)
        .ThenByDescending(v => v.Version.Tag, StringComparer.Ordinal)];
  }

  /// Parses a tag ref name into a version if the tag is a version tag (protocol/lip-package.7.scd,
  /// "Remote repositories").
  public static SemVersion? ParseVersionTag(string refName) {
    if (!refName.StartsWith(_versionTagRefPrefix, StringComparison.Ordinal)) {
      return null;
    }

    return SemVersion.TryParse(
        refName[_versionTagRefPrefix.Length..], SemVersionStyles.Strict, out SemVersion? version)
        ? version
        : null;
  }

  /// Downloads a URL into the cache under CacheKeys.Http(url), unless it is cached already; the
  /// downloader sends it through the GitHub proxy first if one is set. The download goes to a
  /// .tmp file in the cache directory and is renamed into place once complete. A response that
  /// is not a valid ZIP archive (e.g. a proxy error page) is not taken.
  private async Task<IFileInfo> Download(string url) {
    try {
      Task Fetch(IFileInfo destination) =>
          Downloading(url, () => _fileDownloader.DownloadFile(
              url,
              destination,
              downloadUrl => ZipValidator.Validate(
                  destination, $"The file downloaded from {downloadUrl}")));
      return _cacheService is CacheService cache
          ? await cache.GetOrCreateShared(CacheKeys.Http(url), Fetch)
          : await _cacheService.GetOrCreateFile(CacheKeys.Http(url), Fetch);
    }
    catch (Exception ex) when (IsUnavailable(ex)) {
      throw new ArchiveUnavailableException(
          $"Could not store the download of {url} in the lip cache ({HostContext.Current.CacheDir}).", ex);
    }
  }

  /// The result of download, the download of url. Throws ArchiveUnavailableException when it
  /// fails.
  private static async Task<T> Downloading<T>(string url, Func<Task<T>> download) {
    try {
      return await download();
    }
    catch (Exception ex) when (ex is ArchiveUnavailableException || IsUnavailable(ex)) {
      throw new ArchiveUnavailableException($"Could not download {url}.", ex);
    }
  }

  private static Task Downloading(string url, Func<Task> download) =>
      Downloading(url, async () => {
        await download();
        return true;
      });

  // Everything but cancellation and programming errors makes an archive unavailable.
  private static bool IsUnavailable(Exception ex) =>
      ex is not (OperationCanceledException or ArchiveUnavailableException
          or ArgumentNullException or InvalidCastException or NullReferenceException);
}

/// A version tag of a remote repository, and the commit it points to.
internal sealed record TaggedVersion(SpecVersion Version, string Commit);

/// What the archive providers of one session (PublicApi.OperationSession) share, in memory: the
/// version tags listed and the URLs forgotten.
internal sealed class ArchiveMemory {
  internal SharedWorkTable<string, IReadOnlyList<TaggedVersion>> Tags { get; private init; } =
      new(keep: true);

  /// The URLs whose cached download was forgotten (deleted) in the session.
  internal ConcurrentDictionary<string, bool> Forgotten { get; private init; } = new();

  /// What was read so far, for the operation that follows a plan.
  internal ArchiveMemory Handover() => new() {
    Tags = Tags.CopyResults(),
    Forgotten = new ConcurrentDictionary<string, bool>(Forgotten),
  };
}
