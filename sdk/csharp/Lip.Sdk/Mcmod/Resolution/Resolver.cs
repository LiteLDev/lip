using System.Collections.Concurrent;
using System.Text.Json;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Sources;
using Semver;

namespace Lip.Sdk.Mcmod.Resolution;

/// Why one path of a Resolve call produced no candidate: the text of the diagnostic, and the
/// exception behind it, if any (e.g. the network failure of a download).
internal record ResolveDiagnostic(string Message, Exception? Cause) {
  /// For a release without the role variant asked for (RoleVariants.IsRole), when it has no
  /// variant of that name at all, the file its package file was read from; Unknown otherwise.
  internal PackageOrigin MissingRole { get; init; }
}

/// A resolver that reads a dependency on a role variant of a package read from a tooth.json as
/// rule 1 of protocol/lip-workspace.7.scd, "Role variants" says (RoleVariants): among the releases
/// read from a lip.toml, the candidates of the variant without the role, which have it as
/// variant and source; among the releases read from a tooth.json, the role variant itself.
internal interface IRoleVariantResolver {
  public IAsyncEnumerable<Candidate> ResolveToothJsonDependency(
      Ref source,
      IVersionConstraint? range,
      LipEnvironment environment,
      Action<ResolveDiagnostic> onDiagnostic);
}

/// A resolver that also hands over the exception behind each diagnostic, so that a failure can
/// keep it as its cause.
internal interface ICausalResolver : IResolver {
  public IAsyncEnumerable<Candidate> ResolveLazyWithCauses(
      Ref source,
      IVersionConstraint? range,
      LipEnvironment environment,
      Action<ResolveDiagnostic> onDiagnostic);
}

/// A resolver that can read ahead, in the background, what a search will likely ask it for, so
/// that independent reads overlap instead of following one another. Reading ahead changes no
/// result: what is read ahead is what the resolver would read when asked, kept in the caches the
/// resolver reads from, and a read ahead that fails is read again when asked.
internal interface ISpeculativeResolver {
  /// Starts reading ahead; reading ahead stops when every scope begun is disposed. Within a
  /// scope, a resolver may also read ahead the archives that follow the one a candidate sequence
  /// is at.
  public IDisposable BeginSpeculation();

  /// Reads ahead, in the background, the first candidate of Resolve(source, range, environment)
  /// and, transitively, the first candidates of its dependencies. Does nothing outside a scope.
  public void Prefetch(Ref source, IVersionConstraint? range, LipEnvironment environment);
}

