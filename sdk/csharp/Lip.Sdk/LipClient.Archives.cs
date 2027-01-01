using System.IO.Abstractions;
using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Mcmod;
using Lip.Sdk.Internal.Sources;

namespace Lip.Sdk;

/// Archives (protocol/lip-package.7.scd, "Terms").
public sealed partial class LipClient {
  /// Opens a directory archive at path.
  public static IStreamArchiveReader OpenDirectory(string path) {
    ArgumentNullException.ThrowIfNull(path);
    IFileSystem fs = SdkTestHooks.FileSystemForPath(path);
    string full = fs.Path.GetFullPath(path);
    if (!fs.Directory.Exists(full)) {
      throw new LipException(
          ErrorCodes.PkgLocalNotFound, $"The directory '{path}' does not exist.");
    }

    return new OpenedArchive(new DirectorySource(fs, full));
  }

  /// Opens a ZIP archive at path.
  public static IStreamArchiveReader OpenZip(string path) {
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

    return new OpenedArchive(source, content);
  }
}
