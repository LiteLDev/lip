using System.Collections.Concurrent;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;

namespace Lip.Cli.Tests.Infrastructure;

/// A MockFileSystem that records which files were read, moved, and which directories were
/// walked recursively.
internal sealed class RecordingFileSystem(MockFileSystem inner) : IFileSystem {
  private readonly ConcurrentQueue<string> _reads = new();
  private readonly ConcurrentQueue<string> _opens = new();
  private readonly ConcurrentQueue<string> _walks = new();
  private readonly ConcurrentQueue<(string From, string To)> _moves = new();

  public RecordingFileSystem() : this(new MockFileSystem()) { }

  public MockFileSystem Inner => inner;

  /// The paths read so far, with '/' separators.
  public IReadOnlyList<string> Reads => [.. _reads];

  /// The directories whose files were enumerated recursively, with '/' separators.
  public IReadOnlyList<string> Walks => [.. _walks];

  public IReadOnlyList<(string From, string To)> Moves => [.. _moves];

  public int ReadsOf(string suffix) => _reads.Count(r => r.EndsWith(suffix, StringComparison.Ordinal));

  /// How often a file was read whole or opened for reading.
  public int AccessesOf(string suffix) =>
      ReadsOf(suffix) + _opens.Count(r => r.EndsWith(suffix, StringComparison.Ordinal));

  public void Clear() {
    _opens.Clear();
    _reads.Clear();
    _walks.Clear();
    _moves.Clear();
  }

  public IFile File => new RecordingFile(inner, this);

  public IDirectory Directory => new RecordingDirectory(inner, this);

  public IFileInfoFactory FileInfo => inner.FileInfo;

  public IFileStreamFactory FileStream => inner.FileStream;

  public IPath Path => inner.Path;

  public IDirectoryInfoFactory DirectoryInfo => inner.DirectoryInfo;

  public IDriveInfoFactory DriveInfo => inner.DriveInfo;

  public IFileSystemWatcherFactory FileSystemWatcher => inner.FileSystemWatcher;

  public IFileVersionInfoFactory FileVersionInfo => inner.FileVersionInfo;

  public IRandomAccess RandomAccess => inner.RandomAccess;

  private static string Slashes(string path) => path.Replace('\\', '/');

  private sealed class RecordingFile(MockFileSystem fs, RecordingFileSystem owner) : MockFile(fs) {
    public override byte[] ReadAllBytes(string path) {
      owner._reads.Enqueue(Slashes(path));
      return fs.File.ReadAllBytes(path);
    }

    public override Task<byte[]> ReadAllBytesAsync(
        string path, CancellationToken cancellationToken = default) {
      owner._reads.Enqueue(Slashes(path));
      return fs.File.ReadAllBytesAsync(path, cancellationToken);
    }

    public override FileSystemStream Open(
        string path, FileMode mode, FileAccess access, FileShare share) {
      if (access == FileAccess.Read) {
        owner._opens.Enqueue(Slashes(path));
      }

      return base.Open(path, mode, access, share);
    }

    public override void Move(string sourceFileName, string destFileName, bool overwrite) {
      owner._moves.Enqueue((Slashes(sourceFileName), Slashes(destFileName)));
      base.Move(sourceFileName, destFileName, overwrite);
    }
  }

  private sealed class RecordingDirectory(MockFileSystem fs, RecordingFileSystem owner)
      : MockDirectory(fs, fs.Path.GetFullPath(".")) {
    public override IEnumerable<string> EnumerateFiles(
        string path, string searchPattern, SearchOption searchOption) {
      if (searchOption == SearchOption.AllDirectories) {
        owner._walks.Enqueue(Slashes(path));
      }

      return base.EnumerateFiles(path, searchPattern, searchOption);
    }

    public override string[] GetFiles(string path, string searchPattern, SearchOption searchOption) {
      if (searchOption == SearchOption.AllDirectories) {
        owner._walks.Enqueue(Slashes(path));
      }

      return base.GetFiles(path, searchPattern, searchOption);
    }
  }
}
