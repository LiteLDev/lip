// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Core): namespace
// Lip.Core.Git.
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: the public types and
// members that carry out what the clients of the SDK need (the lip command-line program, and the
// capabilities that the launchers LeviLauncher and LeviLauncher-Android need of all SDKs of lip),
// with every public type that their signatures reach. A public type or member of Lip.Core that
// these files do not declare is not part of the API (prot/lip-protocol.7.scd). What the SDK does
// is defined by the other pages of prot/; the doc comments name them.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task or ValueTask is asynchronous). Of the attributes, only those that change how the API is
// called (nullability, [Flags], [Obsolete]) are kept. A type lists its public properties and
// fields, but of its methods and constructors only those that are part of the API; a class
// none of whose constructors is part of the API lists an internal one, so that it gets no
// default one.

using Flurl.Http;
using Flurl;
using Lip.Core.Infrastructure;
using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Net;
using System.Runtime.ExceptionServices;

namespace Lip.Core.Git;

/// <summary>
/// What a git remote client read of immutable objects: the file lists of commits and the
/// contents of blobs, by repository and object id. An object id names its content, which the
/// client checks as it reads a pack, so what is kept here is what the remote would send again.
/// Bounded by an estimate of the memory it takes; the entries used least recently are dropped
/// first.
///
/// Shared keeps what the commands of this process read, so that the daemon, which carries out
/// the commands of many lip processes, reads each object once while it runs (until the entry is
/// dropped). The tags and branches of a repository are not objects and are not kept here: each
/// command reads them again.
/// </summary>
public sealed class GitObjectCache {
  // No public constructor.
  internal GitObjectCache() => throw null!;

  public const long DefaultMaxBytes = 64L * 1024 * 1024;

  /// <summary>
  /// Blobs larger than this are not kept, so that one large file does not push out everything
  /// else.
  /// </summary>
  public const int MaxBlobBytes = 4 * 1024 * 1024;

  public static GitObjectCache Shared { get; }
}

/// <summary>
/// A managed client for the git smart-HTTP protocol version 2 (read-only, upload-pack).
///
/// The first request to a repository is sent straight to its git-upload-pack endpoint, assuming a
/// protocol version 2 server with shallow and partial fetches (as GitHub is), which saves the
/// capability advertisement round trip. When that request fails, the client reads the
/// advertisement (GET info/refs) as it would otherwise have done first, and repeats the request
/// with what the server really offers; a server that does not answer as assumed is never assumed
/// again, so its behavior is that of a client that always reads the advertisement first.
///
/// ListTree uses a shallow partial fetch (deepen 1, filter blob:none) so only commits and trees
/// are transferred; FetchBlobs then fetches individual blobs by object id. A remote that does not
/// support both is not used, so a repository is never cloned in full.
///
/// GitTreeEntry.Mode is the octal mode digits read as a decimal number, exactly as git prints
/// them: 100644 (regular file), 100755 (executable) or 120000 (symlink).
///
/// The stream passed to FetchBlobs' onBlob callback is only valid during the callback, which must
/// read it before returning. Callbacks are invoked sequentially, never concurrently.
///
/// File lists of commits and blobs are kept in objects (a GitObjectCache of its own unless one is
/// given), and read from it instead of the remote.
///
/// Every failure names what the client was trying to do and with which server; the technical
/// detail (status line, malformed data, the server's own message) is kept as inner exception.
/// </summary>
public class GitRemoteClient(Url? githubProxy, GitObjectCache? objects = null) : IGitRemoteClient {
  public const string UserAgent = "git/2.0 (lip)";

  public Task<IReadOnlyList<GitRemoteRef>> ListRefs(
      Url repoUrl,
      IEnumerable<string> refPrefixes) => throw null!;

  public Task<IReadOnlyList<GitTreeEntry>> ListTree(Url repoUrl, string commitish) => throw null!;

  public Task FetchBlobs(
      Url repoUrl,
      IReadOnlyCollection<string> blobObjectIds,
      Func<string, Stream, Task> onBlob) => throw null!;
}

public record GitRemoteRef(string Name, string ObjectId, string? PeeledObjectId);

public record GitTreeEntry(string Path, int Mode, string ObjectId) {
  /// <summary>
  /// Whether the entry is a regular (possibly executable) file rather than a symlink. Mode holds
  /// git's octal mode digits read as a decimal number, e.g. 100644, 100755 or 120000.
  /// </summary>
  public bool IsRegularFile => throw null!;
}

public interface IGitRemoteClient {
  /// <summary>
  /// Lists refs whose names start with any of the given prefixes. Annotated tags carry PeeledObjectId.
  /// </summary>
  Task<IReadOnlyList<GitRemoteRef>> ListRefs(Url repoUrl, IEnumerable<string> refPrefixes);

  /// <summary>
  /// Recursively lists blob entries ('/'-separated paths relative to the root tree) of the given
  /// commit or tag object id without downloading any blob content. Gitlinks are excluded.
  /// </summary>
  Task<IReadOnlyList<GitTreeEntry>> ListTree(Url repoUrl, string commitish);

  /// <summary>
  /// Downloads the given blobs; onBlob is invoked once per object id with a readable content stream.
  /// </summary>
  Task FetchBlobs(
      Url repoUrl,
      IReadOnlyCollection<string> blobObjectIds,
      Func<string, Stream, Task> onBlob);
}
