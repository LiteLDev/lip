using System.IO.Abstractions;
using System.IO.Compression;
using Lip.Sdk.Host;
using Lip.Sdk.Sources;

namespace Lip.Sdk.Mcmod;

/// Builds deterministic ZIP archives for locally-stored content packages kept in .lip/local/
/// (protocol/lip-workspace.7.scd, "Content packages"; protocol/lip-sdk.3.scd, "Local content").
internal static class LocalArchiveBuilder {
  private static readonly DateTimeOffset s_entryTime = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

  public static async Task<byte[]> BuildAsync(
      byte[] manifest,
      Host.IArchiveReader? archive,
      CancellationToken cancellationToken = default) {
    using MemoryStream stream = new();
    using (ZipArchive zip = new(stream, ZipArchiveMode.Create, leaveOpen: true)) {
      WriteEntry(zip, PackageFormat.FileName, manifest, CompressionLevel.Optimal);
      if (archive is not null) {
        foreach (string file in archive.Files().Order(StringComparer.Ordinal)) {
          cancellationToken.ThrowIfCancellationRequested();
          if (string.Equals(file, PackageFormat.FileName, StringComparison.Ordinal)) {
            continue;
          }

          byte[] content = await archive.OpenAsync(file, cancellationToken);
          WriteEntry(zip, file, content, CompressionLevel.NoCompression);
        }
      }
    }

    return stream.ToArray();
  }

  // Stream both ZIP layers directly to the store. A world, or even a single file in it,
  // can be larger than the maximum size of a MemoryStream.
  public static async Task WriteAdoptedAsync(
      IFileSystem fs,
      AdoptedContent item,
      Stream destination,
      CancellationToken cancellationToken) {
    using ZipArchive zip = new(destination, ZipArchiveMode.Create, leaveOpen: true);
    WriteEntry(zip, PackageFormat.FileName, item.Manifest, CompressionLevel.Optimal);
    using Stream content = OpenEntry(zip, item.ContentFileName, CompressionLevel.NoCompression);
    if (!fs.Directory.Exists(item.ContentPath)) {
      await using Stream file = fs.File.OpenRead(item.ContentPath);
      await file.CopyToAsync(content, cancellationToken);
      return;
    }

    DirectorySource source = new(fs, item.ContentPath);
    using ZipArchive inner = new(content, ZipArchiveMode.Create, leaveOpen: true);
    foreach (string key in source.Keys) {
      cancellationToken.ThrowIfCancellationRequested();
      await using Stream file = await source.OpenRead(key);
      using Stream entry = OpenEntry(inner, key, CompressionLevel.Optimal);
      await file.CopyToAsync(entry, cancellationToken);
    }
  }

  private static void WriteEntry(
      ZipArchive zip, string path, byte[] content, CompressionLevel level) {
    using Stream entryStream = OpenEntry(zip, path, level);
    entryStream.Write(content);
  }

  private static Stream OpenEntry(ZipArchive zip, string path, CompressionLevel level) {
    ZipArchiveEntry entry = zip.CreateEntry(path, level);
    entry.LastWriteTime = s_entryTime;
    // Regular file of mode 0644, as ZipValidator requires of package archives.
    entry.ExternalAttributes = 0x81A4 << 16;
    return entry.Open();
  }
}
