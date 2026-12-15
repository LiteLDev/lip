// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Core): namespace
// Lip.Core.Sources.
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
using Lip.Core.Mcmod;
using System.IO.Abstractions;

namespace Lip.Core.Sources;

/// <summary>
/// A directory archive (prot/lip-package.7.scd, "Terms"): the regular files below a directory of
/// the local file system, keyed by their '/'-separated path relative to it, in ordinal order. Links
/// are not followed and special files (FIFOs, sockets, device nodes) are left out; an inaccessible
/// entry fails the listing rather than being left out.
/// </summary>
public class DirectorySource : ISource {
  public DirectorySource(IFileSystem fileSystem, string root) => throw null!;

  public IEnumerable<string> Keys => throw null!;

  public Task<Stream> OpenRead(string key) => throw null!;
}

public interface ISource {
  public IEnumerable<string> Keys { get; }

  public Task<Stream> OpenRead(string key);

  /// <summary>
  /// Hints that the given keys are about to be read, so sources that fetch lazily can
  /// download them in a single batch. Sources that already hold their content do nothing.
  /// </summary>
  public Task Prefetch(IEnumerable<string> keys) => throw null!;
}
