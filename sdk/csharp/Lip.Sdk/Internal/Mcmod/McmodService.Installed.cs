using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Mcmod.Install;
using Lip.Sdk.Internal.Mcmod.Resolution;
using Lip.Sdk.Internal.Storage;

namespace Lip.Sdk.Internal.Mcmod;

/// What an operation decides from the state file alone: the requests that installed packages
/// satisfy locally (protocol/lip-workspace.7.scd, "Valid states", "Installed packages") and the
/// packages that an uninstall keeps ("Operations").
internal partial class McmodService {
  /// The installed packages of a workspace by folded identity, each rebuilt once.
  private sealed class InstalledIndex {
    private readonly Dictionary<string, LockedPackage> _packages = new(StringComparer.Ordinal);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Candidate>
        _candidates = new(StringComparer.Ordinal);

    public InstalledIndex(IEnumerable<LockedPackage> packages) {
      foreach (LockedPackage package in packages) {
        _packages.TryAdd(Fold(package.Identity), package);
      }
    }

    public LockedPackage? Find(string identity) => _packages.GetValueOrDefault(Fold(identity));

    public Candidate? Rebuilt(string key) => _candidates.GetValueOrDefault(key);

    public Candidate Remember(string key, Candidate candidate) =>
        _candidates.GetOrAdd(key, candidate);
  }

  /// The installed package of an identity, rebuilt; null when there is none or it cannot be
  /// rebuilt, which is reported when the operation needs it.
  private Candidate? TryRebuilt(Workspace workspace, string identity) {
    if (workspace.Index.Find(identity) is not { } package || VirtualGame.Is(package.Id)) {
      return null;
    }

    try {
      return PinnedCandidate(workspace, package);
    }
    catch (LipException ex) when (ex.Code == ErrorCodes.PkgInvalidState) {
      return null;
    }
  }

  /// Whether an installed package may satisfy a dependency locally, for reading ahead.
  private bool MaySatisfyLocally(Workspace workspace, Ref dependency, IVersionConstraint? range) {
    bool Fitting(string identity) => TryRebuilt(workspace, identity) is { } candidate
        && LocalDependencies.Fits(
            workspace.Solver.Local, candidate, dependency, range, workspace.Solver.ChosenGame);

    return LocalDependencies.Applies(workspace.Solver.Local, dependency)
        && (Fitting(LocalDependencies.Identity(dependency))
            || (workspace.RoleVariants && RoleVariants.IsRole(dependency.Variant)
                && Fitting(LocalDependencies.CanonicalIdentity(dependency))));
  }

  /// The requests of an install, each that an installed dependency package satisfies locally
  /// with that package: one of its source with the ref of its version.
  private List<(string Argument, PackageRequest Request)> LocalInstallRequests(
      Workspace workspace, List<(string Argument, PackageRequest Request)> requests) => [
    .. requests.Select(r => (r.Argument, WithLocal(r.Request, LocalInstall(workspace, r.Request)))),
  ];

  /// The requests of an update, each that an installed package satisfies locally with that
  /// package: one of its recorded source that cannot give another package.
  private List<(string Argument, PackageRequest Request)> LocalUpdateRequests(
      Workspace workspace, List<(string Argument, PackageRequest Request)> requests) => [
    .. requests.Select(r => (r.Argument, WithLocal(r.Request, LocalUpdate(workspace, r.Request)))),
  ];

  private static PackageRequest WithLocal(PackageRequest request, Candidate? local) =>
      local is null ? request : request with { Local = local };

  private Candidate? LocalInstall(Workspace workspace, PackageRequest request) {
    if (workspace.Solver.Local != LocalSatisfaction.Installed
        || request.Ref is not { Kind: RefKind.Spec, GitRef: { Kind: GitRefKind.Version } wanted }
        || VirtualGame.Is(request.Ref) || InternalPackages.IsContent(request.Ref)
        || workspace.Index.Find(Package.GetIdentity(request.Ref.Target, request.Ref.Variant))
            is not { Explicit: false } package
        || package.Version != wanted.Name
        || TryRebuilt(workspace, package.Identity) is not { } installed
        || installed.Source is not { Kind: RefKind.Spec } source
        || !PackageNames.AreEqual(source.Target, request.Ref.Target)
        || source.Variant != request.Ref.Variant
        || (source.GitRef is not null && source.GitRef != wanted)
        || !(request.Range?.IsSatisfiedBy(installed.Package.Version) ?? true)) {
      return null;
    }

    return installed with { Source = request.Ref };
  }

  private Candidate? LocalUpdate(Workspace workspace, PackageRequest request) {
    if (workspace.Solver.Local != LocalSatisfaction.Installed) {
      return null;
    }

    Ref wanted = request.Ref;
    bool immutable = wanted.Kind switch {
      RefKind.File => _localContent.Holds(workspace.Root, wanted)
          && _fs.File.Exists(wanted.LocalPath),
      RefKind.Spec => wanted.GitRef is { Kind: GitRefKind.Rev },
      _ => false,
    };
    if (!immutable) {
      return null;
    }

    foreach (LockedPackage package in workspace.Lock.Packages) {
      if (Ref.TryParse(package.Ref, allowFile: true, out Ref? source, out _)
          && source.Kind == wanted.Kind && source.Variant == wanted.Variant
          && source.GitRef == wanted.GitRef
          && (wanted.Kind == RefKind.Spec
              ? PackageNames.AreEqual(source.Target, wanted.Target)
                  && string.Equals(
                      package.Commit, wanted.GitRef!.Name, StringComparison.OrdinalIgnoreCase)
              : source.Target == wanted.Target)) {
        return TryRebuilt(workspace, package.Identity) is { } installed
            && (request.Range?.IsSatisfiedBy(installed.Package.Version) ?? true)
            ? installed
            : null;
      }
    }

    return null;
  }

