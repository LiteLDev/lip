using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod.Resolution;
using Lip.Sdk.PackageFile;

namespace Lip.Sdk.Mcmod;

/// What an operation with role variants failed of (protocol/lip-workspace.7.scd, "Role variants"), so
/// that an application can choose the identity to request.
internal enum RoleVariantFailure {
  /// A request for a role variant ("X#client", "X#client_&lt;y&gt;") whose every release looked at
  /// is read from a lip.toml without that variant: the release keeps the client build in "X"
  /// ("X#&lt;y&gt;"), which an application requests instead. Not when that role variant is
  /// installed and not read from a tooth.json, which a request of "X" does not replace: that
  /// failure is a LipException whose message says to uninstall it and install "X".
  ClientVariantNotInPackageFile,

  /// A request for a role variant whose every release looked at is read from a tooth.json
  /// without that label.
  ClientVariantNotInToothJson,

  /// A request "X" ("X#&lt;y&gt;") over an installed "X" read from a lip.toml, whose candidate is
  /// read from a tooth.json that keeps its client build in "X#client" ("X#client_&lt;y&gt;"),
  /// which an application requests instead.
  ClientBuildInRoleVariant,
}

/// A failure of an operation with role variants (EngineOptions.LegacyRoleVariants) that an
/// application can act on (RoleVariantFailure). Two builds of one package that block each other
/// are told by DependencyResolutionException.RoleBuildClash instead.
internal class RoleVariantException : LipException {
  internal RoleVariantException(
      string code, RoleVariantFailure failure, string message, Exception? inner = null)
      : base(code, message, inner) {
    Failure = failure;
  }

  public RoleVariantFailure Failure { get; }
}

/// Role variants of the workspaces of the client (protocol/lip-workspace.7.scd, "Role variants";
/// RoleVariants), which apply with EngineOptions.LegacyRoleVariants in a workspace of the client
/// only (RoleVariantsOn): the origin of the installed packages (rule 4), and the packages that a
/// request replaces in place (rule 3).
internal partial class McmodService {
  /// The packages whose origin could not be read, of which a warning told once.
  private readonly HashSet<string> _unreadOrigins = new(StringComparer.Ordinal);

  /// The origin of each installed package but the game (rule 4): the one its manifest records, or
  /// tells by its shape; otherwise read from its archive when first needed, and now for a role
  /// variant and a package that depends on one, whose dependencies are read by it (rule 1).
  private async Task<Dictionary<string, LazyOrigin>> ReadOrigins(
      LockFile lockFile, LipEnvironment environment) {
    Dictionary<string, LazyOrigin> origins = new(StringComparer.Ordinal);
    foreach (LockedPackage package in lockFile.Packages) {
      if (VirtualGame.Is(package.Id)) {
        continue;
      }

      PackageOrigin known = RoleVariants.Known(package.Manifest, environment);
      LazyOrigin origin = known != PackageOrigin.Unknown
          ? LazyOrigin.Of(known)
          : new LazyOrigin(() => ReadOrigin(package), readsArchive: true);
      if (known == PackageOrigin.Unknown && (RoleVariants.IsRole(package.Variant)
          || RoleVariants.DependsOnRole(package.Manifest))) {
        await origin.Get();
      }

      origins[Fold(package.Identity)] = origin;
    }

    return origins;
  }

