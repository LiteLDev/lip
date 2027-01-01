using System.Globalization;
using System.Text.RegularExpressions;
using Semver;

namespace Lip.Sdk.Internal.Versions;

/// Comparing and matching package versions as the clients of the catalogue do
/// (protocol/lip-catalog.7.scd, "Installing from the catalogue"): SemVer precedence where both are
/// SemVer versions, a dotted compare of numbers otherwise; prereleases are versions with a "-".
internal static partial class VersionOrder {
  /// s without white space at either end and without a leading "v" or "V".
  public static string NormalizeSemverInput(string s) {
    string t = s.Trim();
    return t.Length > 0 && t[0] is 'v' or 'V' ? t[1..] : t;
  }

  /// Orders package versions: valid SemVer versions (a leading "v" allowed) above anything
  /// else, by precedence, numeric prerelease identifiers compared as numbers; others by text,
  /// ignoring case first.
  public static int CompareSemverLike(string a, string b) {
    Semantic? pa = Parse(a);
    Semantic? pb = Parse(b);
    return (pa, pb) switch {
      ( { } x, { } y) => x.CompareTo(y),
      ( { }, null) => 1,
      (null, { }) => -1,
      _ => LocaleCompare(NormalizeSemverInput(a), NormalizeSemverInput(b)),
    };
  }

  /// Whether a version is a SemVer version as CompareSemverLike reads one: MAJOR.MINOR.PATCH
  /// with an optional prerelease, a leading "v" allowed, no build metadata.
  public static bool IsSemver(string version) => Parse(version) is not null;

  /// A dotted compare: missing parts count as 0, numeric parts compare as numbers, others as
  /// text.
  public static int CompareVersions(string a, string b) {
    string[] sa = a.Split('.');
    string[] sb = b.Split('.');
    for (int i = 0; i < Math.Max(sa.Length, sb.Length); i++) {
      string x = i < sa.Length ? sa[i] : "0";
      string y = i < sb.Length ? sb[i] : "0";
      if (IsNumber(x) && IsNumber(y)) {
        int c = Number(x).CompareTo(Number(y));
        if (c != 0) {
          return c;
        }

        continue;
      }

      if (x != y) {
        return LocaleCompare(x, y);
      }
    }

    return 0;
  }

  /// Whether version, a SemVer version (a leading "v" allowed), satisfies the range, read as lip
  /// reads the range of a dependency (VersionRange). A version or a range that does not parse
  /// satisfies nothing.
  public static bool InRange(string version, string range) =>
      SemVersion.TryParse(NormalizeSemverInput(version), SemVersionStyles.Strict,
          out SemVersion? v)
      && VersionRange.TryParse(range, out VersionRange? r)
      && r!.IsSatisfiedBy(v);

  /// Whether version satisfies one of ranges; false for none.
  public static bool Compatible(string version, IEnumerable<string> ranges) =>
      version.Trim().Length > 0 && ranges.Any(range => InRange(version.Trim(), range));

  /// Whether one of versions satisfies one of ranges.
  public static bool CompatibleWithAny(
      IReadOnlyCollection<string> ranges, IEnumerable<string> versions) =>
      versions.Any(version => Compatible(version, ranges));

  /// Whether a package version is a release: it has no "-".
  public static bool IsStable(string version) => !version.Trim().Contains('-');

  /// Whether a version of LeviLamina is a prerelease: a SemVer prerelease, or "rc" anywhere.
  public static bool IsPrerelease(string version) =>
      Parse(version) is { Pre.Length: > 0 } || IsReleaseCandidate(version);

  /// Whether a version of LeviLamina is a release candidate: "rc" anywhere, in any case.
  public static bool IsReleaseCandidate(string version) =>
      version.Contains("rc", StringComparison.OrdinalIgnoreCase);

  /// Whether two dotted versions are the same build, part by part, numbers as numbers:
  /// "1.21.50.7" equals "1.21.50.07".
  public static bool VersionEqual(string a, string b) {
    string[] sa = a.Trim().Split('.');
    string[] sb = b.Trim().Split('.');
    return sa.Length == sb.Length && sa.Zip(sb).All(p => PartEqual(p.First, p.Second));
  }

  /// Whether prefix names version on dotted part boundaries: "1.21.50" names "1.21.50.07",
  /// "1.21.5" does not, and a version names itself.
  public static bool HasVersionPrefix(string version, string prefix) {
    string[] sv = version.Trim().Split('.');
    string[] sp = prefix.Trim().Split('.');
    return prefix.Trim().Length > 0 && sp.Length <= sv.Length
        && sp.Zip(sv).All(p => PartEqual(p.First, p.Second));
  }

  private static bool PartEqual(string a, string b) =>
      int.TryParse(a, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int x)
      && int.TryParse(b, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int y)
          ? x == y
          : string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

  private static bool IsNumber(string s) => s.Length > 0 && s.All(char.IsAsciiDigit);

  private static System.Numerics.BigInteger Number(string s) =>
      System.Numerics.BigInteger.Parse(s, CultureInfo.InvariantCulture);

  /// Text compared as JavaScript's localeCompare compares ASCII identifiers: ignoring case
  /// first, then lower case before upper case.
  private static int LocaleCompare(string a, string b) {
    int c = string.CompareOrdinal(a.ToLowerInvariant(), b.ToLowerInvariant());
    return c != 0 ? Math.Sign(c) : Math.Sign(string.CompareOrdinal(b, a));
  }

  private static Semantic? Parse(string s) {
    Match m = SemverPattern().Match(NormalizeSemverInput(s));
    return m.Success
        ? new Semantic(
            Number(m.Groups[1].Value), Number(m.Groups[2].Value), Number(m.Groups[3].Value),
            m.Groups[4].Success ? m.Groups[4].Value.Split('.') : [])
        : null;
  }

  /// MAJOR.MINOR.PATCH[-PRE], leading zeros allowed.
  private sealed record Semantic(
      System.Numerics.BigInteger Major,
      System.Numerics.BigInteger Minor,
      System.Numerics.BigInteger Patch,
      string[] Pre) : IComparable<Semantic> {
    public int CompareTo(Semantic? other) {
      if (other is null) {
        return 1;
      }

      int c = Major.CompareTo(other.Major);
      c = c != 0 ? c : Minor.CompareTo(other.Minor);
      c = c != 0 ? c : Patch.CompareTo(other.Patch);
      if (c != 0) {
        return Math.Sign(c);
      }

      if (Pre.Length == 0 || other.Pre.Length == 0) {
        return other.Pre.Length.CompareTo(Pre.Length) switch {
          0 => 0,
          _ when Pre.Length == 0 => 1,
          _ => -1,
        };
      }

      for (int i = 0; ; i++) {
        if (i >= Pre.Length || i >= other.Pre.Length) {
          return Pre.Length.CompareTo(other.Pre.Length);
        }

        string x = Pre[i];
        string y = other.Pre[i];
        (bool nx, bool ny) = (IsNumber(x), IsNumber(y));
        int d = (nx, ny) switch {
          (true, true) => Number(x).CompareTo(Number(y)),
          (true, false) => -1,
          (false, true) => 1,
          _ => Math.Sign(string.CompareOrdinal(x, y)),
        };
        if (d != 0) {
          return Math.Sign(d);
        }
      }
    }
  }

  [GeneratedRegex(@"^([0-9]+)\.([0-9]+)\.([0-9]+)(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?\z")]
  private static partial Regex SemverPattern();
}
