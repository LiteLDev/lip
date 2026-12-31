using System.IO.Abstractions;
using Flurl;
using Lip.Sdk.Config;
using Lip.Sdk.Git;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Install;
using Lip.Sdk.Mcmod.Resolution;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Services;
using Semver;
using GameVersion = Lip.Sdk.Versions.GameVersion;
using McmodOperationOptions = Lip.Sdk.Mcmod.OperationOptions;
using McmodSetupRequest = Lip.Sdk.Mcmod.SetupRequest;

namespace Lip.Sdk.Engine;

/// Operations of the module engine (protocol/lip-sdk.3.scd, "engine"): opening an Engine.
public static class EngineFactory {
  /// Opens an Engine for workspace in the environment of options with host interfaces host.
  public static Engine Open(string workspace, EngineOptions options, HostServices host) {
    ArgumentNullException.ThrowIfNull(workspace);
    ArgumentNullException.ThrowIfNull(options);
    ArgumentNullException.ThrowIfNull(host);
    ArgumentNullException.ThrowIfNull(host.Environment);
    _ = McmodService.SideOf(options);
    if (options.GithubProxy is { Length: > 0 } proxy && !GithubProxyHelper.IsValid(proxy)) {
      throw new LipException(
          ErrorCodes.PkgInvalidGithubProxy,
          $"'{proxy}' is not a valid GitHub proxy URL.");
    }

    return new Engine(SdkTestHooks.FileSystemFor(host.Environment), workspace, options, host);
  }
}

/// Workspace operations of either side on one workspace (protocol/lip-sdk.3.scd, "engine";
/// protocol/lip-workspace.7.scd).
public sealed class Engine {
  private readonly IFileSystem _fs;
  private readonly HostServices _host;
  private readonly IUserInteraction _ui;
  private NetworkCache _network;
  private readonly CacheService _cache;

  internal Engine(IFileSystem fs, string workspace, EngineOptions options, HostServices host) {
    _fs = fs;
    host = host.Confirmer is null ? host with { Confirmer = new Unattended() } : host;
    _host = host;
    Workspace = fs.Path.GetFullPath(workspace);
    Options = options;
    _ui = new ReporterUserInteraction(host.Reporter);
    _cache = new CacheService(fs, _ui, host.Environment.CacheDir);
    _network = new NetworkCache(options.GithubProxy ?? "", host.Environment);
  }

  internal string Workspace { get; }

  internal EngineOptions Options { get; }

  /// Plans what InstallAsync (or UpdateAsync when update is true) of requests would do without
  /// modifying the workspace.
  public Task<IReadOnlyList<PlannedPackage>> PlanAsync(
      IReadOnlyList<string> requests,
      bool update,
      CancellationToken cancellationToken = default) =>
      RunConfigured(
          (s, options) => s.Plan(update, requests, options),
          new OperationOptions(DryRun: true), cancellationToken);

  /// Installs requests (protocol/lip-install.1.scd).
  public Task InstallAsync(
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) =>
      RunConfigured((s, o) => s.Install(requests, o), options, cancellationToken);

