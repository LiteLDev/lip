using Semver;

namespace Lip.Sdk.Versions;

/// SemVer versions, version ranges and game versions (protocol/lip-sdk.3.scd, "versions").
public static class Versions {
  /// Parses a strict SemVer 2.0.0 version without a leading "v"; null when version is not valid.
  public static SemVer? Parse(string version) {
    if (string.IsNullOrEmpty(version)
        || !SemVersion.TryParse(version, SemVersionStyles.Strict, out SemVersion? parsed)
        || parsed.Major > long.MaxValue
        || parsed.Minor > long.MaxValue
        || parsed.Patch > long.MaxValue) {
      return null;
    }

    return new SemVer(
        (long)parsed.Major,
        (long)parsed.Minor,
        (long)parsed.Patch,
        [.. parsed.PrereleaseIdentifiers.Select(i => i.Value)],
        [.. parsed.MetadataIdentifiers.Select(i => i.Value)]);
  }

  /// SemVer precedence: negative, 0 or positive.
  public static int Compare(string a, string b) {
    if (SemVersion.TryParse(a, SemVersionStyles.Strict, out SemVersion? va)
        && SemVersion.TryParse(b, SemVersionStyles.Strict, out SemVersion? vb)) {
      return SemVersion.ComparePrecedence(va, vb);
    }

    return VersionOrder.CompareSemverLike(a, b);
  }

  /// Whether version is a prerelease (protocol/lip-catalog.7.scd, "Versions and variants").
  public static bool IsPrerelease(string version) =>
      version is not null && version.Contains('-');

  /// Whether version is stable (not a prerelease; protocol/lip-catalog.7.scd, "Versions and
  /// variants").
  public static bool IsStable(string version) =>
      version is not null && !version.Trim().Contains('-');

  /// Whether version satisfies range (protocol/lip-package.7.scd, "Terms", range). An invalid range
  /// is satisfied by no version.
  public static bool Satisfies(string version, string range) =>
      version is not null
      && range is not null
      && SemVersion.TryParse(version, SemVersionStyles.Strict, out SemVersion? parsed)
      && VersionRange.TryParse(range, out VersionRange? r)
      && r!.IsSatisfiedBy(parsed);

  /// Parses a build of the game, one rule for the server and the client (protocol/lip-package.7.scd,
  /// "Game versions"); null when build is not a build of the game.
  public static GameVersion? ParseGame(string build) =>
      build is not null && GameVersions.ParseGame(build) is { } names
          ? new GameVersion(build, names.Release, names.Patch, "", false)
          : null;

  /// Whether game satisfies a game dependency range (protocol/lip-package.7.scd, "Game versions").
  public static bool GameSatisfies(GameVersion game, string range) {
    ArgumentNullException.ThrowIfNull(game);
    if (range is null) {
      return false;
    }

    return VersionOrder.InRange(game.Release, range)
        || (game.Patch is { } patch
            && range.Contains("-patch", StringComparison.Ordinal)
            && VersionOrder.InRange(patch, range));
  }

  /// Whether two game build strings name the same build (protocol/lip-package.7.scd, "Game
  /// versions").
  public static bool GamesEqual(string a, string b) =>
      a is not null && b is not null && GameVersions.GamesEqual(a, b);
}

/// A parsed SemVer 2.0.0 version (protocol/lip-sdk.3.scd, "versions").
public sealed record SemVer(
    long Major,
    long Minor,
    long Patch,
    IReadOnlyList<string> Prerelease,
    IReadOnlyList<string> Build);
