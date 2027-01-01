using System.IO.Abstractions;
using System.Security.Cryptography;
using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Storage;

namespace Lip.Sdk.Internal.Mcmod.Lock;

/// The archives of content packages in .lip/local (protocol/lip-workspace.7.scd, "Content
/// packages"): each in the file named by the SHA-256 of its content, in lowercase hexadecimal,
/// which the state file records as the source of the package.
internal sealed class LocalContentStore(IFileSystem fs) {
  /// The directory below .lip.
  public const string DirectoryName = "local";

  private readonly IFileSystem _fs = fs;

  /// The directory .lip/local of a workspace.
  public string Directory(string root) =>
      _fs.Path.Join(_fs.Path.GetFullPath(root), LockStore.LipDirectory, DirectoryName);

  /// The file that holds an archive.
  public string PathOf(string root, byte[] archive) =>
      _fs.Path.Join(Directory(root), Convert.ToHexStringLower(SHA256.HashData(archive)));

  /// Whether a source is a file of .lip/local of the workspace.
  public bool Holds(string root, Ref source) =>
      source.Kind == RefKind.File
      && string.Equals(
          _fs.Path.GetDirectoryName(source.LocalPath), Directory(root),
          OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
              ? StringComparison.OrdinalIgnoreCase
              : StringComparison.Ordinal);

  /// Writes an archive to its file, unless it exists, and returns the source of that file. Throws
  /// IOException or UnauthorizedAccessException when it cannot be written.
  public Ref Store(string root, byte[] archive) {
    string path = PathOf(root, archive);
    if (!_fs.File.Exists(path)) {
      _fs.Directory.CreateDirectory(Directory(root));
      string temporary = TemporaryPath(root);
      try {
        _fs.File.WriteAllBytes(temporary, archive);
        Publish(temporary, path);
      }
      finally {
        Discard(temporary);
      }
    }

    return Ref.FromFile(path);
  }

  /// The file that holds the archive of a SHA-256.
  public string PathOfHash(string root, string hash) => _fs.Path.Join(Directory(root), hash);

  /// Store, copying the archive from a blob whose SHA-256 is hash.
  public async Task<Ref> StoreAsync(
      string root, Blob archive, string hash, CancellationToken cancellationToken) {
    string path = PathOfHash(root, hash);
    if (!_fs.File.Exists(path)) {
      _fs.Directory.CreateDirectory(Directory(root));
      string temporary = TemporaryPath(root);
      try {
        await using (Stream output = _fs.File.Open(
            temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
          await using Stream content = archive.Open();
          await content.CopyToAsync(output, cancellationToken);
        }

        Publish(temporary, path);
      }
      finally {
        Discard(temporary);
      }
    }

    return Ref.FromFile(path);
  }

  /// The SHA-256 of an archive in lowercase hexadecimal.
  public static async Task<string> HashAsync(Blob archive, CancellationToken cancellationToken) {
    await using Stream content = archive.Open();
    return Convert.ToHexStringLower(await SHA256.HashDataAsync(content, cancellationToken));
  }

  private string TemporaryPath(string root) =>
      _fs.Path.Join(Directory(root), $"{Guid.NewGuid():N}.tmp");

  private void Publish(string temporary, string path) {
    try {
      _fs.File.Move(temporary, path, overwrite: true);
    }
    catch (Exception ex) when (FileSystemExtensions.IsFileError(ex) && _fs.File.Exists(path)) {
      // Another writer stored the same archive meanwhile.
      return;
    }

    RunTrace.Write("workspace", $"Kept the archive of a content package as {path}");
  }

  private void Discard(string temporary) {
    try {
      if (_fs.File.Exists(temporary)) {
        _fs.File.Delete(temporary);
      }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      // Prune can retry. Do not mask the original error or cancellation.
      RunTrace.Write("workspace", $"Cannot delete {temporary}: {ex.Message}");
    }
  }

  /// Stage the archive in .lip/local until both ZIPs are closed and its final hash is known.
  public async Task<Ref> StoreAdoptedAsync(
      string root, AdoptedContent item, CancellationToken cancellationToken) {
    string directory = Directory(root);
    _fs.Directory.CreateDirectory(directory);
    string temporary = _fs.Path.Join(directory, $"{Guid.NewGuid():N}.tmp");
    Stream archive = _fs.File.Open(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
    bool published = false;
    try {
      byte[] hash;
      await using (archive) {
        await LocalArchiveBuilder.WriteAdoptedAsync(_fs, item, archive, cancellationToken);
        // ZipArchive seeks back to fill in headers, so hash the finished bytes.
        archive.Position = 0;
        hash = await SHA256.HashDataAsync(archive, cancellationToken);
      }

      cancellationToken.ThrowIfCancellationRequested();
      string path = _fs.Path.Join(directory, Convert.ToHexStringLower(hash));
      if (!_fs.File.Exists(path)) {
        _fs.File.Move(temporary, path);
        published = true;
        RunTrace.Write("workspace", $"Kept the archive of a content package as {path}");
      }

      return Ref.FromFile(path);
    }
    finally {
      if (!published) {
        try {
          _fs.File.Delete(temporary);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
          // Prune can retry. Do not mask the original error or cancellation.
          RunTrace.Write("workspace", $"Cannot delete {temporary}: {ex.Message}");
        }
      }
    }
  }

  /// Deletes the files of .lip/local that no package of the state file has as its source, and
  /// the directory when it is then empty. Best effort; returns what could not be deleted.
  public IReadOnlyList<Exception> Prune(string root, LockFile lockFile) {
    string directory = Directory(root);
    if (!_fs.Directory.Exists(directory)) {
      return [];
    }

    HashSet<string> referenced = new(StringComparer.OrdinalIgnoreCase);
    foreach (LockedPackage package in lockFile.Packages) {
      if (Ref.TryParse(package.Ref, allowFile: true, out Ref? source, out _)
          && Holds(root, source)) {
        referenced.Add(_fs.Path.GetFileName(source.LocalPath));
      }
    }

    List<Exception> errors = [];
    try {
      foreach (string file in _fs.Directory.EnumerateFiles(directory)) {
        if (referenced.Contains(_fs.Path.GetFileName(file))) {
          continue;
        }

        try {
          _fs.File.Delete(file);
          RunTrace.Write("workspace", $"Deleted {file}, which no installed package has as its"
              + " source");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
          errors.Add(WorkspaceErrors.Wrap(ex, $"Cannot delete '{file}'."));
        }
      }

      if (!_fs.Directory.EnumerateFileSystemEntries(directory).Any()) {
        _fs.Directory.Delete(directory);
      }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      errors.Add(WorkspaceErrors.Wrap(ex, $"Cannot clean '{directory}'."));
    }

    return errors;
  }
}