  /// The origin of an installed package read from its archive: that of the commit the state file
  /// records, or of its source; Unreadable, with a warning, when it cannot be read or is not the
  /// package. A package of CurseForge and a content package are defined by lip, as package files.
  private async Task<PackageOrigin> ReadOrigin(LockedPackage package) {
    try {
      Ref source = ParseRecordedSource(package);
      if ((source.Kind == RefKind.Spec && _sourceProvider is not null
          && _sourceProvider.HandlesLocation(source.Target))
          || InternalPackages.IsContent(package.Id)) {
        return PackageOrigin.PackageFile;
      }

      if (source.Kind != RefKind.Spec || package.Commit is not null) {
        ArchiveHandle archive = source.Kind == RefKind.Spec
            ? await _archiveProvider.OpenCommit(source.Target, package.Commit!)
            : await _archiveProvider.Open(source.WithVariant(""));
        PackageDocument document = await _archiveReader.Read(archive);
        if (PackageNames.AreEqual(document.Id, package.Id)) {
          RunTrace.Write("workspace", $"{package.Identity} was read from"
              + $" {RoleVariants.FileName(document.IsLegacy)}, as its archive tells");
          return document.IsLegacy ? PackageOrigin.ToothJson : PackageOrigin.PackageFile;
        }

        if (_unreadOrigins.Add(Fold(package.Identity))) {
          await _ui.PrintWarning(
              $"Cannot tell whether the installed package"
              + $" '{InternalPackages.Display(package.Identity)}' {package.Version} was read from a"
              + $" tooth.json: its source now holds the package {document.Id}, not"
              + $" {package.Id}. lip takes it as it is written.");
        }

        return PackageOrigin.Unreadable;
      }
    }
    catch (Exception ex) when (ex is ArchiveUnavailableException or LockFormatException
        or PackageFormatException or FormatException or IOException) {
      RunTrace.Write("workspace", $"Cannot read the archive of {package.Identity}: {ex.Message}");
    }

    if (_unreadOrigins.Add(Fold(package.Identity))) {
      await _ui.PrintWarning(
          $"Cannot tell whether the installed package '{InternalPackages.Display(package.Identity)}'"
          + $" {package.Version} was read from a tooth.json: its archive cannot be read. lip takes"
          + " it as it is written.");
    }

    return PackageOrigin.Unreadable;
  }

  /// Whether a candidate installed is recorded as read from a tooth.json (true) or a lip.toml
  /// (false); null for an installed package whose origin is not known.
  private static bool? ReadFrom(Candidate candidate) =>
      candidate.Origin is LazyOrigin origin
          ? origin.Known switch {
            PackageOrigin.ToothJson => true,
            PackageOrigin.PackageFile => false,
            _ => null,
          }
          : candidate.FromToothJson;

  /// An entry of the state file that the operation writes, with the origin that it read of the
  /// archive of the package when the manifest records none (protocol/state.json.5.scd, "The origin of
  /// a package file").
  private static LockedPackage WithReadOrigin(Workspace workspace, LockedPackage package) =>
      workspace.Origins?.GetValueOrDefault(Fold(package.Identity)) is { ReadsArchive: true, Known: PackageOrigin.ToothJson or PackageOrigin.PackageFile } origin
      && RoleVariants.Recorded(package.Manifest) == PackageOrigin.Unknown
          ? package with {
            Manifest = RoleVariants.Marked(
                package.Manifest, origin.Known == PackageOrigin.ToothJson),
          }
          : package;

  /// The origin of an installed package (rule 4), Unreadable for one without.
  private static async Task<PackageOrigin> OriginOf(Workspace workspace, LockedPackage package) =>
      workspace.Origins?.GetValueOrDefault(Fold(package.Identity)) is LazyOrigin origin
          ? await origin.Get()
          : PackageOrigin.Unreadable;

  /// Rule 3 of "Role variants": the identities of the installed packages that requested
  /// candidates replace in place, for a candidate whose identity is not installed. A lip.toml "X"
  /// ("X#&lt;y&gt;") replaces an installed "X#client" ("X#client_&lt;y&gt;") read from a
  /// tooth.json; a tooth.json "X#client" replaces an installed "X" read from a lip.toml.
  private static async Task<List<string>> RoleRecordsReplacedBy(
      Workspace workspace, IEnumerable<Candidate> candidates) {
    List<string> replaced = [];
    if (!workspace.RoleVariants) {
      return replaced;
    }

    foreach (Candidate candidate in candidates) {
      if (VirtualGame.Is(candidate.Source) || workspace.Lock.Packages.Any(
          p => SameIdentity(p.Identity, candidate.Package.Identity))) {
        continue;
      }

      string variant = candidate.Package.Variant;
      (string other, PackageOrigin wanted) = (candidate.FromToothJson,
          RoleVariants.IsRole(variant)) switch {
            (false, false) => (RoleVariants.RoleOf(variant), PackageOrigin.ToothJson),
            (true, true) => (RoleVariants.Canonical(variant), PackageOrigin.PackageFile),
            _ => ("", PackageOrigin.Unknown),
          };
      if (wanted == PackageOrigin.Unknown || (other != "" && !Ref.IsValidVariant(other))) {
        continue;
      }

      string identity = Package.GetIdentity(candidate.Package.Id, other);
      if (workspace.Lock.Packages.FirstOrDefault(p => SameIdentity(p.Identity, identity))
          is { } installed
          && await OriginOf(workspace, installed) == wanted
          && !replaced.Any(r => SameIdentity(r, installed.Identity))) {
        RunTrace.Write("workspace", $"{candidate.Package.Identity}, read from"
            + $" {RoleVariants.FileName(candidate.FromToothJson)}, replaces the installed"
            + $" {installed.Identity} in place");
        replaced.Add(installed.Identity);
      }
    }

    return replaced;
  }

