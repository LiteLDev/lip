using Semver;

namespace Lip.Sdk.Internal.Versions;

/// A version constraint used during resolution. Null wherever one is accepted means "any".
internal interface IVersionConstraint {
  public bool IsSatisfiedBy(SemVersion version);
}

/// A range (protocol/lip-package.7.scd, "Terms"): a string that SemVersionRange.Parse of Semver 3.0.0
/// accepts with its default options, with the matching semantics of that range.
internal class VersionRange : IVersionConstraint {
  private VersionRange(string text, SemVersionRange range) {
    Text = text;
    Range = range;
  }

  /// The range exactly as written.
  public string Text { get; }

  public SemVersionRange Range { get; }

  public override string ToString() => Text;

  /// Throws FormatException when the text is not a range.
  public static VersionRange Parse(string s) {
    ArgumentNullException.ThrowIfNull(s);
    try {
      return new VersionRange(s, SemVersionRange.Parse(s));
    }
    catch (Exception ex) when (ex is FormatException or OverflowException) {
      // Semver's own message, which says what is wrong at which position, is the inner one.
      throw new FormatException($"The version range '{s}' is not valid. {Syntax}", ex);
    }
  }

  /// How a range is written, for messages.
  public const string Syntax = "A version range is written like 1.2.3, ~1.2.0,"
      + " ^1.2.0, >=1.2.0 <2.0.0, 1.* or *, with SemVer versions without a leading 'v', and"
      + " alternatives separated by ||.";

  public static bool TryParse(string s, out VersionRange? range) {
    try {
      range = Parse(s);
      return true;
    }
    catch (FormatException) {
      range = null;
      return false;
    }
  }

  public bool IsSatisfiedBy(SemVersion version) => Range.Contains(version);
}

/// Accepts exactly one version, compared by SemVer precedence (build metadata is ignored). Used
/// to look up one version of a repository.
internal sealed record ExactVersionConstraint(SemVersion Version) : IVersionConstraint {
  public bool IsSatisfiedBy(SemVersion version) =>
      SemVersion.PrecedenceComparer.Compare(Version, version) == 0;

  public override string ToString() => $"={Version}";
}

/// Accepts the versions that every one of constraints accepts.
internal sealed class AllVersionConstraints : IVersionConstraint {
  private readonly IReadOnlyList<IVersionConstraint> _constraints;

  private AllVersionConstraints(IReadOnlyList<IVersionConstraint> constraints) =>
      _constraints = constraints;

  /// The constraint that accepts what all of constraints accept: null, which accepts every
  /// version, for none, and the constraint itself for one.
  public static IVersionConstraint? Of(IEnumerable<IVersionConstraint> constraints) {
    List<IVersionConstraint> all = [.. constraints];
    return all.Count switch {
      0 => null,
      1 => all[0],
      _ => new AllVersionConstraints(all),
    };
  }

  public bool IsSatisfiedBy(SemVersion version) =>
      _constraints.All(c => c.IsSatisfiedBy(version));

  public override string ToString() => string.Join(" and ", _constraints);
}
