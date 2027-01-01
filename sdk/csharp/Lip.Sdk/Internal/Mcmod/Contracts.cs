using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Sources;
using Lip.Sdk.Internal.Storage;

namespace Lip.Sdk.Internal.Mcmod;

/// An asset of a candidate (protocol/lip-workspace.7.scd, "Installing and uninstalling" step 2),
/// opened on first use: the archive of the package for "self", otherwise embedded or downloaded.
internal sealed class AssetHandle {
  private readonly Func<Task<ISource>> _open;
  private readonly System.Threading.Lock _gate = new();
  private Task<ISource>? _task;
  private SharedWork<ISource>? _shared;

  private readonly bool _cancellable;

  private AssetHandle(
      AssetType type, Func<Task<ISource>> open, bool downloaded = false,
      bool cancellable = false) {
    _cancellable = cancellable;
    Type = type;
    Downloaded = downloaded;
    _open = open;
  }

  public AssetType Type { get; }

  /// Whether the asset is downloaded from its URLs, rather than read from the archive of the
  /// package.
  public bool Downloaded { get; }

  /// The archive of the package itself. A package read from a local package file has none
  /// (protocol/lip-workspace.7.scd, "Installing and uninstalling" step 2).
  public static AssetHandle Self(ArchiveHandle archive) =>
      new(AssetType.Self, () => archive.PackageFile is string file
          ? Task.FromException<ISource>(new ArchiveUnavailableException(
              $"The package is read from the package file {file} alone, so it has no files of"
              + " its own for a \"self\" asset. Install it from a ZIP file or a folder that"
              + " holds its files and its lip.toml instead."))
          : Task.FromResult(archive.Source));

  /// An embedded asset (protocol/lip.toml.5.scd, "Keys"): the file src of the archive of the
  /// package, read as a ZIP archive (protocol/lip-workspace.7.scd, "Installing and uninstalling"
  /// step 2). A package read from a local package file has no archive to read it from.
  public static AssetHandle Embedded(ArchiveHandle archive, EntryAsset asset) =>
      new(asset.Type, () => OpenEmbedded(archive, asset));

  private static async Task<ISource> OpenEmbedded(ArchiveHandle archive, EntryAsset asset) {
    string src = asset.Src!;
    string type = asset.Type.ToToml();
    if (archive.PackageFile is string file) {
      throw new ArchiveUnavailableException(
          $"The package is read from the package file {file} alone, so it has no file '{src}'"
          + $" for its asset of type \"{type}\". Install it from a ZIP file or a folder that"
          + " holds its files and its lip.toml instead.");
    }

    if (!archive.Source.Keys.Contains(src)) {
      throw new ArchiveUnavailableException(
          $"The package has no file '{src}' for its asset of type \"{type}\". This is a problem"
          + " of the package; report it to its author.");
    }

    Blob content;
    try {
      ISource source = archive.Source is DeferredSource deferred
          ? await deferred.Opened()
          : archive.Source;
      if (source is ZipSource outer && outer.StoredWindow(src) is { } window) {
        content = window;
      } else {
        await using Stream stream = await source.OpenRead(src);
        content = await BlobStore.CopyAsync(
            stream, stream.CanSeek ? stream.Length : null,
            cancellationToken: OperationScope.Token);
      }
    }
    catch (Exception ex) when (ex is IOException or InvalidDataException) {
      throw new ArchiveUnavailableException(
          $"Could not read the file '{src}' of the package for its asset of type \"{type}\".",
          ex);
    }

    using (Stream stream = ZipSource.OpenBlob(content)) {
      ZipValidator.Validate(stream, $"The file '{src}' of the package");
    }

    return new ZipSource(content, $"the file '{src}' of the package");
  }

  /// An asset downloaded from the first of its URLs that can be obtained.
  public static AssetHandle Download(IArchiveProvider provider, EntryAsset asset) =>
      new(asset.Type, () => provider.OpenAsset(asset.Urls), downloaded: true,
          cancellable: provider is ArchiveProvider { ReadsAhead: true });

  /// The files of the asset. Throws ArchiveUnavailableException when it cannot be obtained.
  public Task<ISource> Open() {
    lock (_gate) {
      if (!_cancellable || OperationScope.Current is null) {
        return _task ??= _open();
      }

      // A download started ahead is shared with whoever needs it, and goes on while one does.
      while (true) {
        _shared ??= new SharedWork<ISource>(_ => _open());
        if (_shared.TryJoin(OperationScope.Token) is { } joined) {
          return joined;
        }

        _shared = null;
      }
    }
  }
}

/// A candidate (protocol/lip-package.7.scd, "Resolution"): a package with its selected entry, the
/// archive it is in, the source it was resolved for, and the assets of its entry, in order.
internal record Candidate(
    Package Package,
    ArchiveHandle Archive,
    Ref Source,
    IReadOnlyList<AssetHandle> Assets) {
  /// Whether the package file of the package was read from a tooth.json
  /// (protocol/lip-compatibility.7.scd, "tooth.json"); for an installed package, as far as it is
  /// known without reading its archive (Origin tells the rest).
  public bool FromToothJson { get; init; }

  /// Whether the candidate is an installed package as the state file records it.
  internal bool Installed { get; init; }

  /// For an installed package, the source that the state file records for it, whatever source
  /// it is resolved for now.
  internal Ref? RecordedSource { get; init; }

  /// For an installed package with role variants (RoleVariants), the file its package file was
  /// read from, read when first needed; null otherwise.
  internal LazyOrigin? Origin { get; init; }

  /// The candidate of a package in an archive, whose assets are downloaded when first needed.
  public static Candidate Create(
      Package package, ArchiveHandle archive, Ref source, IArchiveProvider provider) => new(
          package,
          archive,
          source,
          [
            .. package.Entry.Assets.Select(a => a.Type == AssetType.Self
                ? AssetHandle.Self(archive)
                : a.Src is not null
                ? AssetHandle.Embedded(archive, a)
                : AssetHandle.Download(provider, a)),
          ]);
}