  /// Updates requests, or all explicitly installed packages when requests is empty
  /// (protocol/lip-update.1.scd).
  public Task UpdateAsync(
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) {
    if (options.NoDependencies) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          "An update has no form without dependencies.");
    }

    return RunConfigured((s, o) => s.Update(requests, o), options, cancellationToken);
  }

  /// Uninstalls requests (protocol/lip-uninstall.1.scd).
  public Task UninstallAsync(
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) =>
      RunConfigured((s, o) => s.Uninstall(requests, o), options, cancellationToken);

  /// Plans a single-transaction atomic workspace setup without modifying the workspace and
  /// without calling Confirmer (protocol/lip-setup.1.scd; protocol/lip-sdk.3.scd, "Workspace setup").
  public Task<SetupPlan> PlanSetupAsync(
      SetupRequest request,
      CancellationToken cancellationToken = default) {
    (McmodSetupRequest internalReq, IReadOnlyList<string> extras) = ParseSetupRequest(request);
    return RunConfigured(
        (s, options) => s.PlanSetup(internalReq, extras, options),
        new OperationOptions(DryRun: true), cancellationToken);
  }

  /// Carries out a single-transaction atomic workspace setup (protocol/lip-setup.1.scd;
  /// protocol/lip-sdk.3.scd, "Workspace setup").
  public Task SetupAsync(
      SetupRequest request,
      OperationOptions options,
      CancellationToken cancellationToken = default) {
    (McmodSetupRequest internalReq, IReadOnlyList<string> extras) = ParseSetupRequest(request);
    return RunConfigured(
        (s, o) => s.Setup(internalReq, extras, o), options, cancellationToken);
  }

  /// Lists installed packages as explicit and implicit "&lt;identity&gt;@&lt;version&gt;"
  /// (protocol/lip-list.1.scd).
  public Task<InstalledList> ListAsync(CancellationToken cancellationToken = default) =>
      Run(async s => {
        IReadOnlyList<Mcmod.InstalledPackage> packages = await s.List();
        cancellationToken.ThrowIfCancellationRequested();
        return new InstalledList(
            [.. packages.Where(p => p.Explicit).Select(p => $"{p.Identity}@{p.Version}").Distinct()],
            [.. packages.Where(p => !p.Explicit).Select(p => $"{p.Identity}@{p.Version}").Distinct()]);
      }, cancellationToken);

  /// Lists all installed packages from the state file in installation order.
  public Task<IReadOnlyList<InstalledPackage>> PackagesAsync(
      CancellationToken cancellationToken = default) =>
      Run<IReadOnlyList<InstalledPackage>>(async s => {
        IReadOnlyList<Mcmod.InstalledPackage> packages = await s.List();
        cancellationToken.ThrowIfCancellationRequested();
        return [
          .. packages.Select(p => new InstalledPackage(
              p.Identity, p.Id, p.Variant, p.Version, p.Name, p.Description, p.Logo, p.Tags,
              p.Explicit, p.Source ?? "", p.Files, p.AssetData)),
        ];
      }, cancellationToken);

  /// Returns the game of the workspace, or null when none is installed (protocol/lip-workspace.7.scd,
  /// "The game").
  public Task<GameVersion?> GameAsync(CancellationToken cancellationToken = default) =>
      Run(s => s.Game(cancellationToken), cancellationToken);

  /// Whether an interrupted operation left .lip/journal in the workspace
  /// (protocol/lip-workspace.7.scd, "Atomicity", rule 5).
  public Task<bool> HasJournalAsync(CancellationToken cancellationToken = default) =>
      Run(s => {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(s.HasJournal());
      }, cancellationToken);

  /// Acquires the workspace lock and recovers an interrupted operation
  /// (protocol/lip-workspace.7.scd, "Atomicity", rule 5).
  public Task RecoverAsync(CancellationToken cancellationToken = default) =>
      Run(async s => { _ = await s.Recover(cancellationToken); }, cancellationToken);

  /// Delegates unowned content discovery to Host.AssetHandler.ScanUnownedAsync and records
  /// adopted packages in state.json (protocol/lip-workspace.7.scd, "Adoption").
  public Task<IReadOnlyList<string>> AdoptAsync(CancellationToken cancellationToken = default) =>
      Run(s => s.Adopt(cancellationToken), cancellationToken);

  /// Reads a local path as a content package through Host.SourceProvider.ReadLocalAsync
  /// (protocol/lip-sdk.3.scd, "engine").
  public async Task<LocalPackage> ReadLocalAsync(
      string path,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(path);
    if (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Reading local package was cancelled.");
    }

    HostEnvironment.Use(_host.Environment);
    string fullPath = _fs.Path.GetFullPath(path, Workspace);
    if (!_fs.File.Exists(fullPath) && !_fs.Directory.Exists(fullPath)) {
      throw new LipException(
          ErrorCodes.PkgLocalNotFound,
          $"There is no file or directory '{path}'.");
    }

    if (_host.SourceProvider is null) {
      throw new LipException(
          ErrorCodes.PkgLocalNotAPackage,
          $"'{path}' cannot be read as a content package because the host provides no SourceProvider.");
    }

    ProvidedPackage? provided;
    try {
      provided = await _host.SourceProvider.ReadLocalAsync(
          fullPath, Options.Side, Options.Platform, cancellationToken);
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Reading local package was cancelled.", ex);
    }

    if (provided is null) {
      throw new LipException(
          ErrorCodes.PkgLocalNotAPackage,
          $"'{path}' does not name a recognized content package.");
    }

    try {
      Mcmod.PackageFileDocument parsed = PackageFileParser.Parse(provided.Manifest);
      byte[] archive = await LocalArchiveBuilder.BuildAsync(
          provided.Manifest, provided.Archive, cancellationToken);
      string fallbackName = _fs.Directory.Exists(fullPath)
          ? _fs.Path.GetFileName(_fs.Path.TrimEndingDirectorySeparator(fullPath))
          : _fs.Path.GetFileNameWithoutExtension(fullPath);
      string type = provided.ContentType
          ?? parsed.SelectEntry("", new LipEnvironment(McmodService.SideOf(Options), Options.Platform))
              ?.Assets.FirstOrDefault()?.Type.ToToml()
          ?? "";
      return new LocalPackage(
          parsed.Id,
          parsed.Version.ToString(),
          provided.Name ?? fallbackName,
          type,
          provided.Manifest) {
        Archive = archive,
      };
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Reading local package was cancelled.", ex);
    }
    finally {
      provided.Archive?.Dispose();
    }
  }

  /// Stores a content package archive at &lt;workspace&gt;/.lip/local/&lt;sha256&gt; and returns
  /// its absolute path (protocol/lip-sdk.3.scd, "Local content").
  public Task<string> StoreAsync(
      LocalPackage package,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(package);
    if (package.Archive is not { } archive) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          "LocalPackage must be obtained from Engine.ReadLocalAsync to be stored.");
    }

    return Run(s => {
      cancellationToken.ThrowIfCancellationRequested();
      return Task.FromResult(s.StoreLocal(Workspace, archive));
    }, cancellationToken);
  }

  /// Drops the state record of a droppable locally-sourced package owning files under pathPrefix
  /// without touching workspace files (protocol/lip-sdk.3.scd, "Local package ownership").
  public Task<bool> ReleaseLocalOwnerAsync(
      string pathPrefix,
      CancellationToken cancellationToken = default) =>
      Run(s => s.ReleaseLocalOwner(pathPrefix, cancellationToken), cancellationToken);

  /// Deletes the cache directory (protocol/lip-cache.1.scd).
  public Task CacheCleanAsync(CancellationToken cancellationToken = default) =>
      Run(_ => {
        cancellationToken.ThrowIfCancellationRequested();
        return _cache.Clean();
      }, cancellationToken);

  /// Returns the size in bytes of the files in the cache directory (protocol/lip-cache.1.scd).
  public Task<long> CacheSizeAsync(CancellationToken cancellationToken = default) =>
      Run(_ => {
        cancellationToken.ThrowIfCancellationRequested();
        IDirectoryInfo cache = _fs.DirectoryInfo.New(_host.Environment.CacheDir);
        return Task.FromResult(cache.Exists
            ? cache.EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length)
            : 0L);
      }, cancellationToken);

  private static (McmodSetupRequest Request, IReadOnlyList<string> Extras) ParseSetupRequest(
      SetupRequest request) {
    ArgumentNullException.ThrowIfNull(request);
    GameBuild build = request.Build switch {
      "" or "windows" => GameBuild.Windows,
      "linux" => GameBuild.Linux,
      _ => throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          $"'{request.Build}' is not a valid game build: it must be \"\", \"windows\" or \"linux\"."),
    };

    SemVersion? game = null;
    if (!string.IsNullOrWhiteSpace(request.Game)) {
      string raw = request.Game.Trim();
      if (SemVersion.TryParse(raw, SemVersionStyles.Strict, out SemVersion? parsed)) {
        game = parsed;
      } else if (GameVersions.ParseGame(raw) is { } names
          && SemVersion.TryParse(names.Patch ?? names.Release, SemVersionStyles.Strict, out SemVersion? fromBuild)) {
        game = fromBuild;
      } else {
        throw new LipException(
            ErrorCodes.PkgInvalidArgument,
            $"'{request.Game}' is not a valid game version.");
      }
    }

    SemVersion? loaderVersion = null;
    if (!string.IsNullOrWhiteSpace(request.LoaderVersion)) {
      if (!SemVersion.TryParse(request.LoaderVersion.Trim(), SemVersionStyles.Strict, out SemVersion? parsed)) {
        throw new LipException(
            ErrorCodes.PkgInvalidArgument,
            $"'{request.LoaderVersion}' is not a valid loader version.");
      }

      loaderVersion = parsed;
    }

    if (!request.Loader && loaderVersion is not null) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          "A loader version cannot be specified when Loader is false.");
    }

    return (
        new McmodSetupRequest(game, build, request.Loader, loaderVersion),
        request.ExtraRequests ?? []);
  }

  private async Task RunConfigured(
      Func<McmodService, McmodOperationOptions, Task> operation,
      OperationOptions options,
      CancellationToken cancellationToken) =>
      await RunConfigured<bool>(async (service, internalOptions) => {
        await operation(service, internalOptions);
        return true;
      }, options, cancellationToken);

  /// Runs an operation as the user configuration says at its start (protocol/lip-sdk.3.scd,
  /// "Configuration of an operation").
  private async Task<T> RunConfigured<T>(
      Func<McmodService, McmodOperationOptions, Task<T>> operation,
      OperationOptions options,
      CancellationToken cancellationToken) {
    string proxy = Options.GithubProxy ?? "";
    bool runHooks = true;
    if (_host.ConfigProvider is not null) {
      IReadOnlyList<Setting> settings = await new ConfigStore(
          _host.ConfigProvider, _host.Reporter, workspace: null)
          .ListAsync(Scope.User, cancellationToken);
      string? Value(string key) => settings.Single(setting => setting.Key == key).Value;
      runHooks = Value(Config.Config.RunHooks) != "false";
      if (Options.GithubProxy is null) {
        string? configured = Value(Config.Config.GithubProxy);
        proxy = Config.Config.EffectiveGithubProxy(
            configured,
            configured is not null,
            configured is null && Config.Config.IsMainlandChina(
                _host.Environment.TimeZone, _host.Environment.Locales));
      }
    }

    NetworkCache network = _network;
    if (network.GithubProxy != proxy) {
      _network = network = new NetworkCache(proxy, _host.Environment);
    }

    McmodOperationOptions internalOptions = new(
        options.DryRun, cancellationToken, IgnoreScripts: options.IgnoreScripts || !runHooks,
        NoDependencies: options.NoDependencies);
    return await Run(
        service => operation(service, internalOptions), cancellationToken, PhaseOf(options), network);
  }

  private static Phase PhaseOf(OperationOptions options) =>
      options is { DryRun: true } ? Phase.Plan : Phase.Apply;

  private async Task Run(
      Func<McmodService, Task> operation, CancellationToken cancellationToken,
      Phase phase = Phase.Other) =>
      await Run<bool>(async service => {
        await operation(service);
        return true;
      }, cancellationToken, phase);

  private async Task<T> Run<T>(
      Func<McmodService, Task<T>> operation, CancellationToken cancellationToken,
      Phase phase = Phase.Other, NetworkCache? network = null) {
    HostEnvironment.Use(_host.Environment);
    network ??= _network;
    Session session = phase == Phase.Other ? new Session() : network.Take(() => new Session());
    McmodService service = CreateService(session, network);
    OperationScope scope = new(
        cancellationToken, new BlobStore(_fs, _host.Environment.CacheDir));
    scope.Enter();
    try {
      T result = await operation(service);
      if (phase == Phase.Plan) {
        network.Keep(new Session(session.Archives.Handover(), session.Resolver.Handover()));
      }

      return result;
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "The operation was cancelled.", ex);
    }
    catch (Exception ex) when (Options.Concurrent && cancellationToken.IsCancellationRequested
        && ex is not LipException { Code: ErrorCodes.PkgTaskCancelled }) {
      // What a host or the network threw because the call was cancelled.
      throw new LipException(ErrorCodes.PkgTaskCancelled, "The operation was cancelled.", ex);
    }
    catch (ArgumentException ex) {
      throw new LipException(ErrorCodes.PkgInvalidArgument, ex.Message, ex);
    }
    finally {
      await scope.End();
    }
  }

  internal McmodService CreateService() => CreateService(new Session(), _network);

  private McmodService CreateService(Session session, NetworkCache network) {
    FileDownloader fileDownloader = new(_ui, network.GithubProxyUrl, _host.Environment);
    IArchiveProvider archiveProvider = SdkTestHooks.ArchiveProviderFor(_host.Environment)
        ?? new ArchiveProvider(
            network.Git, _cache, _fs, fileDownloader, session.Archives, _host.SourceProvider) {
          Memoize = true,
        };
    return new McmodService(
        _fs,
        _ui,
        new LockStore(_fs),
        archiveProvider,
        new ArchiveReader(),
        new McmodInstaller(_fs, _host.CommandRunner, _ui, _host.Reporter, _host.AssetHandler),
        () => Workspace,
        resolverCache: session.Resolver,
        readLoaderSupport: ct => LoaderSupport.ReadAsync(_cache, ct),
        gameProvider: _host.GameProvider,
        confirmer: _host.Confirmer,
        engineOptions: Options,
        assetHandler: _host.AssetHandler,
        sourceProvider: _host.SourceProvider);
  }

  private enum Phase {
    Other,
    Plan,
    Apply,
  }

  /// What one operation read of the network that may change: version tags and the like.
  private sealed record Session(ArchiveMemory Archives, ResolverCache Resolver) {
    public Session() : this(new ArchiveMemory(), new ResolverCache()) {
    }
  }

  /// What the operations of an engine with one GitHub proxy ("" for none) share. Version tags and
  /// other changeable answers are reused only within one operation and from a plan by the
  /// operation that follows it.
  internal sealed class NetworkCache(string githubProxy, IEnvironment environment) {
    private object? _planned;

    public string GithubProxy { get; } = githubProxy;
    public Url? GithubProxyUrl => UrlOf(GithubProxy);
    public GitRemoteClient Git { get; } =
        new(UrlOf(githubProxy), GitObjectCache.Shared, environment);

    internal T Take<T>(Func<T> fresh) where T : class =>
        Interlocked.Exchange(ref _planned, null) as T ?? fresh();

    internal void Keep(object planned) => Volatile.Write(ref _planned, planned);

    private static Url? UrlOf(string proxy) => proxy.Length == 0 ? null : Url.Parse(proxy);
  }
}
