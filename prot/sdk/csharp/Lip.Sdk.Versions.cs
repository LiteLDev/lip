// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Versions.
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

using Semver;

namespace Lip.Sdk.Versions;

/// <summary>
/// The versions a build of the game is (prot/lip-package.7.scd, "Game versions"): its release
/// a.b.c, and its patch a.b.c-patch.d, null for a build without one.
/// </summary>
public sealed record GameVersionNames(string Release, string? Patch);

/// <summary>
/// Game versions, one rule for the server and the client (prot/lip-package.7.scd, "Game
/// versions"; prot/lip-catalog.7.scd, "Compatibility of the client").
/// </summary>
public static class GameVersions {
  /// <summary>
  /// The versions of a build of the game: three or four decimal numbers separated by ".",
  /// optionally after "v" or "V", as given (white space is not trimmed), leading zeros dropped.
  /// a.b.c.d is the release a.b.c and the patch a.b.c-patch.d; a.b.c is the release alone. When
  /// the third number c is 1000 or more it packs the patch: c is c/100 and d is c%100, whatever
  /// the fourth number is. Null when build is none of these forms.
  /// </summary>
  public static GameVersionNames? ParseGame(string build) => throw null!;

  /// <summary>
  /// Whether a string is a build of the game (ParseGame).
  /// </summary>
  public static bool IsGame(string build) => throw null!;

  /// <summary>
  /// Whether two builds of the game are equal: as many numbers, each equal as a number, a
  /// leading "v" or "V" left out. A string that is not a build equals nothing.
  /// </summary>
  public static bool GamesEqual(string a, string b) => throw null!;

  /// <summary>
  /// Whether a build of the game satisfies the range of a dependency on the game: its release
  /// does, or, for a range that contains "-patch", its patch does; the patch is compared with no
  /// other range. A string that is not a build, or a range lip rejects, satisfies nothing.
  /// </summary>
  public static bool Satisfies(string build, string range) => throw null!;

  /// <summary>
  /// Whether a build of the game satisfies one of ranges.
  /// </summary>
  public static bool SatisfiesAny(string build, IEnumerable<string> ranges) => throw null!;

  /// <summary>
  /// Whether a build of the game satisfies every one of ranges, as setting up an instance
  /// requires (prot/lip-catalog.7.scd, "Setting up an instance").
  /// </summary>
  public static bool SatisfiesAll(string build, IEnumerable<string> ranges) => throw null!;

  /// <summary>
  /// Whether the games (a.b.c) of the catalogue list a build, compared by its release.
  /// </summary>
  public static bool GamesInclude(IEnumerable<string> games, string build) => throw null!;
}

/// <summary>
/// Comparing and matching package versions as the clients of the catalogue do
/// (prot/lip-catalog.7.scd, "Installing from the catalogue"): SemVer precedence where both are
/// SemVer versions, a dotted compare of numbers otherwise; prereleases are versions with a "-".
/// </summary>
public static partial class VersionOrder {
  /// <summary>
  /// s without white space at either end and without a leading "v" or "V".
  /// </summary>
  public static string NormalizeSemverInput(string s) => throw null!;

  /// <summary>
  /// Orders package versions: valid SemVer versions (a leading "v" allowed) above anything
  /// else, by precedence, numeric prerelease identifiers compared as numbers; others by text,
  /// ignoring case first.
  /// </summary>
  public static int CompareSemverLike(string a, string b) => throw null!;

  /// <summary>
  /// Whether a version is a SemVer version as CompareSemverLike reads one.
  /// </summary>
  public static bool IsSemver(string version) => throw null!;

  /// <summary>
  /// A dotted compare: missing parts count as 0, numeric parts compare as numbers, others as
  /// text.
  /// </summary>
  public static int CompareVersions(string a, string b) => throw null!;

  /// <summary>
  /// Whether version, a SemVer version (a leading "v" allowed), satisfies the range, read as lip
  /// reads the range of a dependency (VersionRange). A version or a range that does not parse
  /// satisfies nothing.
  /// </summary>
  public static bool InRange(string version, string range) => throw null!;

  /// <summary>
  /// Whether version satisfies one of ranges; false for none.
  /// </summary>
  public static bool Compatible(string version, IEnumerable<string> ranges) => throw null!;

  /// <summary>
  /// Whether one of versions satisfies one of ranges.
  /// </summary>
  public static bool CompatibleWithAny(
      IReadOnlyCollection<string> ranges,
      IEnumerable<string> versions) => throw null!;

  /// <summary>
  /// Whether a package version is a release: it has no "-".
  /// </summary>
  public static bool IsStable(string version) => throw null!;

  /// <summary>
  /// Whether a version of LeviLamina is a prerelease: a SemVer prerelease, or "rc" anywhere.
  /// </summary>
  public static bool IsPrerelease(string version) => throw null!;

  /// <summary>
  /// Whether a version of LeviLamina is a release candidate: "rc" anywhere, in any case.
  /// </summary>
  public static bool IsReleaseCandidate(string version) => throw null!;

  /// <summary>
  /// Whether two dotted versions are the same build, part by part, numbers as numbers.
  /// </summary>
  public static bool VersionEqual(string a, string b) => throw null!;

  /// <summary>
  /// Whether prefix names version on dotted part boundaries.
  /// </summary>
  public static bool HasVersionPrefix(string version, string prefix) => throw null!;
}

/// <summary>
/// A version constraint used during resolution. Null wherever one is accepted means "any".
/// </summary>
public interface IVersionConstraint {
  public bool IsSatisfiedBy(SemVersion version);
}

/// <summary>
/// A range (prot/lip-package.7.scd, "Terms"): a string that SemVersionRange.Parse of Semver 3.0.0
/// accepts with its default options, with the matching semantics of that range.
/// </summary>
public class VersionRange : IVersionConstraint {
  // No public constructor.
  internal VersionRange() => throw null!;

  /// <summary>
  /// The range exactly as written.
  /// </summary>
  public string Text { get; }

  public SemVersionRange Range { get; }

  /// <summary>
  /// How a range is written, for messages.
  /// </summary>
  public const string Syntax = "A version range is written like 1.2.3, ~1.2.0," + " ^1.2.0, >=1.2.0 <2.0.0, 1.* or *, with SemVer versions without a leading 'v', and" + " alternatives separated by ||.";

  public static bool TryParse(string s, out VersionRange? range) => throw null!;

  public bool IsSatisfiedBy(SemVersion version) => throw null!;
}

/// <summary>
/// A build of the game (prot/lip-sdk.3.scd, "versions", GameVersion; prot/lip-package.7.scd,
/// "Game versions"): the build as its list names it ("1.21.132.1"), its release ("1.21.132"),
/// its patch ("1.21.132-patch.1", or null for a build without one), its build hint ("windows",
/// "linux", or "" for the one the host chooses), and whether its list names it a preview.
/// </summary>
public sealed record GameVersion(
    string Build,
    string Release,
    string? Patch,
    string BuildHint,
    bool Preview = false) {
}