/// Resolve(source, range, environment) (protocol/lip-package.7.scd, "Resolution"), reading an archive
/// without a package file as protocol/lip-compatibility.7.scd, "tooth.json" does.
///
/// One instance caches archives, version lists and package files by archive key, so a source
/// reached on several paths (or resolved again by the graph solver) is fetched and read once.
/// The resolvers of one session (PublicApi.OperationSession) are given the same ResolverCache:
/// what one read of the network, the builds list and the remote repositories, the others do not
/// read again. What is read of a URL or a local path, and the commits pinned, are of one
/// resolver only.
///
/// A remote repository with a ref (@branch:, @tag:, @rev:, @version) has the single archive of the
/// commit it resolves to; only a tag "v" + version gives it a tag version. The git archive must be
/// a package whose package id equals the repository, and, with a package file, whose version
/// equals its tag version; the version of a package read from a tooth.json is its tag version,
/// whatever it declares (onWarning is told once per archive).
///
/// Within a speculation scope (ISpeculativeResolver), it reads ahead only remote repositories and
/// the builds list of the server, whose reads show nothing to the user: never URLs or local
/// paths, nor assets.
internal class Resolver(
    IArchiveProvider archiveProvider,
    IArchiveReader archiveReader,
    Action<string>? onWarning = null,
    Func<Task<string>>? downloadServerBuilds = null,
    ResolverCache? cache = null,
    ISourceProvider? sourceProvider = null,
    Versions.GameVersion? currentGame = null)
    : ICausalResolver, ISpeculativeResolver, IRoleVariantResolver {
  /// How many archives that follow the one a candidate sequence is at are read ahead at most,
  /// once the sequence has moved past its first archive; the window doubles with each archive
  /// passed, up to this.
  private const int MaxLookahead = 16;

  /// Archives are read ahead only in a repository whose last archive opened has at most this many
  /// files: the file list of a commit is downloaded whole, so reading ahead those of a large
  /// repository (a megabyte each for LeviLamina) would take bandwidth from the one the search
  /// waits for.
  private const int MaxLookaheadFiles = 2000;

  /// How many first candidates are read ahead at the same time at most.
  private const int MaxPrefetches = 16;

  private readonly IArchiveProvider _archiveProvider = archiveProvider;
  private readonly IArchiveReader _archiveReader = archiveReader;
  private readonly Action<string> _onWarning = onWarning ?? (_ => { });
  private readonly ConcurrentDictionary<string, byte> _warned = new();

  /// What was read of the remote repositories and of the server, which a session shares.
  private readonly ResolverCache _remote = cache ?? new ResolverCache();

  /// What was read of the URLs and the local paths, whose archives the archive provider of
  /// this resolver opened: a local path may hold something else the next time.
  private readonly ResolverCache _local = cache?.Local ?? new ResolverCache();

  /// The builds list of the server (protocol/lip-package.7.scd, "The server"), downloaded once.
  private readonly Func<Task<string>> _downloadServerBuilds =
      downloadServerBuilds ?? BedrockServer.Download;

  /// Optional host SourceProvider for third-party remote sources (protocol/lip-sdk.3.scd, "Host interfaces").
  private readonly ISourceProvider? _sourceProvider = sourceProvider;

  /// Current game version of the workspace, forwarded in SourceQuery.
  private readonly Versions.GameVersion? _currentGame = currentGame;

  /// The commits that version refs are pinned to (PinCommit).
  private readonly ConcurrentDictionary<string, string> _pinned = new();

  /// The installed packages of remote repositories (KnowInstalled), by repository, variant,
  /// version and commit.
  private readonly ConcurrentDictionary<string, Candidate> _installed = new();

  private readonly System.Threading.Lock _speculationGate = new();
  private int _speculationScopes;
  private CancellationTokenSource? _speculation;
  private readonly ConcurrentDictionary<string, byte> _prefetched = new();
  private readonly SemaphoreSlim _prefetchSlots = new(MaxPrefetches);

  /// Makes a version ref resolve to the commit a workspace recorded for it, as updating it gives
  /// the same commit even when its tag has moved since (protocol/lip-workspace.7.scd, "Operations",
  /// "Updating").
  public void PinCommit(Ref reference, string commit) {
    if (reference is { Kind: RefKind.Spec, GitRef: { Kind: GitRefKind.Version } gitRef }) {
      _pinned.TryAdd($"{PackageNames.Fold(reference.Target)}@{gitRef}", commit.ToLowerInvariant());
    }
  }

  /// Makes the candidate of a version tag that points to the commit of an installed package be
  /// that package, as the state file records it, instead of reading the archive again: a commit
  /// names its files, so the archive, its package file and the candidate it gives are those the
  /// package was installed from. The tag is still read, since it may point elsewhere now. Only
  /// packages installed for the environment resolved for, whose version is their tag version
  /// (a remote repository without a ref, or with a version ref), are given.
  public void KnowInstalled(Candidate installed) {
    if (installed.Source is { Kind: RefKind.Spec, GitRef: null or { Kind: GitRefKind.Version } }
        && installed.Archive.Commit is string commit
        && !VirtualGame.Is(installed.Source)) {
      _installed.TryAdd(
          InstalledKey(installed.Source.Target, installed.Package.Variant,
              installed.Package.Version, commit),
          installed);
    }
  }

  private static string InstalledKey(string spec, string variant, SemVersion version, string commit) =>
      $"{PackageNames.Fold(spec)}#{variant}@{version} {commit.ToLowerInvariant()}";

  public IAsyncEnumerable<Candidate> ResolveLazy(
      Ref source,
      IVersionConstraint? range,
      LipEnvironment environment,
      Action<string>? onDiagnostic = null) {
    return ResolveLazyWithCauses(
        source, range, environment, d => onDiagnostic?.Invoke(d.Message));
  }

  /// ResolveLazy, reporting with each diagnostic the exception behind it, so that a failure can
  /// keep it as its cause.
  public async IAsyncEnumerable<Candidate> ResolveLazyWithCauses(
      Ref source,
      IVersionConstraint? range,
      LipEnvironment environment,
      Action<ResolveDiagnostic> onDiagnostic) {
    await foreach (Candidate candidate in Resolve(new Walk(source, range, environment, onDiagnostic))) {
      yield return candidate;
    }
  }

  async IAsyncEnumerable<Candidate> IRoleVariantResolver.ResolveToothJsonDependency(
      Ref source,
      IVersionConstraint? range,
      LipEnvironment environment,
      Action<ResolveDiagnostic> onDiagnostic) {
    if (!RoleVariants.IsRole(source.Variant)) {
      await foreach (Candidate candidate in ResolveLazyWithCauses(
          source, range, environment, onDiagnostic)) {
        yield return candidate;
      }

      yield break;
    }

    await foreach (Candidate candidate in Resolve(
        new Walk(source, range, environment, onDiagnostic, ToothDependent: true))) {
      yield return candidate;
    }
  }

  public IDisposable BeginSpeculation() {
    lock (_speculationGate) {
      if (_speculationScopes++ == 0) {
        _speculation = new CancellationTokenSource();
        _prefetched.Clear();
      }
    }

    return new SpeculationScope(this);
  }

  private void EndSpeculation() {
    lock (_speculationGate) {
      if (--_speculationScopes == 0) {
        // Reads under way go on, since a search may be waiting for them too; no new one starts.
        _speculation?.Cancel();
        _speculation?.Dispose();
        _speculation = null;
      }
    }
  }

  /// The token of the current speculation scope, or null outside one.
  private CancellationToken? Speculating() {
    lock (_speculationGate) {
      return _speculation?.Token;
    }
  }

  /// Whether an installed package may satisfy a dependency locally, so that it is not read ahead.
  public Func<Ref, IVersionConstraint?, bool>? SatisfiedLocally { get; set; }

  /// Whether sources of Host.ISourceProvider may be read ahead, which calls it from several
  /// threads at once (EngineOptions.Concurrent).
  public bool PrefetchProvided { get; set; }

  /// Reads ahead a request of the operation, also one of a URL, whose archive is needed anyway.
  public void PrefetchRequest(Ref source, IVersionConstraint? range, LipEnvironment environment) {
    if (source.Kind == RefKind.Url && Speculating() is CancellationToken token) {
      if (_prefetched.TryAdd($"{source} {range}", 0)) {
        Spawn(() => PrefetchFirst(source, range, environment, token));
      }

      return;
    }

    Prefetch(source, range, environment);
  }

  /// Reads ahead the archives of the first count versions of a remote repository that satisfy
  /// range, whatever their size.
  public void PrefetchVersions(string spec, IVersionConstraint? range, int count) {
    if (Speculating() is not CancellationToken token) {
      return;
    }

    Spawn(async () => {
      try {
        IReadOnlyList<SpecVersion> versions = await Cached(
            _remote.Versions, spec, () => _archiveProvider.ListVersions(spec));
        foreach (SpecVersion version in versions
            .Where(v => range?.IsSatisfiedBy(v.Version) ?? true).Take(count)) {
          token.ThrowIfCancellationRequested();
          PrefetchTag(spec, version);
        }
      }
      catch (Exception ex) {
        RunTrace.Write("prefetch", $"Stopped reading ahead {spec}: {ex.GetType().Name}:"
            + $" {ex.Message}");
      }
    });
  }

  private void Spawn(Func<Task> work) {
    if (OperationScope.Current is { } scope
        && _archiveProvider is ArchiveProvider { ReadsAhead: true }) {
      scope.Spawn(_ => work());
    } else {
      _ = Task.Run(work, CancellationToken.None);
    }
  }

  public void Prefetch(Ref source, IVersionConstraint? range, LipEnvironment environment) {
    // The game of the workspace mostly satisfies its dependencies: the builds list is read only
    // when the search needs it.
    if (Speculating() is not CancellationToken token
        || source.Kind != RefKind.Spec || InternalPackages.IsContent(source)
        || VirtualGame.Is(source) || (SatisfiedLocally?.Invoke(source, range) ?? false)
        || (!PrefetchProvided && _sourceProvider is not null
            && _sourceProvider.HandlesLocation(source.Target))
        || !_prefetched.TryAdd(
            $"{source} {range} {environment.Side.ToSpecString()} {environment.Platform}", 0)) {
      return;
    }

    Spawn(() => PrefetchFirst(source, range, environment, token));
  }

  private async Task PrefetchFirst(
      Ref source, IVersionConstraint? range, LipEnvironment environment, CancellationToken token) {
    Candidate? first = null;
    try {
      await _prefetchSlots.WaitAsync(token);
      try {
        token.ThrowIfCancellationRequested();
        RunTrace.Write("prefetch", $"Reading ahead the newest candidate of {source}"
            + $" {range?.ToString() ?? "(any version)"}");
        Walk walk = new(source, range, environment, _ => { }, Speculative: true, token);
        await foreach (Candidate candidate in Resolve(walk)) {
          first = candidate;
          break;
        }
      }
      finally {
        _prefetchSlots.Release();
      }
    }
    catch (Exception ex) {
      // Only read ahead: the search reads it again, and reports what fails then.
      RunTrace.Write("prefetch", $"Stopped reading ahead {source}: {ex.GetType().Name}: {ex.Message}");
      return;
    }

    foreach (PackageDependency dependency in first?.Package.Entry.Dependencies ?? []) {
      Prefetch(dependency.Source, dependency.Range, environment);
    }
  }

  /// Reads ahead, in the background, the archive of a version tag and its package file.
  private void PrefetchTag(string spec, SpecVersion version) {
    if (Speculating() is not CancellationToken token) {
      return;
    }

    Spawn(async () => {
      try {
        token.ThrowIfCancellationRequested();
        ArchiveHandle archive = await Cached(
            _remote.Archives, $"{spec}@{version.Tag}",
            () => _archiveProvider.OpenVersion(spec, version));
        token.ThrowIfCancellationRequested();
        await Cached(_remote.Documents, DocumentKey(archive), () => ReadDocument(archive));
      }
      catch (Exception ex) {
        RunTrace.Write("prefetch", $"Stopped reading ahead {spec}@{version.Tag}:"
            + $" {ex.GetType().Name}: {ex.Message}");
      }
    });
  }

  /// The package file of an archive; that of a commit read from the network is parsed once per
  /// process.
  private async Task<PackageDocument> ReadDocument(ArchiveHandle archive) {
    if (_archiveReader is not ArchiveReader
        || archive.Source is not GitTreeSource { Immutable: var (cache, key) }) {
      return await _archiveReader.Read(archive);
    }

    if (cache.TryGetDerived($"manifest {key}", out PackageDocument known)) {
      return known;
    }

    PackageDocument document = await _archiveReader.Read(archive);
    cache.AddDerived($"manifest {key}", document, 1024 + (8L * document.Json.GetRawText().Length));
    return document;
  }

  private sealed class SpeculationScope(Resolver resolver) : IDisposable {
    private int _disposed;

    public void Dispose() {
      if (Interlocked.Exchange(ref _disposed, 1) == 0) {
        resolver.EndSpeculation();
      }
    }
  }

  private static string DocumentKey(ArchiveHandle archive) =>
      archive.Commit is null ? archive.Key : $"{archive.Key} {archive.Commit}";

  private async IAsyncEnumerable<Candidate> Resolve(Walk walk) {
    Ref source = walk.Source;
    IVersionConstraint? range = walk.Range;
    LipEnvironment environment = walk.Environment;
    walk.Trace($"Resolving {source} {range?.ToString() ?? "(any version)"}"
        + $" for ({environment.Side.ToSpecString()}, {environment.Platform})");

    // protocol/lip-package.7.scd, "Dependency kinds": the game is never read from a repository.
    if (VirtualGame.Is(source)) {
      await foreach (Candidate candidate in ResolveGame(walk)) {
        yield return candidate;
      }

      yield break;
    }

    // protocol/lip-package.7.scd, "Content packages": taken only from what is installed, which an
    // operation answers (McmodService); never read from an archive or the network.
    if (InternalPackages.IsContent(source)) {
      walk.Report(source.ToString(), $"it is the content package {InternalPackages.Display(source.Target)},"
          + " which lip takes only from what is installed in the workspace; install it from its"
          + " file or folder first");
      yield break;
    }

    if (source.Kind == RefKind.Spec && _sourceProvider is not null
        && _sourceProvider.HandlesLocation(source.Target)) {
      await foreach (Candidate candidate in ResolveProvided(walk)) {
        yield return candidate;
      }

      yield break;
    }

    // Step 1: the archives the source names.
    if (source.Kind != RefKind.Spec) {
      ArchiveHandle archive;
      try {
        archive = await Cached(
            _local.Archives, source.Target, () => _archiveProvider.Open(source.WithVariant("")));
      }
      catch (ArchiveUnavailableException ex) {
        walk.Report(source.ToString(), ex.Message, ex);
        yield break;
      }

      if (await ResolveArchive(walk, archive, tagVersion: null, _local) is Candidate candidate) {
        yield return candidate;
      }

      yield break;
    }

    if (source.GitRef is GitRef gitRef) {
      if (await ResolvePinned(walk, gitRef) is Candidate candidate) {
        yield return candidate;
      }

      yield break;
    }

    IReadOnlyList<SpecVersion> versions;
    try {
      versions = await Cached(
          _remote.Versions, source.Target, () => _archiveProvider.ListVersions(source.Target));
    }
    catch (ArchiveUnavailableException ex) {
      walk.Report(source.ToString(), ex.Message, ex);
      yield break;
    }

    walk.Trace($"{source.Target} has {versions.Count} version tags"
        + (versions.Count == 0 ? "" : $": {string.Join(", ", versions.Select(v => v.Tag))}"));
    List<SpecVersion> matching = [.. versions.Where(v => range?.IsSatisfiedBy(v.Version) ?? true)];
    if (matching.Count == 0) {
      walk.Report(source.ToString(), versions.Count == 0
          ? "the repository has no version tags (tags named like 'v1.2.3'), so it has no version"
              + " to install; a branch, tag or commit can be named with '@branch:<name>',"
              + " '@tag:<name>' or '@rev:<commit>'"
          : $"no version tag satisfies {range}; the repository has the versions"
              + $" {ListVersions(versions)}");
      yield break;
    }

    int prefetchedUpTo = 1;
    bool lastArchiveSmall = false;
    for (int position = 0; position < matching.Count; position++) {
      // A read ahead stops with its scope, not to read archives no search waits for.
      walk.Stop.ThrowIfCancellationRequested();
      SpecVersion version = matching[position];
      if (position > 0 && lastArchiveSmall && !walk.Speculative) {
        // Past the first archive, the search is likely to go on: read the next ones ahead.
        int window = Math.Min(MaxLookahead, 1 << Math.Min(position, 4));
        for (prefetchedUpTo = Math.Max(prefetchedUpTo, position + 1);
            prefetchedUpTo < Math.Min(matching.Count, position + 1 + window);
            prefetchedUpTo++) {
          PrefetchTag(source.Target, matching[prefetchedUpTo]);
        }
      }

      if (_installed.IsEmpty is false && !walk.ToothDependent
          && await InstalledAt(source, version) is Candidate installed) {
        walk.Trace($"Candidate {installed.Package.Identity}@{version.Version} from"
            + $" {source.Target}@{version.Tag}, the installed package at the same commit");
        lastArchiveSmall = false;
        yield return installed with { Source = source };
        continue;
      }

      ArchiveHandle archive;
      try {
        archive = await Cached(
            _remote.Archives, $"{source.Target}@{version.Tag}",
            () => _archiveProvider.OpenVersion(source.Target, version));
      }
      catch (ArchiveUnavailableException ex) {
        walk.Report($"{source.Target}@{version.Tag}", ex.Message, ex);
        continue;
      }

      lastArchiveSmall = !walk.Speculative && Speculating() is not null
          && archive.Source.Keys.Take(MaxLookaheadFiles + 1).Count() <= MaxLookaheadFiles;
      if (await ResolveArchive(walk, archive, version.Version, _remote) is Candidate candidate) {
        yield return candidate;
      }
    }
  }

  /// The installed package (KnowInstalled) that the tag of version points to, or null.
  private async Task<Candidate?> InstalledAt(Ref source, SpecVersion version) {
    string? commit;
    try {
      commit = await _archiveProvider.VersionCommit(source.Target, version);
    }
    catch (ArchiveUnavailableException) {
      return null;
    }

    return commit is not null
        && _installed.TryGetValue(
            InstalledKey(source.Target, source.Variant, version.Version, commit),
            out Candidate? installed)
        ? installed
        : null;
  }

  /// The builds list of the server. Throws ArchiveUnavailableException when it cannot be
  /// obtained.
  public Task<BedrockServer> Server() => Cached(
      _remote.Server, "", async () => BedrockServer.Parse(await _downloadServerBuilds()));

  /// The candidates of the game (protocol/lip-package.7.scd, "Dependency kinds"), a virtual
  /// dependency, which is never read from a repository and has no archive: on the side server,
  /// one package without files for each version of the builds list that has a build for the
  /// build hint (linux-x64 for "linux", win-x64 otherwise), from highest to lowest; on the side
  /// client, none, as the game of an instance is only the one that the host reports, which the
  /// workspace operation gives itself.
  private async IAsyncEnumerable<Candidate> ResolveGame(Walk walk) {
    Ref source = walk.Source;
    string hint;
    try {
      hint = VirtualGame.CheckedBuildHint(source.Target, source.Variant, source.ToString());
    }
    catch (FormatException ex) {
      walk.Report(source.ToString(), ex.Message, ex);
      yield break;
    }

    if (source.GitRef is { Kind: not GitRefKind.Version }) {
      walk.Report(source.ToString(),
          $"the game {VirtualGame.Id} is named by version only (e.g."
          + $" '{VirtualGame.Id}@1.21.0'), not by branch, tag or commit");
      yield break;
    }

    if (walk.Environment.Side != McmodSide.Server) {
      walk.Report(source.ToString(), "it is the game of the instance, which only the launcher"
          + " that holds it installs; it reports no game that fits");
      yield break;
    }

    BedrockServer server;
    try {
      server = await Server();
    }
    catch (ArchiveUnavailableException ex) {
      walk.Report(source.ToString(), ex.Message, ex);
      yield break;
    }

    GameBuild build = hint == VirtualGame.LinuxBuild ? GameBuild.Linux : GameBuild.Windows;
    SemVersion? only = source.GitRef is GitRef gitRef
        ? SemVersion.Parse(gitRef.Name, SemVersionStyles.Strict)
        : null;
    List<SemVersion> matching = [
      .. server.Versions.Where(v => (only is null || v.Equals(only))
          && VirtualGame.Satisfies(walk.Range, v) && server.HasBuild(build, v)),
    ];
    if (matching.Count == 0) {
      walk.Report(source.ToString(),
          $"the game has no version {(only is null ? $"that satisfies {walk.Range}" : only)};"
          + " it has the versions " + string.Join(", ", server.ReleaseVersions.Take(10))
          + (server.ReleaseVersions.Count() > 10
              ? $" and {server.ReleaseVersions.Count() - 10} older ones"
              : "")
          + " (newest first)");
      yield break;
    }

    foreach (SemVersion version in matching) {
      walk.Trace($"Candidate {VirtualGame.Id}@{version}, the game, which the host installs");
      yield return GameCandidate(version, source, walk.Environment);
    }
  }

  /// The candidate of a version of the game for a source of it: a package without files.
  public static Candidate GameCandidate(SemVersion version, Ref source, LipEnvironment environment) {
    JsonElement json = VirtualGame.PackageFile(version, environment);
    PackageEntry entry = PackageFileParser.Parse(json).SelectEntry("", environment)
        ?? throw new InvalidOperationException(
            "Internal error: the package file of the game has no entry. This is a bug in lip.");
    return new Candidate(
        new Package(VirtualGame.Id, "", version, entry) { Manifest = json },
        VirtualGame.Archive(version),
        source,
        []);
  }

  private string GameKey => _currentGame is { } game ? $"{game.Build}/{game.BuildHint}" : "";

  /// Lists candidate versions of a remote source handled by Host.ISourceProvider.
  public async Task<IReadOnlyList<SemVersion>> ProvidedVersions(
      string location, string variant, LipEnvironment environment, CancellationToken cancellationToken = default) {
    SourceQuery query = new(
        location, variant, environment.Side.ToSpecString(), environment.Platform, _currentGame);
    string key = $"{PackageNames.Fold(location)}#{variant}|{query.Side}|{query.Platform}"
        + $"|{GameKey}";
    return await Cached(_remote.ProvidedVersions, key, async shared => {
      IReadOnlyList<ProvidedVersion> versions =
          await _sourceProvider!.ListVersionsAsync(query, shared);
      List<SemVersion> parsed = [];
      foreach (ProvidedVersion pv in versions) {
        if (SemVersion.TryParse(pv.Version, SemVersionStyles.Strict, out SemVersion? sv)) {
          parsed.Add(sv);
        }
      }

      return (IReadOnlyList<SemVersion>)parsed;
    });
  }

  /// Resolves candidates of a remote source handled by Host.ISourceProvider (protocol/lip-sdk.3.scd,
  /// "Host interfaces"). Packages from SourceProvider record no commit in state.json.
  private async IAsyncEnumerable<Candidate> ResolveProvided(Walk walk) {
    Ref source = walk.Source;
    if (source.GitRef is { Kind: not GitRefKind.Version }) {
      walk.Report(source.ToString(),
          $"'{source.Target}' is resolved by version only, not by branch, tag or commit");
      yield break;
    }

    IReadOnlyList<SemVersion> versions;
    try {
      versions = await ProvidedVersions(source.Target, source.Variant, walk.Environment, walk.Stop);
    }
    catch (Exception ex) when (ex is not OperationCanceledException
        && !OperationScope.Token.IsCancellationRequested) {
      walk.Report(source.ToString(), ex.Message, ex);
      yield break;
    }

    SemVersion? only = source.GitRef is GitRef gitRef
        ? SemVersion.Parse(gitRef.Name, SemVersionStyles.Strict)
        : null;
    List<SemVersion> matching = [
      .. versions.Where(v => (only is null || v.Equals(only))
          && (walk.Range?.IsSatisfiedBy(v) ?? true)),
    ];
    if (matching.Count == 0) {
      walk.Report(source.ToString(), versions.Count == 0
          ? $"the source '{source.Target}' has no installable version"
          : $"the source '{source.Target}' has no version {(only is null ? $"that satisfies {walk.Range}" : only)};"
              + " it has the versions " + string.Join(", ", versions.Take(10))
              + (versions.Count > 10 ? $" and {versions.Count - 10} older ones" : ""));
      yield break;
    }

    SourceQuery query = new(
        source.Target,
        source.Variant,
        walk.Environment.Side.ToSpecString(),
        walk.Environment.Platform,
        _currentGame);
    foreach (SemVersion version in matching) {
      walk.Stop.ThrowIfCancellationRequested();
      ProvidedPackage provided;
      try {
        string pkgKey = $"{PackageNames.Fold(source.Target)}#{source.Variant}|{query.Side}|{query.Platform}"
            + $"|{GameKey}@{version}";
        provided = await Cached(_remote.ProvidedPackages, pkgKey,
            shared => _sourceProvider!.ReadPackageAsync(query, version.ToString(), shared));
      }
      catch (Exception ex) when (ex is not OperationCanceledException
          && !OperationScope.Token.IsCancellationRequested) {
        walk.Report($"{source.Target}@{version}", ex.Message, ex);
        continue;
      }

      PackageFileDocument packageFile;
      try {
        packageFile = PackageFileParser.Parse(provided.Manifest);
      }
      catch (PackageFormatException ex) {
        walk.Report($"{source.Target}@{version}", ex.Message, ex);
        continue;
      }

      ArchiveHandle archive = new(
          $"{source.Target}@{version}",
          new ProvidedPackageSource(provided.Manifest, provided.Archive),
          Commit: null);
      PackageEntry? entry = packageFile.SelectEntry(source.Variant, walk.Environment);
      if (entry is null) {
        ReportNoEntry(walk, archive, packageFile, PackageFormat.FileName, source.Variant);
        continue;
      }

      walk.Trace($"Candidate {packageFile.Id}@{version} from SourceProvider");
      yield return Candidate.Create(
          new Package(packageFile.Id, source.Variant, version, entry) { Manifest = packageFile.Json },
          archive,
          source,
          _archiveProvider);
    }
  }

  /// Step 1 for a remote repository with a ref (protocol/lip-package.7.scd, "Remote repositories"):
  /// the single archive of the commit the ref selects. Only a version tag gives it a tag version.
  private async Task<Candidate?> ResolvePinned(Walk walk, GitRef gitRef) {
    Ref source = walk.Source;
    ArchiveHandle archive;
    try {
      string key = $"{PackageNames.Fold(source.Target)}@{gitRef}";
      // A branch resolves to one commit for the whole operation, and for the whole session.
      string commit = _pinned.TryGetValue(key, out string? pinned)
          ? pinned
          : await Cached(
              _remote.Commits, key, () => _archiveProvider.ResolveGitRef(source.Target, gitRef));
      walk.Trace($"{source.Target}@{gitRef} is the commit {commit}");
      if (gitRef.Kind == GitRefKind.Version && !walk.ToothDependent
          && _installed.TryGetValue(
              InstalledKey(source.Target, source.Variant,
                  SemVersion.Parse(gitRef.Name, SemVersionStyles.Strict), commit),
              out Candidate? installed)) {
        walk.Trace($"Candidate {installed.Package.Identity}@{installed.Package.Version} from"
            + $" {source.Target}@{gitRef}, the installed package at the same commit");
        return installed with { Source = source };
      }

      // The archive of a version ref is named like that of the same version without a ref.
      archive = gitRef.Kind == GitRefKind.Version
          ? await Cached(
              _remote.Archives, $"{source.Target}@{gitRef} {commit}",
              async () => (await _archiveProvider.OpenCommit(source.Target, commit)) with {
                Key = $"{source.Target}@{gitRef}",
              })
          : await Cached(
              _remote.Archives, $"{source.Target}@rev:{commit}",
              () => _archiveProvider.OpenCommit(source.Target, commit));
    }
    catch (ArchiveUnavailableException ex) {
      walk.Report(source.ToString(), ex.Message, ex);
      return null;
    }

    SemVersion? tagVersion = gitRef.Kind switch {
      GitRefKind.Version => SemVersion.Parse(gitRef.Name, SemVersionStyles.Strict),
      GitRefKind.Tag => ArchiveProvider.ParseVersionTag($"refs/tags/{gitRef.Name}"),
      _ => null,
    };
    return await ResolveArchive(walk, archive, tagVersion, _remote);
  }

  /// Step 2 for one archive: the candidate of the package, or null. The package file of the
  /// archive is read once per cache.
  private async Task<Candidate?> ResolveArchive(
      Walk walk, ArchiveHandle archive, SemVersion? tagVersion, ResolverCache cache) {
    Ref source = walk.Source;
    PackageDocument document;
    try {
      // A version ref names its archive like the version, whatever commit it is pinned to.
      document = await Cached(cache.Documents, DocumentKey(archive), () => ReadDocument(archive));
    }
    catch (ArchiveUnavailableException ex) {
      walk.Report(archive.Key, ex.Message, ex);
      return null;
    }

    // protocol/lip-package.7.scd, "Remote repositories": the git archive of a remote repository is a
    // package of its own package id, whose version is the tag version, if any.
    string fileName = document.IsLegacy ? Compat.ToothCompat.ToothFileName : PackageFormat.FileName;
    if (source.Kind == RefKind.Spec && !PackageNames.AreEqual(document.Id, source.Target)) {
      walk.Report(archive.Key,
          $"its {fileName} declares the package id {document.Id}, not {source.Target}, so it"
          + " is not a package of this repository");
      return null;
    }

    SemVersion version = document.Version;
    if (tagVersion is not null && !version.Equals(tagVersion)) {
      if (!document.IsLegacy) {
        walk.Report(archive.Key,
            $"its {fileName} declares the version {version}, not the tag version {tagVersion};"
            + " the package author must make them match");
        return null;
      }

      // protocol/lip-compatibility.7.scd, "tooth.json": the version of a package read from a
      // tooth.json is its tag version.
      if (!walk.Speculative
          && SemVersion.PrecedenceComparer.Compare(version, tagVersion) != 0
          && _warned.TryAdd(archive.Key, 0)) {
        _onWarning($"{archive.Key}: its tooth.json declares the version {version}, but it is"
            + $" tagged as version {tagVersion}; using the tag version {tagVersion}.");
      }

      version = tagVersion;
    }

    PackageFileDocument packageFile;
    try {
      packageFile = document.ReadFor(walk.Environment, version);
    }
    catch (PackageFormatException ex) {
      walk.Report(archive.Key, ex.Message, ex);
      return null;
    }

    // protocol/lip-workspace.7.scd, "Role variants", rule 1: a release read from a lip.toml gives the
    // dependency of a package read from a tooth.json on "X#client" its "X".
    string variant = source.Variant;
    Ref candidateSource = source;
    if (walk.ToothDependent && !document.IsLegacy && RoleVariants.IsRole(variant)) {
      variant = RoleVariants.Canonical(variant);
      candidateSource = source.WithVariant(variant);
    }

    PackageEntry? entry = packageFile.SelectEntry(variant, walk.Environment);
    if (entry is null) {
      ReportNoEntry(walk, archive, packageFile, fileName, variant,
          RoleVariants.IsRole(variant) && !packageFile.Variants.ContainsKey(variant)
              ? document.IsLegacy ? PackageOrigin.ToothJson : PackageOrigin.PackageFile
              : PackageOrigin.Unknown);
      return null;
    }

    if (walk.Range is not null && !walk.Range.IsSatisfiedBy(version)) {
      walk.Report(archive.Key, $"version {version} does not satisfy {walk.Range}");
      return null;
    }

    // protocol/lip-package.7.scd, "Resolution": a modpack file names only modpacks with a game
    // dependency.
    if (GameDependency.IsModpackFile(source) && !GameDependency.IsModpackWithGame(entry)) {
      walk.Report(archive.Key, entry.Modpack
          ? $"it is a {GameDependency.ModpackExtension} file, but its {fileName} does not depend"
            + $" on the game ({(entry.Side == McmodSide.Server ? VirtualGame.Id : GameDependency.ClientGame)})"
          : $"it is a {GameDependency.ModpackExtension} file, but its {fileName} is not that of a"
            + $" modpack ('{DependencyKinds.Modpack}')");
      return null;
    }

    walk.Trace($"Candidate {packageFile.Id}"
        + (variant == "" ? "" : $"#{variant}") + $"@{version} from {archive.Key}");
    return Candidate.Create(
        new Package(packageFile.Id, variant, version, entry) { Manifest = packageFile.Json },
        archive,
        candidateSource,
        _archiveProvider) with { FromToothJson = document.IsLegacy };
  }

  /// Reports that a package file (named fileName) has no entry of a variant for the environment,
  /// with the entries it has instead.
  private static void ReportNoEntry(
      Walk walk,
      ArchiveHandle archive,
      PackageFileDocument packageFile,
      string fileName,
      string variant,
      PackageOrigin missingRole = PackageOrigin.Unknown) {
    LipEnvironment environment = walk.Environment;
    string variantName = variant == "" ? "the default variant" : $"the variant \"{variant}\"";
    string wanted = $"no entry of {variantName} for the side"
        + $" {environment.Side.ToSpecString()} and the platform {environment.Platform}";
    // protocol/lip-compatibility.7.scd, "tooth.json": a tooth.json's client build is not read for
    // the server.
    if (fileName == Compat.ToothCompat.ToothFileName && environment.Side == McmodSide.Server
        && Compat.ToothCompat.ClientBuildBase(variant) is string serverVariant) {
      walk.Report(archive.Key, $"its {fileName} keeps the client build in {variantName}, which lip"
          + " does not install: lip installs server builds, and the server build is "
          + (serverVariant == "" ? "the default variant" : $"the variant \"{serverVariant}\""));
      return;
    }
    if (!packageFile.Variants.TryGetValue(variant, out IReadOnlyList<PackageEntry>? entries)
        || entries.Count == 0) {
      walk.Report(archive.Key, missingRole, packageFile.Variants.Count == 0
          ? $"its {fileName} has {wanted}; it has no entries at all"
          : $"its {fileName} has {wanted}; its variants are "
              + string.Join(", ", packageFile.Variants.Keys.Select(
                  v => v == "" ? "the default variant" : $"\"{v}\"")));
      return;
    }

    string available = string.Join(", ", entries.Select(
        e => $"({e.Side.ToSpecString()}, {e.Platform})"));
    // An entry for another platform of the same side: the package does not support the
    // platform lip installs for, the only one (protocol/lip.1.scd, "Environment").
    string platformNote = entries.Any(e => e.Side == environment.Side)
        ? $"; it does not support the platform {environment.Platform}, the only platform lip"
          + " installs packages for"
        : "";
    walk.Report(
        archive.Key, $"its {fileName} has {wanted}; it has entries for {available}{platformNote}");
  }

  /// The versions of a version list, newest first, cut short when long.
  private static string ListVersions(IReadOnlyList<SpecVersion> versions) {
    const int Shown = 10;
    List<string> shown = [.. versions.Select(v => v.Version.ToString()).Distinct()];
    return string.Join(", ", shown.Take(Shown))
        + (shown.Count > Shown ? $" and {shown.Count - Shown} older ones" : "")
        + " (newest first)";
  }

  /// Shares one task per key. Failed tasks are evicted so that a transient failure is retried
  /// by the next caller. A caller that cancels does not cancel the task for the others.
  private static Task<T> Cached<T>(
      SharedWorkTable<string, T> cache,
      string key,
      Func<Task<T>> factory) => cache.Run(key, _ => factory(), OperationScope.Token);

  private static Task<T> Cached<T>(
      SharedWorkTable<string, T> cache,
      string key,
      Func<CancellationToken, Task<T>> factory) => cache.Run(key, factory, OperationScope.Token);

  /// The parameters shared by a whole Resolve call. A speculative one reads ahead (Prefetch):
  /// it traces nothing of what it decides, which the search traces when it gets there.
  private sealed record Walk(
      Ref Source,
      IVersionConstraint? Range,
      LipEnvironment Environment,
      Action<ResolveDiagnostic> Sink,
      bool Speculative = false,
      CancellationToken Stop = default,
      bool ToothDependent = false) {
    public void Trace(string message) {
      if (!Speculative) {
        RunTrace.Write("resolve", message);
      }
    }

    public void Report(string archive, string reason, Exception? cause = null) =>
        Report(archive, PackageOrigin.Unknown, reason, cause);

    public void Report(
        string archive, PackageOrigin missingRole, string reason, Exception? cause = null) {
      Trace($"Rejected {archive} for {Source}: {reason}");
      Sink(new ResolveDiagnostic($"{archive}: {reason}", cause) { MissingRole = missingRole });
    }
  }
}

