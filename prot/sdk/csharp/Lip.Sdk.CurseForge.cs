// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.CurseForge.
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: the public types and
// members that carry out what the clients of the SDK need (the lip command-line program, and the
// capabilities that the launchers LeviLauncher and LeviLauncher-Android need of all SDKs of lip),
// with every public type that their signatures reach. A public type or member of Lip.Sdk that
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

using Lip.Sdk.Catalog;

namespace Lip.Sdk.CurseForge;

/// <summary>
/// Reads CurseForge for Resources (prot/lip-tui.1.scd, "CurseForge") with an API key, and
/// keeps nothing on disk. A feed of a search in an order is kept for ten minutes
/// (ModCatalogClient.StaleAfter), and so are the classes of Minecraft Bedrock and the files of
/// the projects.
///
/// get reads the text at a URL of the API: an HTTPS GET with the API key when not given, and
/// none without a key (Available). apiKey is the API key, CurseForge.ApiKey when not given. clock
/// tells the time in milliseconds. A client that is not enabled reads nothing.
/// </summary>
public sealed partial class CurseForgeCatalogClient(
    Func<string, CancellationToken, Task<string>>? get = null,
    Func<long>? clock = null,
    bool enabled = true,
    string? apiKey = null) {
  /// <summary>
  /// The slugs of the classes of Minecraft Bedrock whose content a server uses.
  /// </summary>
  public static IReadOnlyList<string> ClassSlugs { get; }

  /// <summary>
  /// Whether CurseForge can be read: not without an API key.
  /// </summary>
  public bool Available => throw null!;

  /// <summary>
  /// Whether an id is that of a project of CurseForge.
  /// </summary>
  public static bool IsProject(string id) => throw null!;

  /// <summary>
  /// The feed of a search in an order; Relevance and Popularity read the same one.
  /// </summary>
  public CurseForgeFeed Feed(string search, CatalogSort sort) => throw null!;

  /// <summary>
  /// The file of a project as Resources shows it: its installable files as versions,
  /// each with one entry of the default variant for a server, as its package file has it
  /// (prot/lip-package.7.scd, "CurseForge"); and its description as its README.
  /// </summary>
  public Task<CatalogDetail> GetDetailAsync(
      string id,
      CancellationToken cancellationToken = default) => throw null!;
}

/// <summary>
/// The projects of CurseForge that one search of Resources lists, in one order, read a
/// page of the search API at a time (prot/lip-tui.1.scd, "CurseForge"). A project is listed
/// when it is of a class whose content a server uses (CurseForgeCatalogClient.Classes) and
/// one of its latest files is installable (prot/lip-package.7.scd, "CurseForge").
/// </summary>
public sealed class CurseForgeFeed {
  // No public constructor.
  internal CurseForgeFeed() => throw null!;

  /// <summary>
  /// How many projects a page of the search API has at most.
  /// </summary>
  public const int PageSize = 50;

  /// <summary>
  /// How many projects the search API gives at most, from the first.
  /// </summary>
  public const int Limit = 10000;

  /// <summary>
  /// What was read.
  /// </summary>
  public CurseForgeListing Listing { get => throw null!; }

  /// <summary>
  /// Whether a page is being read.
  /// </summary>
  public bool Reading { get => throw null!; }

  /// <summary>
  /// Reads the next page, unless every one was; a call while a page is read waits for that
  /// one. Throws CatalogUnavailableException when the page cannot be read, which reads it
  /// again on the next call.
  /// </summary>
  public Task ReadNextAsync(CancellationToken cancellationToken = default) => throw null!;
}

/// <summary>
/// What was read of CurseForge for Resources: the projects that it shows, in the order
/// CurseForge gave them, and whether every project of the order was read.
/// </summary>
public sealed record CurseForgeListing(IReadOnlyList<CatalogMod> Mods, bool Exhausted) {
  /// <summary>
  /// Nothing read yet.
  /// </summary>
  public static CurseForgeListing Empty { get; }
}
