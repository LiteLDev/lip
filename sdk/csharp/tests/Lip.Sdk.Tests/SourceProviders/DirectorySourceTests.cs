using System.IO.Abstractions;
using System.Net.Sockets;
using Lip.Sdk.Internal.Mcmod;
using Lip.Sdk.Internal.Sources;
using Lip.Sdk.Tests.Infrastructure;

namespace Lip.Sdk.Tests.SourceProviders;

/// Directory archives (protocol/lip-package.7.scd, "Terms") on the real file system.
public class DirectorySourceTests : IDisposable {
  private readonly string _root = UnixFileTypeTests.MakeTempRootPath();

  public DirectorySourceTests() {
    Directory.CreateDirectory(_root);
  }

  public void Dispose() {
    if (Directory.Exists(_root)) {
      Directory.Delete(_root, recursive: true);
    }
    GC.SuppressFinalize(this);
  }

  [Fact]
  public void Keys_RegularFiles_AreListedInOrdinalOrder() {
    // Arrange
    Directory.CreateDirectory(Path.Join(_root, "sub"));
    File.WriteAllText(Path.Join(_root, "b.txt"), "b");
    File.WriteAllText(Path.Join(_root, "sub", "a.txt"), "a");

    // Act
    DirectorySource source = new(new FileSystem(), _root);

    // Assert
    Assert.Equal(["b.txt", "sub/a.txt"], source.Keys);
  }

  [Fact]
  public void Keys_FifoAndSocket_AreLeftOut() {
    Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no FIFOs or socket files.");

    // Arrange: only regular files are part of a directory archive.
    Directory.CreateDirectory(Path.Join(_root, "sub"));
    File.WriteAllText(Path.Join(_root, "a.txt"), "a");
    UnixFileTypeTests.MakeFifo(Path.Join(_root, "sub", "fifo"));
    using Socket socket = UnixFileTypeTests.MakeSocket(Path.Join(_root, "socket"));

    // Act
    DirectorySource source = new(new FileSystem(), _root);

    // Assert
    Assert.Equal(["a.txt"], source.Keys);
  }

  [Theory]
  [InlineData(@"a\b.txt")]
  [InlineData(@"d\e/f.txt")]
  public void Keys_NameWithBackslash_Throws(string path) {
    Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows names cannot contain '\\'.");

    // Arrange: such a directory is not an archive (protocol/lip-package.7.scd, "Terms").
    string full = Path.Join(_root, path);
    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
    File.WriteAllText(full, "x");
    DirectorySource source = new(new FileSystem(), _root);

    // Act & Assert
    ArchiveUnavailableException ex =
        Assert.Throws<ArchiveUnavailableException>(() => source.Keys.ToList());
    Assert.Contains("'\\'", ex.Message);
  }
}
