using System.IO.Abstractions;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Lip.Cli.Infrastructure;

/// Opens a file as a lock that one process holds at a time: without sharing on Windows, and with an
/// exclusive flock elsewhere, which FileShare.None takes.
///
/// On Linux it also takes a record lock on the file. Linux ignores a flock where a record lock is
/// asked for and the other way round, and Java can only take record locks. It is a lock of the
/// open file, not of the process, which would lose it when it closes the file anywhere else.
/// macOS checks both kinds against each other: there the flock is enough, and may itself be in the
/// way of a record lock.
internal static class ExclusiveFile {
  // <fcntl.h> of Linux, the same on every architecture .NET runs on.
  private const int _ofdGetLock = 36;
  private const int _ofdSetLock = 37;
  private const short _writeLock = 1;
  private const short _noLock = 2;
  private const int _interrupted = 4;
  private const int _tryAgain = 11;

  /// Creates the file if missing and locks it until the stream is disposed. Throws the IOException
  /// of FileShare.None when another process holds the lock.
  public static FileSystemStream Open(IFileSystem fs, string path) {
    FileSystemStream stream = fs.FileStream.New(
        path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, bufferSize: 1);
    if (OperatingSystem.IsLinux()
        && HandleOf(stream) is SafeFileHandle file
        && !TryLock(() => SetRecordLock(file))) {
      stream.Dispose();
      throw new IOException($"Another process holds a record lock on '{path}'.");
    }

    return stream;
  }

  /// Whether another process holds the record lock of an open file, without taking it.
  public static bool HasRecordLock(FileSystemStream stream) {
    RecordLock whole = new() { Type = _writeLock };
    return OperatingSystem.IsLinux()
        && HandleOf(stream) is SafeFileHandle file
        && Fcntl(file, _ofdGetLock, ref whole) != -1
        && whole.Type != _noLock;
  }

  /// Whether no other process holds the record lock that setLock asks for, which returns an errno,
  /// or 0. Where the file system or the kernel has no such lock, the flock alone holds.
  private static bool TryLock(Func<int> setLock) {
    int error;
    do {
      error = setLock();
    } while (error == _interrupted);

    return error != _tryAgain;
  }

  /// The handle of a file of the real file system, or null for one of another IFileSystem.
  private static SafeFileHandle? HandleOf(FileSystemStream stream) {
    try {
      return ((FileStream)stream).SafeFileHandle;
    }
    catch (InvalidCastException) {
      return null;
    }
  }

  private static int SetRecordLock(SafeFileHandle file) {
    RecordLock whole = new() { Type = _writeLock };
    return Fcntl(file, _ofdSetLock, ref whole) == -1 ? Marshal.GetLastPInvokeError() : 0;
  }

  // Variadic in C, which on the architectures of Linux passes the pointer like any other.
  [DllImport("libc", EntryPoint = "fcntl", SetLastError = true)]
  private static extern int Fcntl(SafeFileHandle file, int command, ref RecordLock recordLock);

  /// The struct flock, whose other fields are 0 for all of a file, wherever they are.
  [StructLayout(LayoutKind.Explicit, Size = 32)]
  private struct RecordLock {
    [FieldOffset(0)]
    public short Type;
  }
}