  /// The requests, each that replaces an installed package in place (RoleRecordsReplacedBy) of
  /// its candidate only, so that the package it replaces is replaced by that release.
  private static async Task<List<PackageRequest>> PinnedToReplacing(
      Workspace workspace, IReadOnlyList<PackageRequest> requests, IReadOnlyList<Candidate> candidates) {
    List<PackageRequest> pinned = [];
    for (int i = 0; i < requests.Count; i++) {
      pinned.Add((await RoleRecordsReplacedBy(workspace, [candidates[i]])).Count > 0
          ? requests[i] with { Range = new ExactVersionConstraint(candidates[i].Package.Version) }
          : requests[i]);
    }

    return pinned;
  }

  /// Fails a request "X" whose candidate, read from a tooth.json, has the identity of an
  /// installed "X" read from a lip.toml, while the release keeps its client build in
  /// "X#client": it would install the "X" of the release, usually its build for the server.
  private static async Task CheckClientBuild(
      Workspace workspace, string argument, Candidate candidate) {
    if (!workspace.RoleVariants || !candidate.FromToothJson
        || RoleVariants.IsRole(candidate.Package.Variant)) {
      return;
    }

    string role = RoleVariants.RoleOf(candidate.Package.Variant);
    if (!Ref.IsValidVariant(role)
        || workspace.Lock.Packages.FirstOrDefault(
            p => SameIdentity(p.Identity, candidate.Package.Identity)) is not { } installed
        || await OriginOf(workspace, installed) != PackageOrigin.PackageFile) {
      return;
    }

    PackageFileDocument document;
    try {
      document = PackageFileParser.Parse(candidate.Package.Manifest);
    }
    catch (PackageFormatException) {
      return;
    }

    if (document.SelectEntry(role, workspace.Environment) is null) {
      return;
    }

    string wanted = Package.GetIdentity(candidate.Package.Id, role);
    throw new RoleVariantException(
        ErrorCodes.PkgClientBuildInRole,
        RoleVariantFailure.ClientBuildInRoleVariant,
        $"Cannot use '{argument}': {candidate.Package.Identity} {candidate.Package.Version} is"
        + $" read from a tooth.json, which keeps its client build in '{wanted}', while the"
        + $" installed '{installed.Identity}' is read from a lip.toml. Request '{wanted}'"
        + " instead.");
  }

  /// For a request of a role variant without candidates, what it failed of, when every release
  /// looked at has no variant of that name and is read from one kind of file; with a note when
  /// the installed role variant is not read from a tooth.json, which no request replaces.
  private static async Task<(RoleVariantFailure? Failure, string Note)> MissingRole(
      Workspace workspace, PackageRequest request, IReadOnlyList<ResolveDiagnostic> diagnostics) {
    if (!workspace.RoleVariants || !RoleVariants.IsRole(request.Ref.Variant)
        || diagnostics.Count == 0) {
      return (null, "");
    }

    RoleVariantFailure failure;
    if (diagnostics.All(d => d.MissingRole == PackageOrigin.PackageFile)) {
      failure = RoleVariantFailure.ClientVariantNotInPackageFile;
    } else if (diagnostics.All(d => d.MissingRole == PackageOrigin.ToothJson)) {
      return (RoleVariantFailure.ClientVariantNotInToothJson, "");
    } else {
      return (null, "");
    }

    string identity = Package.GetIdentity(request.Ref.Target, request.Ref.Variant);
    if (workspace.Lock.Packages.FirstOrDefault(p => SameIdentity(p.Identity, identity))
        is not { } installed) {
      return (failure, "");
    }

    string why = await OriginOf(workspace, installed) switch {
      PackageOrigin.ToothJson => "",
      PackageOrigin.PackageFile => "is read from a lip.toml",
      _ => "cannot be told to be read from a tooth.json (its archive cannot be read)",
    };
    if (why == "") {
      return (failure, "");
    }

    string canonical = Package.GetIdentity(
        request.Ref.Target, RoleVariants.Canonical(request.Ref.Variant));
    return (null, $"\nThe installed '{installed.Identity}' {why}, so lip does not replace it with"
        + $" '{canonical}'. To move to that release, uninstall '{installed.Identity}' and install"
        + $" '{canonical}'.");
  }
}