/// What the resolvers of one session (PublicApi.OperationSession) share: the archives, the
/// version lists and the package files read of the remote repositories, the commits that their
/// branches and tags were resolved to, and the builds list of the server.
internal sealed class ResolverCache {
  internal SharedWorkTable<string, ArchiveHandle> Archives { get; private init; } = new(keep: true);

  internal SharedWorkTable<string, IReadOnlyList<SpecVersion>> Versions { get; private init; } =
      new(keep: true);

  internal SharedWorkTable<string, PackageDocument> Documents { get; private init; } =
      new(keep: true);

  internal SharedWorkTable<string, BedrockServer> Server { get; private init; } = new(keep: true);

  /// By source query key, the versions listed by Host.ISourceProvider.
  internal SharedWorkTable<string, IReadOnlyList<SemVersion>> ProvidedVersions {
    get; private init;
  } = new(keep: true);

  /// By source query + version key, the synthetic packages read from Host.ISourceProvider.
  internal SharedWorkTable<string, ProvidedPackage> ProvidedPackages { get; private init; } =
      new(keep: true);

  /// By "spec@ref", the commit that the ref was resolved to.
  internal SharedWorkTable<string, string> Commits { get; private init; } = new(keep: true);

  /// What was read of URLs and local paths, when the resolvers of one operation share it.
  internal ResolverCache? Local { get; set; }

  /// What was read so far, for the operation that follows a plan.
  internal ResolverCache Handover() => new() {
    Archives = Archives.CopyResults(),
    Versions = Versions.CopyResults(),
    Documents = Documents.CopyResults(),
    Server = Server.CopyResults(),
    ProvidedVersions = ProvidedVersions.CopyResults(),
    ProvidedPackages = ProvidedPackages.CopyResults(),
    Commits = Commits.CopyResults(),
  };
}