  /// The packages that an uninstall keeps, in their recorded order: the remaining explicitly
  /// installed ones and those they need by the dependencies that the state file records. Null
  /// when a dependency so reached has no installed package that satisfies it.
  private async Task<SetPlan?> KeptByUninstall(Workspace workspace, HashSet<string> explicitSet) {
    HashSet<string> kept = new(StringComparer.Ordinal);
    Stack<LockedPackage> pending = new();
    foreach (LockedPackage package in workspace.Lock.Packages) {
      string key = Fold(package.Identity);
      if ((explicitSet.Contains(key) || VirtualGame.Is(package.Id)) && kept.Add(key)) {
        pending.Push(package);
      }
    }

    while (pending.TryPop(out LockedPackage? package)) {
      if (VirtualGame.Is(package.Id)) {
        continue;
      }

      Candidate owner = PinnedCandidate(workspace, package);
      foreach (PackageDependency dependency in owner.Package.Entry.Dependencies) {
        if (VirtualGame.Is(dependency.Source)) {
          continue;
        }

        Candidate? needed = await LocalDependencies.Find(
            LocalSatisfaction.Uninstall, workspace.RoleVariants, owner, dependency.Source,
            dependency.Range,
            identity => workspace.Index.Find(identity) is { } found
                && !VirtualGame.Is(found.Id) ? PinnedCandidate(workspace, found) : null);
        if (needed is null) {
          RunTrace.Write("resolve", $"No installed package satisfies {dependency.Source}"
              + $" {dependency.Range}, which {package.Identity} needs: resolving the kept"
              + " packages");
          return null;
        }

        string key = Fold(needed.Package.Identity);
        if (kept.Add(key)) {
          pending.Push(workspace.Index.Find(key)!);
        }
      }
    }

    return new SetPlan(
        [
          .. workspace.Lock.Packages.Where(p => kept.Contains(Fold(p.Identity)))
              .Select(p => PinnedCandidate(workspace, p)),
        ],
        explicitSet,
        new Dictionary<string, string>(),
        new Dictionary<string, HashSet<string>>()) { AsRecorded = true };
  }

  /// What becomes of the overrides of files of owners that an operation uninstalls without
  /// replacing them (protocol/lip-workspace.7.scd, "Installing and uninstalling"): an override
  /// of such an owner that itself overrode that file of another owner becomes the override of
  /// that owner, through every such owner in between; otherwise it is dropped.
  private sealed class GoneOwners {
    private readonly HashSet<string> _gone;
    private readonly StringComparer _comparer;
    private readonly Dictionary<string, Dictionary<string, FileOverride>> _overrides =
        new(StringComparer.Ordinal);

    public GoneOwners(Workspace workspace, HashSet<string> gone) {
      _gone = gone;
      _comparer = WorkspacePaths.For(workspace.Environment).Comparer;
      if (gone.Count == 0) {
        return;
      }

      foreach (LockedPackage package in workspace.Lock.Packages) {
        if (package.Overrides is { Count: > 0 } overrides
            && Fold(package.Identity) is var key && gone.Contains(key)) {
          Dictionary<string, FileOverride> byPath = new(_comparer);
          foreach (FileOverride item in overrides) {
            byPath[McmodInstaller.NormalizeRelative(item.Path)] = item;
          }

          _overrides[key] = byPath;
        }
      }
    }

    /// The override that stands for one of a package once the gone owners are uninstalled, or
    /// null when none does.
    public FileOverride? Effective(FileOverride item) {
      FileOverride current = item;
      // More steps than there are gone owners means that the recorded overrides form a cycle.
      for (int steps = 0; _gone.Contains(Fold(current.Owner)); steps++) {
        if (steps >= _gone.Count
            || _overrides.GetValueOrDefault(Fold(current.Owner))
                ?.GetValueOrDefault(McmodInstaller.NormalizeRelative(item.Path))
                is not { } below) {
          return null;
        }

        current = below;
      }

      return ReferenceEquals(current, item) ? item : current with { Path = item.Path };
    }

    /// A kept package with the overrides that it has after the operation.
    public LockedPackage Kept(LockedPackage package) => Rewritten(package, Effective);

    /// A package that the operation uninstalls, with the overrides that it takes over, so that
    /// uninstalling it restores the files of the owners below. Where none is left, it keeps its
    /// own, and the gone owner below handles the file in turn.
    public LockedPackage Uninstalled(LockedPackage package) =>
        _overrides.Count == 0 ? package : Rewritten(package, o => Effective(o) ?? o);

    private LockedPackage Rewritten(LockedPackage package, Func<FileOverride, FileOverride?> map) {
      if (_gone.Count == 0 || package.Overrides is not { Count: > 0 } overrides
          || !overrides.Any(o => _gone.Contains(Fold(o.Owner)))) {
        return package;
      }

      List<FileOverride> left = [.. overrides.Select(map).OfType<FileOverride>()];
      return package with { Overrides = left.Count > 0 ? left : null };
    }
  }

  /// Whether the operation is a plan (Plan, PlanSetup), which obtains and validates no asset
  /// (protocol/lip-sdk.3.scd, "Planning").
  private bool PlanOnly => _planned.Value is not null;
}