/// Resolve(source, range, environment) (protocol/lip-package.7.scd, "Resolution").
internal interface IResolver {
  /// The candidate sequence, produced lazily: archives (e.g. older tags of a remote repository)
  /// are opened only when the caller asks for more candidates. Diagnostics, which explain every
  /// path that produced no candidate, are reported through onDiagnostic as they arise.
  public IAsyncEnumerable<Candidate> ResolveLazy(
      Ref source,
      IVersionConstraint? range,
      LipEnvironment environment,
      Action<string>? onDiagnostic = null);
}

/// A request (protocol/lip-workspace.7.scd, "Terms"): a source and a range.
internal record PackageRequest(Ref Ref, IVersionConstraint? Range) {
  /// The installed package that satisfies the request locally, its only candidate
  /// (protocol/lip-workspace.7.scd, "Valid states", "Installed packages"); null when it is
  /// resolved from its source.
  internal Candidate? Local { get; init; }
}

/// Thrown when no package set satisfies the requests (protocol/lip-workspace.7.scd, "Valid states").
/// Reasons: why, one line each, organized by which package needs what. Hints: what the user can
/// do about it, in plain sentences.
internal class DependencyResolutionException(
    string message,
    Exception? innerException = null,
    IReadOnlyList<string>? reasons = null,
    IReadOnlyList<string>? hints = null,
    bool roleBuildClash = false)
    : LipException(
        roleBuildClash ? ErrorCodes.PkgRoleBuildClash : ErrorCodes.PkgUnresolved,
        message,
        innerException) {
  public IReadOnlyList<string> Reasons { get; } = reasons ?? [];

  public IReadOnlyList<string> Hints { get; } = hints ?? [];

  /// Whether no package set was found only because a tooth.json "X#client" and a lip.toml "X",
  /// two builds of one package, were not both chosen (protocol/lip-workspace.7.scd, "Role variants",
  /// rule 2): dropping the build that blocked the other lets it be chosen.
  public bool RoleBuildClash { get; init; } = roleBuildClash;
}

/// A solved package set: S in installation order; for every member (by index into Order) the
/// members satisfying its dependencies; and for every request the member satisfying it.
/// Notes: for every member (by index into Order), why it is not the newest version its
/// requirement accepts, or null.
internal record SolvedGraph(
    IReadOnlyList<Candidate> Order,
    IReadOnlyList<IReadOnlyList<int>> Dependencies,
    IReadOnlyList<int> RequestSatisfiers,
    IReadOnlyList<string?>? Notes = null);

/// How packages and sources are named in messages: as a package argument names them
/// (protocol/lip.1.scd, "Package arguments"), so a package of github.com/LiteLDev is named without
/// that prefix, and with the casing of the source it was resolved for; an internal package
/// without levimc.internal/ (protocol/lip.1.scd, "Output").
internal static class PackageDisplay {
  /// The name of a candidate, without its version.
  public static string Name(Candidate candidate) =>
      Name(candidate.Package.Id, candidate.Package.Variant, candidate.Source);

  /// The name of an installed package, without its version.
  public static string Name(LockedPackage package) =>
      Name(package.Id, package.Variant,
          Ref.TryParse(package.Ref, out Ref? source, out _) ? source : null);

  /// The name of a package of an id and variant resolved for a source: the location of the
  /// source when it is the remote repository of the package id, which keeps its casing.
  private static string Name(string id, string variant, Ref? source) {
    if (source is not { Kind: RefKind.Spec } || !PackageNames.AreEqual(source.Target, id)) {
      return InternalPackages.Display(Package.GetIdentity(id, variant));
    }

    return PackageArguments.Abbreviate(source.Target)
        + (variant.Length == 0 ? "" : $"#{variant}");
  }

  /// The name of a candidate with its version, such as "LeviLamina 1.0.0".
  public static string NameAndVersion(Candidate candidate) =>
      $"{Name(candidate)} {candidate.Package.Version}";

  /// A source as a package argument names it, with its variant and ref.
  public static string Name(Ref source) {
    if (source.Kind != RefKind.Spec) {
      return source.ToString();
    }

    return PackageArguments.Abbreviate(source.Target)
        + (source.Variant.Length == 0 ? "" : $"#{source.Variant}")
        + (source.GitRef is null ? "" : $"@{source.GitRef}");
  }

  /// Where to report a problem of a package to its author: the issues page of its repository,
  /// when its source is a remote repository on github.com; otherwise null.
  public static string? IssuesUrl(Candidate candidate) {
    if (candidate.Source.Kind != RefKind.Spec) {
      return null;
    }

    string[] segments = candidate.Source.Target.Split('/');
    return segments.Length >= 3
        && segments[0].Equals("github.com", StringComparison.OrdinalIgnoreCase)
            ? $"https://github.com/{segments[1]}/{segments[2]}/issues"
            : null;
  }
}

internal record InstallContext(
    string WorkspaceRoot,
    LipEnvironment Environment,
    LockFile Lock,
    bool DryRun,
    IReadOnlySet<string>? OverridableOwners = null,
    IReadOnlyList<string>? ProtectedDirs = null) {
  /// The owners of the files of Lock, kept up to date over the plans of one operation; null
  /// when each plan builds its own.
  internal Install.FileOwners? Owners { get; init; }
}
