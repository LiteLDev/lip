using Semver;

namespace Lip.Sdk.Internal.Mcmod.Resolution;

/// How a search satisfies dependencies from installed packages without reading their sources.
internal enum LocalSatisfaction {
  /// Never: every dependency is resolved from its source.
  None,

  /// By an installed package of the same remote repository (protocol/lip-workspace.7.scd, "Valid
  /// states", "Installed packages").
  Installed,

  /// In an uninstall (protocol/lip-workspace.7.scd, "Operations"): by the installed package of the
  /// identity of the dependency, whatever its source. Game dependencies are left alone
  /// (protocol/lip-workspace.7.scd, "The game").
  Uninstall,
}

/// The game that an operation chooses (a setup or a game request): an installed package
/// satisfies a dependency locally only when this game satisfies its game dependencies
/// (protocol/lip-workspace.7.scd, "Valid states", "Installed packages").
internal sealed class ChosenGame(SemVersion version, string buildHint, McmodSide side) {
  private readonly string _buildHint = VirtualGame.GameBuildHint(buildHint, side);

  public bool Fits(Candidate candidate) {
    foreach (PackageDependency dependency in candidate.Package.Entry.Dependencies) {
      if (VirtualGame.Is(dependency.Source)
          && (!VirtualGame.Satisfies(dependency.Range, version)
              || VirtualGame.GameBuildHint(VirtualGame.BuildHint(dependency.Source), side)
                  != _buildHint)) {
        return false;
      }
    }

    return true;
  }
}

/// Which installed package satisfies a dependency locally.
internal static class LocalDependencies {
  /// Whether a dependency can be satisfied locally at all.
  public static bool Applies(LocalSatisfaction mode, Ref dependency) =>
      mode != LocalSatisfaction.None
      && dependency is { Kind: RefKind.Spec, GitRef: null }
      && !VirtualGame.Is(dependency);

  /// The folded identity of the package of a dependency.
  public static string Identity(Ref dependency) =>
      PackageNames.Fold(Package.GetIdentity(dependency.Target, dependency.Variant));

  /// The folded identity of the package that a dependency on a role variant names among the
  /// releases read from a package file (rule 1 of "Role variants").
  public static string CanonicalIdentity(Ref dependency) => PackageNames.Fold(
      Package.GetIdentity(dependency.Target, RoleVariants.Canonical(dependency.Variant)));

  /// Whether an installed package of the identity of a dependency (or of its canonical one) can
  /// satisfy it. chosenGame: the game that the operation chooses, if it chooses one, which must
  /// satisfy the game dependencies of the package.
  public static bool Fits(
      LocalSatisfaction mode, Candidate candidate, Ref dependency, IVersionConstraint? range,
      ChosenGame? chosenGame = null) {
    if (!candidate.Installed || !(range?.IsSatisfiedBy(candidate.Package.Version) ?? true)
        || (chosenGame is not null && !chosenGame.Fits(candidate))) {
      return false;
    }

    if (mode == LocalSatisfaction.Uninstall || InternalPackages.IsContent(dependency)) {
      return true;
    }

    Ref source = candidate.RecordedSource ?? candidate.Source;
    return source.Kind == RefKind.Spec && PackageNames.AreEqual(source.Target, dependency.Target)
        && source.Variant == candidate.Package.Variant;
  }

  /// The origin of a candidate as far as it is known without reading its archive.
  public static PackageOrigin KnownOrigin(Candidate candidate) =>
      candidate.Origin is LazyOrigin origin
          ? origin.Known ?? PackageOrigin.Unknown
          : candidate.FromToothJson ? PackageOrigin.ToothJson : PackageOrigin.PackageFile;

  public static async ValueTask<PackageOrigin> Origin(Candidate candidate) =>
      candidate.Origin is LazyOrigin origin ? await origin.Get() : KnownOrigin(candidate);

  /// The installed package that satisfies a dependency of owner, or null. find gives the
  /// installed package of a folded identity that fits (Fits), or null. With role variants, an
  /// origin is read only when the choice depends on it (protocol/lip-workspace.7.scd, "Role
  /// variants", rule 4).
  public static async ValueTask<Candidate?> Find(
      LocalSatisfaction mode,
      bool roleVariants,
      Candidate owner,
      Ref dependency,
      IVersionConstraint? range,
      Func<string, Candidate?> find,
      ChosenGame? chosenGame = null) {
    if (!Applies(mode, dependency)) {
      return null;
    }

    Candidate? Fitting(string identity) =>
        find(identity) is { } candidate && Fits(mode, candidate, dependency, range, chosenGame)
            ? candidate
            : null;

    Candidate? named = Fitting(Identity(dependency));
    if (!roleVariants || !RoleVariants.IsRole(dependency.Variant)) {
      return named;
    }

    PackageOrigin from = KnownOrigin(owner);
    if (from is PackageOrigin.PackageFile or PackageOrigin.Unreadable) {
      return named;
    }

    Candidate? canonical = Fitting(CanonicalIdentity(dependency));
    if (named is null && canonical is null) {
      return null;
    }

    if (mode == LocalSatisfaction.Uninstall && (named is null || canonical is null)) {
      return named ?? canonical;
    }

    if (from == PackageOrigin.Unknown) {
      // A role variant that is not read from a package file satisfies either way.
      if (canonical is null
          && KnownOrigin(named!) is PackageOrigin.ToothJson or PackageOrigin.Unreadable) {
        return named;
      }

      if (await Origin(owner) != PackageOrigin.ToothJson) {
        return named;
      }
    }

    // The only package that fits is taken as the one that rule 1 names, unless its origin is
    // known to tell otherwise.
    if (named is null) {
      return KnownOrigin(canonical!) is PackageOrigin.PackageFile or PackageOrigin.Unknown
          ? canonical
          : null;
    }

    if (canonical is null) {
      return KnownOrigin(named) == PackageOrigin.PackageFile ? null : named;
    }

    bool namedFits = await Origin(named) != PackageOrigin.PackageFile;
    bool canonicalFits = await Origin(canonical) == PackageOrigin.PackageFile;
    if (namedFits && canonicalFits) {
      return SemVersion.PrecedenceComparer.Compare(
          canonical.Package.Version, named.Package.Version) > 0 ? canonical : named;
    }

    return namedFits ? named : canonicalFits ? canonical : null;
  }
}
