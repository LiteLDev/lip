using Lip.Sdk.Internal.Git;

namespace Lip.Sdk.Tests.Git;

public class GitObjectCacheTests {
  private const string Repo = "https://github.com/owner/repo";
  private static readonly string s_a = new('a', 40);
  private static readonly string s_b = new('b', 40);
  private static readonly string s_c = new('c', 40);

  [Fact]
  public void Blobs_KeptByRepositoryAndObjectId() {
    GitObjectCache cache = new();
    cache.AddBlob(Repo, s_a, [1, 2, 3]);

    Assert.True(cache.TryGetBlob(Repo, s_a, out byte[] content));
    Assert.Equal([1, 2, 3], content);
    Assert.False(cache.TryGetBlob("https://github.com/other/repo", s_a, out _));
    Assert.False(cache.TryGetBlob(Repo, s_b, out _));
  }

  [Fact]
  public void Full_DropsLeastRecentlyUsedFirst() {
    // Each entry takes 64 + 100 bytes; three do not fit.
    GitObjectCache cache = new(maxBytes: 400);
    cache.AddBlob(Repo, s_a, new byte[100]);
    cache.AddBlob(Repo, s_b, new byte[100]);
    Assert.True(cache.TryGetBlob(Repo, s_a, out _));

    cache.AddBlob(Repo, s_c, new byte[100]);

    Assert.True(cache.TryGetBlob(Repo, s_a, out _));
    Assert.False(cache.TryGetBlob(Repo, s_b, out _));
    Assert.True(cache.TryGetBlob(Repo, s_c, out _));
  }

  [Fact]
  public void LargeBlob_NotKept() {
    GitObjectCache cache = new();
    cache.AddBlob(Repo, s_a, new byte[GitObjectCache.MaxBlobBytes + 1]);

    Assert.False(cache.TryGetBlob(Repo, s_a, out _));
  }

  [Fact]
  public void Trees_KeptApartFromBlobs() {
    GitObjectCache cache = new();
    IReadOnlyList<GitTreeEntry> tree = [new GitTreeEntry("lip.toml", 100644, s_b)];
    cache.AddTree(Repo, s_a, tree);

    Assert.True(cache.TryGetTree(Repo, s_a, out IReadOnlyList<GitTreeEntry> kept));
    Assert.Same(tree, kept);
    Assert.False(cache.TryGetBlob(Repo, s_a, out _));
  }
}
