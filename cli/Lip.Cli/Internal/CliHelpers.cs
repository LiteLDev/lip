using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using Lip.Sdk;
using Lip.Sdk.Ids;
using Lip.Sdk.Versions;
using Semver;

namespace Lip.Cli.Internal;

/// Pure CLI helpers over public Lip.Sdk.Ids and Lip.Sdk.Versions for Catalog, Modpack, and
/// PackageEditing.
internal static class CliPackageNames {
  public static string Fold(string id) => Ids.PackageKey(id);

  public static bool AreEqual(string? a, string? b) =>
      a is not null && b is not null && string.Equals(Ids.PackageKey(a), Ids.PackageKey(b), StringComparison.Ordinal);
}

internal static class CliDepKinds {
  public const string Modpack = "@modpack";
  public const string Library = "@library";
  public const string FakeRange = "*";
  public const string VirtualGameId = "github.com/LiteLDev/minecraft";
  public const string LegacyBdsId = "github.com/LiteLDev/bds";
  public const string LoaderId = "github.com/LiteLDev/LeviLamina";

  private static readonly string[] s_transitionalLibraries = [
    "github.com/LiteLDev/LeviLamina",
    "github.com/LiteLDev/CrashLogger",
    "github.com/LiteLDev/bedrock-runtime-data",
    "github.com/LiteLDev/PeEditor",
    "github.com/LiteLDev/PreLoader",
  ];

  public static bool IsFake(string key) => key.StartsWith('@');

  public static bool IsGameId(string? id) =>
      id is not null
      && (CliPackageNames.AreEqual(id, VirtualGameId) || CliPackageNames.AreEqual(id, LegacyBdsId));

  public static bool IsGameKey(string key) {
    if (string.IsNullOrWhiteSpace(key) || key.StartsWith('@')) {
      return false;
    }

    string expanded = ExpandShorthand(key.Trim());
    return IsGameId(expanded.Split('#')[0]);
  }

  public static string ExpandShorthand(string key) {
    if (key.StartsWith('@')) {
      return key;
    }

    int hash = key.IndexOf('#');
    string loc = hash < 0 ? key : key[..hash];
    return loc.Contains('/') ? key : $"github.com/LiteLDev/{key}";
  }

  public static bool HasLibrary(string id, IEnumerable<string> depKeys) =>
      depKeys.Contains(Library, StringComparer.Ordinal)
      || s_transitionalLibraries.Any(l => CliPackageNames.AreEqual(l, id));

  public static DependencyKey? TryClassify(string key, string value = "*") {
    try {
      return Ids.ClassifyDependency(key, value);
    }
    catch (LipException) {
      return null;
    }
  }
}

internal static class CliGameVersions {
  public static bool IsGame(string build) => Versions.ParseGame(build) is not null;

  public static bool GamesEqual(string a, string b) => Versions.GamesEqual(a, b);

  public static GameVersion? ParseGame(string build) => Versions.ParseGame(build);

  public static bool Satisfies(string build, string range) =>
      Versions.ParseGame(build) is { } game && Versions.GameSatisfies(game, range);

  public static bool SatisfiesAny(string build, IEnumerable<string> ranges) =>
      Versions.ParseGame(build) is { } game && ranges.Any(r => Versions.GameSatisfies(game, r));

  public static bool SatisfiesAll(string build, IEnumerable<string> ranges) =>
      Versions.ParseGame(build) is { } game && ranges.All(r => Versions.GameSatisfies(game, r));

  public static bool GamesInclude(IEnumerable<string> games, string build) {
    if (Versions.ParseGame(build) is not { } parsed) {
      return false;
    }

    string release = parsed.Release;
    return games.Any(g => string.Equals(g.Trim(), release, StringComparison.Ordinal)
        || GamesEqual(g, build));
  }
}

internal static partial class VersionOrder {
  public static string NormalizeSemverInput(string s) {
    string t = s.Trim();
    return t.Length > 0 && t[0] is 'v' or 'V' ? t[1..] : t;
  }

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

  public static bool IsSemver(string version) => Parse(version) is not null;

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

  public static bool InRange(string version, string range) =>
      Versions.Satisfies(NormalizeSemverInput(version), range);

  public static bool Compatible(string version, IEnumerable<string> ranges) =>
      version.Trim().Length > 0 && ranges.Any(range => InRange(version.Trim(), range));

  public static bool CompatibleWithAny(
      IReadOnlyCollection<string> ranges, IEnumerable<string> versions) =>
      versions.Any(version => Compatible(version, ranges));

  public static bool IsStable(string version) => !version.Trim().Contains('-');

  public static bool VersionEqual(string a, string b) {
    string[] sa = a.Trim().Split('.');
    string[] sb = b.Trim().Split('.');
    return sa.Length == sb.Length && sa.Zip(sb).All(p => PartEqual(p.First, p.Second));
  }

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

  private static BigInteger Number(string s) => BigInteger.Parse(s, CultureInfo.InvariantCulture);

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

  private sealed record Semantic(
      BigInteger Major,
      BigInteger Minor,
      BigInteger Patch,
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
