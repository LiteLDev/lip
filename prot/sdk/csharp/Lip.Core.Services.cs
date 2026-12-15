// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Core): namespace
// Lip.Core.Services.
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

using Lip.Core.Infrastructure;
using System.IO.Abstractions;

namespace Lip.Core.Services;

/// <summary>
/// The lip cache (prot/lip-userspace.7.scd, "Cache"). Failures of the file system are IOExceptions
/// or UnauthorizedAccessExceptions naming the cache path; failures of a factory are passed on as
/// they are.
/// </summary>
public class CacheService(IFileSystem fileSystem, IUserInteraction userInteraction) : ICacheService {
  public Task Clean() => throw null!;

  /// <summary>
  /// Writes a missing entry atomically (prot/lip-userspace.7.scd, "Cache"): the factory writes a
  /// uniquely named &lt;N&gt;.tmp file in the cache directory, which is then renamed to the entry.
  /// </summary>
  public Task<IFileInfo> GetOrCreateFile(string key, Func<IFileInfo, Task> factory) => throw null!;

  /// <summary>
  /// Writes the entry of a key atomically through a .tmp file, replacing the one there is with
  /// a file of the same meaning (prot/lip-userspace.7.scd, "Cache").
  /// </summary>
  public Task PutFile(string key, byte[] content) => throw null!;

  public Task<IFileInfo?> TryGetFile(string key) => throw null!;
}

public interface ICacheService {
  Task Clean();

  Task<IFileInfo> GetOrCreateFile(string key, Func<IFileInfo, Task> factory);

  /// <summary>
  /// Returns the cached file for the key, or null if it is not cached. Never creates anything.
  /// </summary>
  Task<IFileInfo?> TryGetFile(string key);

  /// <summary>
  /// Writes the entry of a key atomically, replacing the one there is.
  /// </summary>
  Task PutFile(string key, byte[] content);
}
