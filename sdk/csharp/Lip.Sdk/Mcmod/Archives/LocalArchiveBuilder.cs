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

  public static async Task<byte[]> BuildAdoptedAsync(
      IFileSystem fs,
      AdoptedContent item,
      CancellationToken cancellationToken = default) {
    byte[] contentBytes;
    if (fs.Directory.Exists(item.ContentPath)) {
      contentBytes = await ZipSourceAsync(new DirectorySource(fs, item.ContentPath), cancellationToken);
    } else {
      contentBytes = await fs.File.ReadAllBytesAsync(item.ContentPath, cancellationToken);
    }

    using MemoryStream stream = new();
    using (ZipArchive zip = new(stream, ZipArchiveMode.Create, leaveOpen: true)) {
      WriteEntry(zip, PackageFormat.FileName, item.Manifest, CompressionLevel.Optimal);
      WriteEntry(zip, item.ContentFileName, contentBytes, CompressionLevel.NoCompression);
    }

    return stream.ToArray();
  }

  private static async Task<byte[]> ZipSourceAsync(
      ISource source, CancellationToken cancellationToken) {
    using MemoryStream stream = new();
    using (ZipArchive zip = new(stream, ZipArchiveMode.Create, leaveOpen: true)) {
      foreach (string key in source.Keys.Order(StringComparer.Ordinal)) {
        cancellationToken.ThrowIfCancellationRequested();
        await using Stream file = await source.OpenRead(key);
        using MemoryStream content = new();
        await file.CopyToAsync(content, cancellationToken);
        WriteEntry(zip, key, content.ToArray(), CompressionLevel.Optimal);
      }
    }

    return stream.ToArray();
  }

  private static void WriteEntry(
      ZipArchive zip, string path, byte[] content, CompressionLevel level) {
    ZipArchiveEntry entry = zip.CreateEntry(path, level);
    entry.LastWriteTime = s_entryTime;
    // Regular file of mode 0644, as ZipValidator requires of package archives.
    entry.ExternalAttributes = 0x81A4 << 16;
    using Stream entryStream = entry.Open();
    entryStream.Write(content);
  }
}
