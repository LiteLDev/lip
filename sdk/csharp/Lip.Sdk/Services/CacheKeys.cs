using System.Security.Cryptography;
using System.Text;

namespace Lip.Sdk.Services;

/// Cache keys, named by the transport the data came over.
internal static class CacheKeys {
  /// Anything downloaded over HTTP(S): "http-" + the lowercase hex SHA-256 of the URL. The URL is
  /// hashed because CacheService uses the escaped key as a file name, and URLs can be longer than
  /// file names may be.
  public static string Http(string url) =>
      $"http-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url)))}";

  /// What says when and how the Http entry of a URL was received, to revalidate it: the Http key
  /// followed by ".meta" (protocol/lip-userspace.7.scd, "Cache").
  public static string HttpMeta(string url) => Http(url) + ".meta";
}
