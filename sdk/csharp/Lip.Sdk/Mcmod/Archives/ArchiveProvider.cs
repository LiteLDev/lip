using System.Collections.Concurrent;
using System.IO.Abstractions;
using System.Runtime.ExceptionServices;
using Flurl;
using Lip.Sdk.Git;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Services;
using Lip.Sdk.Sources;
using Semver;

namespace Lip.Sdk.Mcmod;

/// Obtains archives of sources and assets (prot/lip-package.7.scd, "Sources" and "Resolution" step
/// 1; prot/lip-workspace.7.scd, "Installing and uninstalling" step 2 and "Operations").
///
/// Downloaded ZIP archives and assets are cached under the key of their URL (CacheKeys.Http), so a
/// URL is downloaded once until Forget, and read into memory when opened. Local ZIP files are
/// read into memory, not cached. Local
/// directories are read where they are. git
/// archives are lazy GitTreeSources: only the tree is listed, and only the blobs read are fetched,
/// on every read, never through the cache. A ref
/// (branch, tag) is resolved with ls-refs; a rev must be a full commit id, since an abbreviated
/// one cannot be resolved without fetching the history.
///
/// The versions of a remote repository of LiteLDev (github.com/LiteLDev/<name>) are those of its
/// file in the catalogue of levimc.org (prot/lip-package.7.scd, "Remote repositories";
/// prot/lip-catalog.7.scd), never its tags: a repository of LiteLDev is never listed. Its
/// archive of a version is still that of the commit of the tag "v" + version, which only that
/// tag is looked up for. readCatalogVersions reads the versions of the file of an id, in its
/// order, or null when the catalogue has no file for it; without it, with a
/// Catalog.ModCatalogClient over the cache.
///
/// The providers of one session (PublicApi.OperationSession) are given the same ArchiveMemory:
/// the version tags that one listed and the URLs that one forgot are those of the others.
public class ArchiveProvider(
    IGitRemoteClient gitRemoteClient,
    ICacheService cacheService,
    IFileSystem fileSystem,
    IFileDownloader fileDownloader,
    ArchiveMemory? memory = null,
    Func<string, Task<IReadOnlyList<string>?>>? readCatalogVersions = null) : IArchiveProvider {
  private const string _liteLDevPrefix = "github.com/LiteLDev/";
  private const string _headsRefPrefix = "refs/heads/";
  private const string _tagsRefPrefix = "refs/tags/";
  private const string _versionTagRefPrefix = $"{_tagsRefPrefix}v";

  private readonly IGitRemoteClient _gitRemoteClient = gitRemoteClient;
  private readonly ICacheService _cacheService = cacheService;
  private readonly IFileSystem _fileSystem = fileSystem;
  private readonly IFileDownloader _fileDownloader = fileDownloader;

  private readonly ArchiveMemory _memory = memory ?? new ArchiveMemory();

  private readonly Func<string, Task<IReadOnlyList<string>?>> _readCatalogVersions =
      readCatalogVersions ?? CatalogVersionReader(cacheService);

  /// Whether a remote repository is one of LiteLDev, whose versions the catalogue lists:
  /// github.com/LiteLDev/<name>, compared ASCII case-insensitively.
  public static bool IsLiteLDev(string spec) =>
      spec.Length > _liteLDevPrefix.Length
      && spec.StartsWith(_liteLDevPrefix, StringComparison.OrdinalIgnoreCase)
      && !spec.AsSpan(_liteLDevPrefix.Length).Contains('/');

  /// Reads the versions of the file of an id in the catalogue over the cache: null when the
  /// catalogue answers that it has no file for it (404).
  public static Func<string, Task<IReadOnlyList<string>?>> CatalogVersionReader(
      ICacheService? cache) => CatalogVersionReader(new Catalog.ModCatalogClient(cache: cache));

  /// Reads the versions of the file of an id in the catalogue with a ModCatalogClient: null
  /// when the catalogue answers that it has no file for it (404).
  public static Func<string, Task<IReadOnlyList<string>?>> CatalogVersionReader(
      Catalog.ModCatalogClient client) {
    return async id => {
      try {
        Catalog.CatalogDetail detail = await client.GetDetail(id);
        return [.. detail.Versions.Select(v => v.Version)];
      }
      catch (Catalog.CatalogUnavailableException ex) when (ex.InnerException
          is Flurl.Http.FlurlHttpException { StatusCode: 404 }
          or HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound }) {
        return null;
      }
    };
  }

  public async Task<ArchiveHandle> Open(Ref target) {
    return target.Kind switch {
      RefKind.Url => await OpenUrl(target.Target),
      RefKind.File => await OpenLocal(target.Target, target.LocalPath),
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
    if (IsLiteLDev(spec)) {
      return await GetCatalogVersions(spec);
    }

    return [.. (await GetTaggedVersions(spec)).Select(v => v.Version)];
  }

  public async Task<string?> VersionCommit(string spec, SpecVersion version) {
    if (IsLiteLDev(spec)) {
      return await GetVersionCommit(spec, version);
    }

    return (await GetTaggedVersions(spec)).FirstOrDefault(v => v.Version.Tag == version.Tag)
        ?.Commit.ToLowerInvariant();
  }

  public async Task<ArchiveHandle> OpenVersion(string spec, SpecVersion version) {
    if (IsLiteLDev(spec)) {
      return await OpenGit(
          $"{spec}@{version.Version}", spec, await GetVersionCommit(spec, version));
    }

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
  /// The git repository URL of a remote repository (prot/lip-package.7.scd, "Remote
  /// repositories"), without any GitHub proxy applied.
  public static string GetRepoUrl(string spec) => $"https://{spec}.git";

  private async Task<ArchiveHandle> OpenUrl(string url) {
    RunTrace.Write("archive", $"Opening the ZIP archive {url}");
    return new ArchiveHandle(url, await DownloadZip(url));
  }

  /// The ZIP archive of a URL, from its cached download keyed by the URL without its fragment
  /// (prot/lip-userspace.7.scd, "Cache"). A cached copy that is not a ZIP archive (e.g.
  /// truncated) is deleted and downloaded again, once ("Repairing"): a download that is not a ZIP
  /// archive either fails.
  ///
  /// The download is read into memory once and validated there, so that what is installed is
  /// exactly what was validated, even if another process deletes or replaces the cache entry
  /// meanwhile.
  ///
  private async Task<ZipSource> DownloadZip(string url) {
    url = WithoutFragment(url);
    IFileInfo? file = await _cacheService.TryGetFile(CacheKeys.Http(url));
    if (file is not null) {
      try {
        byte[] content = _fileSystem.File.ReadAllBytes(file.FullName);
        ValidateZip(content, $"The cached download of {url} ({file.FullName})");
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
            $"Could not read the cached download of {url} ({file.FullName}). If a program is using"
            + " the file, close it; otherwise delete the file or run 'lip cache clean', then try"
            + " again.", ex);
      }
    } else {
      RunTrace.Write("cache", $"{url} is not cached yet");
    }

    // Download validates what it downloads; the content read back is validated again, since
    // another process may have replaced the file meanwhile.
    IFileInfo downloaded = await Download(url);
    byte[] downloadedContent;
    try {
      downloadedContent = _fileSystem.File.ReadAllBytes(downloaded.FullName);
    }
    catch (Exception ex) when (IsUnavailable(ex)) {
      throw new ArchiveUnavailableException(
          $"Could not read the download of {url} ({downloaded.FullName}). If another lip command"
          + " is cleaning the cache, wait for it to finish; otherwise close programs that may use"
          + " the file, or run 'lip cache clean', and try again.", ex);
    }

    ValidateZip(downloadedContent, $"The download of {url} ({downloaded.FullName})");
    return CachedZipSource(url, downloaded, downloadedContent);
  }

  private static string WithoutFragment(string url) => url.Split('#', 2)[0];

  private static ZipSource CachedZipSource(string url, IFileInfo file, byte[] content) =>
      new(content, $"the download of {url} ({file.FullName})", cachedDownload: true);

  private static void ValidateZip(byte[] content, string subject) {
    using MemoryStream stream = new(content, writable: false);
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

  /// Whether a local file is a local package file (prot/lip-package.7.scd, "Local paths").
  private static bool IsPackageFile(string path) =>
      path.EndsWith(".toml", StringComparison.OrdinalIgnoreCase);

  /// Opens a local package file: the archive whose only file is lip.toml, with its bytes.
  private ArchiveHandle OpenPackageFile(string key, string path) {
    byte[] content = ReadLocalFile(path);
    RunTrace.Write("archive", $"Opening the local package file {path} ({content.Length} bytes)");
    return new ArchiveHandle(
        key, new SingleFileSource(PackageFormat.FileName, content), PackageFile: path);
  }

  /// Opens a local path (prot/lip-package.7.scd, "Local paths"): a local package file, a
  /// modpack file, a LeviMC package (a ZIP file or a directory with lip.toml or tooth.json at its
  /// root), or else the archive of the content package of the mod, pack, addon or world it is.
  private async Task<ArchiveHandle> OpenLocal(string key, string path) {
    if (_fileSystem.Directory.Exists(path)) {
      ArchiveHandle directory = OpenDirectory(key, path);
      if (LocalContent.IsPackage(directory.Source)) {
        return directory;
      }

      string name = _fileSystem.Path.GetFileName(
          _fileSystem.Path.TrimEndingDirectorySeparator(_fileSystem.Path.GetFullPath(path)));
      return await OpenContent(
          key, directory.Source, name, null, () => LocalContent.Zip(directory.Source),
          $"The local directory {path}");
    }

    if (IsPackageFile(path)) {
      return OpenPackageFile(key, path);
    }

    (ArchiveHandle file, byte[] content) = OpenFile(key, path);
    AssetType? type = LocalContent.TypeOfName(path);
    if (GameDependency.IsModpackFile(Ref.FromFile(path))
        || (type is null or AssetType.Mcmod && LocalContent.IsPackage(file.Source))) {
      return file;
    }

    string fileName = _fileSystem.Path.GetFileName(path);
    int dot = fileName.LastIndexOf('.');
    return await OpenContent(
        key, file.Source, dot > 0 ? fileName[..dot] : fileName, type,
        () => Task.FromResult(content), $"The local file {path}");
  }

  /// Opens the archive of the content package of the files of source, named name, of the type
  /// given or of the type they are (prot/lip-package.7.scd, "Content packages"). Throws
  /// ArchiveUnavailableException when they are not such content.
  private static async Task<ArchiveHandle> OpenContent(
      string key, ISource source, string name, AssetType? type, Func<Task<byte[]>> content,
      string subject) {
    LocalContentPackage? package;
    try {
      package = await LocalContent.Read(source, name, type);
    }
    catch (Exception ex) when (IsUnavailable(ex)) {
      throw new ArchiveUnavailableException($"Could not read {Lower(subject)}.", ex);
    }

    if (package is null) {
      throw type is null
          ? ArchiveReader.NotAPackage(
              subject, source.Keys,
              ", and it is no mod, world, addon or pack that lip can install")
          : new ArchiveUnavailableException(type == AssetType.Mcmod
              ? $"{subject} is not a mod: it has neither a {PackageFormat.FileName} nor a"
                + $" {PackageFormat.ModManifestFileName} whose \"name\" is a mod name at its root."
              : $"{subject} is not {type switch {
                AssetType.Mcpack => "a pack: it has no manifest.json of a pack",
                AssetType.Mcaddon => "an addon: it holds no pack",
                _ => "a world: it has no level.dat",
              }}.");
    }

    byte[] archive = LocalContent.Archive(package, await content());
    RunTrace.Write("archive", $"{subject} is the content package {package.Id}"
        + $" {package.Version} ({archive.Length} bytes)");
    return new ArchiveHandle(key, new ZipSource(archive, Lower(subject))) { Content = archive };
  }

  private static string Lower(string subject) => char.ToLowerInvariant(subject[0]) + subject[1..];

  /// Opens a local ZIP file, with its bytes.
  private (ArchiveHandle, byte[]) OpenFile(string key, string path) {
    // Read once, so that the files installed are exactly the bytes validated and hashed, even if
    // the file changes meanwhile.
    byte[] content = ReadLocalFile(path);
    RunTrace.Write("archive", $"Opening the local ZIP file {path} ({content.Length} bytes)");
    using (MemoryStream stream = new(content, writable: false)) {
      ZipValidator.Validate(stream, $"The local file {path}");
    }

    return (new ArchiveHandle(key, new ZipSource(content, $"the local file {path}")), content);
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

  private async Task<IReadOnlyList<TaggedVersion>> GetTaggedVersions(string spec) {
    Lazy<Task<IReadOnlyList<TaggedVersion>>> lazy = _memory.Tags.GetOrAdd(
        spec, _ => new(() => ListTaggedVersions(spec)));

    try {
      return await lazy.Value;
    }
    catch {
      // Do not keep failures (e.g. network errors) cached so that later calls can retry.
      _memory.Tags.TryRemove(new(spec, lazy));
      throw;
    }
  }

  /// The versions of a repository of LiteLDev, as its file in the catalogue lists them, in its
  /// order; none when the catalogue has no file for it. Each has the tag "v" + version.
  private async Task<IReadOnlyList<SpecVersion>> GetCatalogVersions(string spec) {
    Lazy<Task<IReadOnlyList<SpecVersion>>> lazy = _memory.CatalogVersions.GetOrAdd(
        PackageNames.Fold(spec), _ => new(() => ReadCatalogVersions(spec)));
    try {
      return await lazy.Value;
    }
    catch {
      _memory.CatalogVersions.TryRemove(new(PackageNames.Fold(spec), lazy));
      throw;
    }
  }

  private async Task<IReadOnlyList<SpecVersion>> ReadCatalogVersions(string spec) {
    IReadOnlyList<string>? names;
    try {
      names = await _readCatalogVersions(spec);
    }
    catch (Exception ex) when (IsUnavailable(ex)) {
      throw new ArchiveUnavailableException(
          $"Could not read the versions of {spec} from the catalogue of levimc.org"
          + $" ({Catalog.ModCatalogClient.DetailUrl(spec)}).", ex);
    }

    List<SpecVersion> versions = [];
    foreach (string name in names ?? []) {
      if (SemVersion.TryParse(name, SemVersionStyles.Strict, out SemVersion? version)
          && !versions.Any(v => v.Version.Equals(version))) {
        versions.Add(new SpecVersion(version, $"v{version}"));
      }
    }

    RunTrace.Write("catalog", names is null
        ? $"{spec}: the catalogue has no file, so it has no versions"
        : $"{spec}: {versions.Count} versions in the catalogue");
    return versions;
  }

  /// The commit of the tag of one version of a repository of LiteLDev, looking up that tag
  /// alone, once.
  private async Task<string> GetVersionCommit(string spec, SpecVersion version) {
    string key = $"{PackageNames.Fold(spec)}@{version.Tag}";
    Lazy<Task<string>> lazy = _memory.TagCommits.GetOrAdd(key, _ => new(async () =>
        (await ResolveGitRef(spec, GitRef.Parse(version.Version.ToString())))
            .ToLowerInvariant()));
    try {
      return await lazy.Value;
    }
    catch {
      _memory.TagCommits.TryRemove(new(key, lazy));
      throw;
    }
  }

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

  /// Parses a tag ref name into a version if the tag is a version tag (prot/lip-package.7.scd,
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
      return await _cacheService.GetOrCreateFile(CacheKeys.Http(url), destination =>
          Downloading(url, () => _fileDownloader.DownloadFile(
              url,
              destination,
              downloadUrl => ZipValidator.Validate(
                  destination, $"The file downloaded from {downloadUrl}"))));
    }
    catch (Exception ex) when (IsUnavailable(ex)) {
      throw new ArchiveUnavailableException(
          $"Could not store the download of {url} in the lip cache ({LipDirectories.Cache}).", ex);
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
public sealed class ArchiveMemory {
  internal ConcurrentDictionary<string, Lazy<Task<IReadOnlyList<TaggedVersion>>>> Tags { get; } =
      new();

  /// The versions of the repositories of LiteLDev that the catalogue lists, by folded spec.
  internal ConcurrentDictionary<string, Lazy<Task<IReadOnlyList<SpecVersion>>>> CatalogVersions { get; } = new();

  /// The commits of the version tags of repositories of LiteLDev looked up one by one.
  internal ConcurrentDictionary<string, Lazy<Task<string>>> TagCommits { get; } = new();

  /// The URLs whose cached download was forgotten (deleted) in the session.
  internal ConcurrentDictionary<string, bool> Forgotten { get; } = new();
}
