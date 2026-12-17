// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Versions (prot/lip-sdk.3.scd, "versions").
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: every item of
// prot/lip-sdk.3.scd is declared here, and no public item outside it is part of the API
// (prot/lip-protocol.7.scd). What each operation does is defined by the pages of prot/ named in
// the doc comments.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task is asynchronous). A class none of whose constructors is part of the API lists an internal
// one, so that it gets no default one.

namespace Lip.Sdk.Versions;

/// <summary>
/// SemVer versions, version ranges and game versions (prot/lip-sdk.3.scd, "versions").
/// </summary>
public static class Versions {
  /// <summary>
  /// Parses a strict SemVer 2.0.0 version without a leading "v"; null when version is not valid.
  /// </summary>
  public static SemVer? Parse(string version) => throw null!;

  /// <summary>
  /// SemVer precedence: negative, 0 or positive.
  /// </summary>
  public static int Compare(string a, string b) => throw null!;

  /// <summary>
  /// Whether version is a prerelease (prot/lip-catalog.7.scd, "Versions and variants").
  /// </summary>
  public static bool IsPrerelease(string version) => throw null!;

  /// <summary>
  /// Whether version is stable (not a prerelease; prot/lip-catalog.7.scd, "Versions and
  /// variants").
  /// </summary>
  public static bool IsStable(string version) => throw null!;

  /// <summary>
  /// Whether version satisfies range (prot/lip-package.7.scd, "Terms", range). An invalid range
  /// is satisfied by no version.
  /// </summary>
  public static bool Satisfies(string version, string range) => throw null!;

  /// <summary>
  /// Parses a build of the game, one rule for the server and the client (prot/lip-package.7.scd,
  /// "Game versions"); null when build is not a build of the game.
  /// </summary>
  public static GameVersion? ParseGame(string build) => throw null!;

  /// <summary>
  /// Whether game satisfies a game dependency range (prot/lip-package.7.scd, "Game versions").
  /// </summary>
  public static bool GameSatisfies(GameVersion game, string range) => throw null!;

  /// <summary>
  /// Whether two game build strings name the same build (prot/lip-package.7.scd, "Game
  /// versions").
  /// </summary>
  public static bool GamesEqual(string a, string b) => throw null!;
}

/// <summary>
/// A parsed SemVer 2.0.0 version (prot/lip-sdk.3.scd, "versions").
/// </summary>
public sealed record SemVer(
    long Major,
    long Minor,
    long Patch,
    IReadOnlyList<string> Prerelease,
    IReadOnlyList<string> Build);

/// <summary>
/// A build of the game (prot/lip-sdk.3.scd, "versions", GameVersion; prot/lip-package.7.scd,
/// "Game versions"): its build as listed, its release, its patch (null without one), its build
/// hint ("" from ParseGame), and whether its file lists it as a preview.
/// </summary>
public sealed record GameVersion(
    string Build,
    string Release,
    string? Patch,
    string BuildHint,
    bool Preview = false);
