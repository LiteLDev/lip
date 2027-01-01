using Lip.Sdk.Internal.Sources;
using Semver;

namespace Lip.Sdk.Internal.Mcmod;

/// An opened archive: a key naming it in messages and caches, its file tree, and, for a git
/// archive, the commit (lowercase hex) it is the tree of, which the state file records
/// (protocol/state.json.5.scd). Source keys are '/'-separated relative file paths, as for every
/// ISource. PackageFile names the local package file (protocol/lip-package.7.scd, "Local paths")
/// that the archive is made of, whose package cannot have a "self" asset. Content is, for the
/// archive of a content package that lip defines for content read from a local path
/// (protocol/lip-package.7.scd, "Content packages"), the bytes of that archive, a ZIP archive, which
/// an operation keeps below .lip/local (protocol/lip-workspace.7.scd, "Content packages"); otherwise
/// null.
internal record ArchiveHandle(
    string Key, ISource Source, string? Commit = null, string? PackageFile = null) {
  public byte[]? Content { get; init; }

  /// Content when it is kept in a file, with its SHA-256 in lowercase hexadecimal.
  internal (Infrastructure.Blob Blob, string Hash)? StoredContent { get; init; }
}

/// A version of a remote repository: a version tag "v" + version.
internal record SpecVersion(SemVersion Version, string Tag);

/// Thrown when an archive or an asset cannot be obtained or is invalid (protocol/lip-package.7.scd,
/// "Sources"). For resolution this means "no candidate" on that path, not a failure of the whole
/// operation.
///
/// Its code is ERR_PKG_INVALID_PACKAGE when the archive is not a package, as its cause says,
/// otherwise ERR_PKG_DOWNLOAD_FAILED.
internal class ArchiveUnavailableException(string message, Exception? inner = null)
    : LipException(
        inner is LipException { Code: ErrorCodes.PkgInvalidPackage }
            ? ErrorCodes.PkgInvalidPackage
            : ErrorCodes.PkgDownloadFailed,
        message,
        inner);

/// Obtains archives of sources and assets (protocol/lip-package.7.scd, "Sources" and "Resolution" step
/// 1).
internal interface IArchiveProvider {
  /// Opens the archive of a URL or a local path (a ZIP file, a package file or a directory). Throws
  /// ArchiveUnavailableException when the archive cannot be obtained or is invalid.
  public Task<ArchiveHandle> Open(Ref target);

  /// Lists the version tags of a remote repository, highest precedence first; equal precedence
  /// is ordered by tag name, lexicographically larger first. Other tags are ignored.
  public Task<IReadOnlyList<SpecVersion>> ListVersions(string spec);

  /// The commit the tag of one version of a remote repository points to, as ListVersions read
  /// it; null when the provider cannot tell it without opening the archive.
  public Task<string?> VersionCommit(string spec, SpecVersion version) => Task.FromResult<string?>(null);

  /// Opens the git archive of one version of a remote repository. Its key is "spec@version".
  public Task<ArchiveHandle> OpenVersion(string spec, SpecVersion version);

  /// Resolves the ref of a remote repository to a commit id (protocol/lip-package.7.scd, "Remote
  /// repositories"): the tag of a version, the head of a branch, the commit a tag points to
  /// (peeled), or the commit id of a rev itself. Throws ArchiveUnavailableException when the
  /// repository has no such ref.
  public Task<string> ResolveGitRef(string spec, GitRef gitRef);

  /// Opens the git archive of a commit of a remote repository. Its key is "spec@rev:commit".
  public Task<ArchiveHandle> OpenCommit(string spec, string commit);

  /// Downloads the ZIP archive of an asset from the first of its https URLs that can be obtained
  /// (protocol/lip-workspace.7.scd, "Installing and uninstalling" step 2), cached under the key of
  /// that URL like the archives of URLs. Throws ArchiveUnavailableException when none can.
  public Task<ISource> OpenAsset(IReadOnlyList<string> urls);

  /// Forgets the cached download of the archive of a URL, so that the next Open downloads it
  /// again (protocol/lip-workspace.7.scd, "Operations" "Updating").
  public Task Forget(string url);
}
