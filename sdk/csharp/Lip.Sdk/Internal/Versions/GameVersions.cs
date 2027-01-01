using System.Globalization;

namespace Lip.Sdk.Internal.Versions;

/// The versions a build of the game is (protocol/lip-package.7.scd, "Game versions"): its release
/// a.b.c, and its patch a.b.c-patch.d, null for a build without one.
internal sealed record GameVersionNames(string Release, string? Patch);

/// Game versions, one rule for the server and the client (protocol/lip-package.7.scd, "Game
/// versions"; protocol/lip-catalog.7.scd, "Compatibility of the client").
internal static class GameVersions {
  /// The versions of a build of the game: three or four decimal numbers separated by ".",
  /// optionally after "v" or "V", as given (white space is not trimmed), leading zeros dropped.
  /// a.b.c.d is the release a.b.c and the patch a.b.c-patch.d; a.b.c is the release alone. When
  /// the third number c is 1000 or more it packs the patch: c is c/100 and d is c%100, whatever
  /// the fourth number is. Null when build is none of these forms.
  public static GameVersionNames? ParseGame(string build) {
    ArgumentNullException.ThrowIfNull(build);
    string s = build.Length > 0 && build[0] is 'v' or 'V' ? build[1..] : build;
    string[] parts = s.Split('.');
    if (parts.Length is < 3 or > 4) {
      return null;
    }

    ulong[] numbers = new ulong[parts.Length];
    for (int i = 0; i < parts.Length; i++) {
      if (parts[i].Length == 0 || !parts[i].All(char.IsAsciiDigit)
          || !ulong.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture,
              out numbers[i])) {
        return null;
      }
    }

    ulong c = numbers[2];
    ulong? hotfix = null;
    if (c >= 1000) {
      (c, hotfix) = (c / 100, c % 100);
    } else if (numbers.Length == 4) {
      hotfix = numbers[3];
    }

    string release = string.Create(
        CultureInfo.InvariantCulture, $"{numbers[0]}.{numbers[1]}.{c}");
    return new GameVersionNames(
        release,
        hotfix is { } d ? string.Create(CultureInfo.InvariantCulture, $"{release}-patch.{d}") : null);
  }

  /// Whether a string is a build of the game (ParseGame).
  public static bool IsGame(string build) => ParseGame(build) is not null;

  /// Whether two builds of the game are equal: as many numbers, each equal as a number, a
  /// leading "v" or "V" left out. "1.21.132.1" equals "1.21.132.01" and not "1.21.132". A string
  /// that is not a build equals nothing.
  public static bool GamesEqual(string a, string b) {
    if (!IsGame(a) || !IsGame(b)) {
      return false;
    }

    string[] sa = a.TrimStart('v', 'V').Split('.');
    string[] sb = b.TrimStart('v', 'V').Split('.');
    return sa.Length == sb.Length
        && sa.Zip(sb).All(pair => ulong.Parse(pair.First, CultureInfo.InvariantCulture)
            == ulong.Parse(pair.Second, CultureInfo.InvariantCulture));
  }

  /// Whether a build of the game satisfies the range of a dependency on the game: its release
  /// does, or, for a range that contains "-patch", its patch does; the patch is compared with no
  /// other range. A string that is not a build, or a range lip rejects, satisfies nothing.
  public static bool Satisfies(string build, string range) {
    if (ParseGame(build) is not { } names) {
      return false;
    }

    return VersionOrder.InRange(names.Release, range)
        || (names.Patch is { } patch && range.Contains("-patch", StringComparison.Ordinal)
            && VersionOrder.InRange(patch, range));
  }

  /// Whether a build of the game satisfies one of ranges.
  public static bool SatisfiesAny(string build, IEnumerable<string> ranges) =>
      build.Trim().Length > 0 && ranges.Any(range => Satisfies(build, range));

  /// Whether a build of the game satisfies every one of ranges, as setting up an instance
  /// requires (protocol/lip-catalog.7.scd, "Setting up an instance").
  public static bool SatisfiesAll(string build, IEnumerable<string> ranges) =>
      build.Trim().Length > 0 && ranges.All(range => Satisfies(build, range));

  /// Whether the games (a.b.c) of the catalogue list a build, compared by its release: a.b.c of
  /// a.b.c.d, or a.b.(c/100) when c is 1000 or more. A build of none of the forms of ParseGame
  /// is compared by its first three numbers.
  public static bool GamesInclude(IEnumerable<string> games, string build) {
    string release = ParseGame(build)?.Release ?? FirstThree(build);
    return release.Length > 0
        && games.Any(game => VersionOrder.VersionEqual(FirstThree(game), release));
  }

  /// The first three dotted parts of a version, without a "-" and what follows it.
  private static string FirstThree(string version) {
    string s = version.Trim();
    int dash = s.IndexOf('-');
    if (dash >= 0) {
      s = s[..dash];
    }

    return string.Join('.', s.Split('.').Take(3));
  }
}
