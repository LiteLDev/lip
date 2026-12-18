using System.IO.Abstractions;
using System.Text;
using Flurl;
using Lip.Sdk.Catalog;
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

/// Operations of the module engine (prot/lip-sdk.3.scd, "engine"): opening an Engine and reading
/// a local content package.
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

  /// Reads a local path as a content package for side and platform (prot/lip-package.7.scd,
  /// "Content packages", "Local paths").
  public static Task<LocalPackage> ReadLocalAsync(
      string path,
      string side,
      string platform,
      CancellationToken cancellationToken = default) =>
      ReadLocal(SdkTestHooks.FileSystemForPath(path), path, new EngineOptions(side, platform), cancellationToken);

  internal static async Task<LocalPackage> ReadLocal(
      IFileSystem fs,
      string path,
      EngineOptions environment,
      CancellationToken cancellationToken) {
    ArgumentNullException.ThrowIfNull(path);
    LipEnvironment target = new(McmodService.SideOf(environment), environment.Platform);
    if (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Reading local package was cancelled.");
    }

    try {
      (LocalContentPackage package, string name, byte[] archive) =
          await LocalContent.ReadPath(fs, path, target);
      return new LocalPackage(
          package.Id, package.Version.ToString(), name, package.Type.ToToml(),
          Encoding.UTF8.GetBytes(package.PackageFile)) {
        Archive = archive,
      };
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Reading local package was cancelled.", ex);
    }
  }
}

/// Workspace operations of either side on one workspace (prot/lip-sdk.3.scd, "engine";
/// prot/lip-workspace.7.scd).
public sealed class Engine {
  private readonly IFileSystem _fs;
  private readonly HostServices _host;
  private readonly IUserInteraction _ui;
  private readonly NetworkCache _network;
  private readonly ModCatalogClient _catalog;
  private readonly CacheService _cache;

  internal Engine(IFileSystem fs, string workspace, EngineOptions options, HostServices host) {
    _fs = fs;
    host = host.Confirmer is null ? host with { Confirmer = new Unattended() } : host;
    _host = host;
    Workspace = fs.Path.GetFullPath(workspace);
    Options = options;
    _ui = new ReporterUserInteraction(host.Reporter);
    _cache = new CacheService(fs, _ui, host.Environment.CacheDir);
    _catalog = new ModCatalogClient(cache: _cache);
    string? proxy = options.GithubProxy;
    Url? proxyUrl = string.IsNullOrEmpty(proxy) ? null : Url.Parse(proxy);
    _network = new NetworkCache(proxy, proxyUrl, host.Environment);
  }

  internal string Workspace { get; }

  internal EngineOptions Options { get; }

  /// Plans what InstallAsync (or UpdateAsync when update is true) of requests would do without
  /// modifying the workspace.
  public Task<IReadOnlyList<PlannedPackage>> PlanAsync(
      IReadOnlyList<string> requests,
      bool update,
      CancellationToken cancellationToken = default) =>
      Run(
          s => s.Plan(update, requests, ToMcmod(new OperationOptions(DryRun: true), cancellationToken)),
          cancellationToken);

  /// Installs requests (prot/lip-install.1.scd).
  public Task InstallAsync(
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) =>
      Run(s => s.Install(requests, ToMcmod(options, cancellationToken)), cancellationToken);

  /// Updates requests, or all explicitly installed packages when requests is empty
  /// (prot/lip-update.1.scd).
  public Task UpdateAsync(
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) {
    if (options.NoDependencies) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          "An update has no form without dependencies.");
    }

    return Run(s => s.Update(requests, ToMcmod(options, cancellationToken)), cancellationToken);
  }

  /// Uninstalls requests (prot/lip-uninstall.1.scd).
  public Task UninstallAsync(
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) =>
      Run(s => s.Uninstall(requests, ToMcmod(options, cancellationToken)), cancellationToken);

  /// Plans a single-transaction atomic workspace setup without modifying the workspace and
  /// without calling Confirmer (prot/lip-setup.1.scd; prot/lip-sdk.3.scd, "Workspace setup").
  public Task<SetupPlan> PlanSetupAsync(
      SetupRequest request,
      CancellationToken cancellationToken = default) {
    (McmodSetupRequest internalReq, IReadOnlyList<string> extras) = ParseSetupRequest(request);
    return Run(
        s => s.PlanSetup(internalReq, extras, ToMcmod(new OperationOptions(DryRun: true), cancellationToken)),
        cancellationToken);
  }

  /// Carries out a single-transaction atomic workspace setup (prot/lip-setup.1.scd;
  /// prot/lip-sdk.3.scd, "Workspace setup").
  public Task SetupAsync(
      SetupRequest request,
      OperationOptions options,
      CancellationToken cancellationToken = default) {
    (McmodSetupRequest internalReq, IReadOnlyList<string> extras) = ParseSetupRequest(request);
    return Run(
        s => s.Setup(internalReq, extras, ToMcmod(options, cancellationToken)),
        cancellationToken);
  }

  /// Lists installed packages as explicit and implicit "&lt;identity&gt;@&lt;version&gt;"
  /// (prot/lip-list.1.scd).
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
              p.Explicit, p.Source ?? "", p.Files, p.Worlds)),
        ];
      }, cancellationToken);

  /// Returns the game of the workspace, or null when none is installed (prot/lip-workspace.7.scd,
  /// "The game").
  public Task<GameVersion?> GameAsync(CancellationToken cancellationToken = default) =>
      Run(s => s.Game(cancellationToken), cancellationToken);

  /// Whether an interrupted operation left .lip/journal in the workspace (prot/journal.5.scd).
  public Task<bool> HasJournalAsync(CancellationToken cancellationToken = default) =>
      Run(s => {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(s.HasJournal());
      }, cancellationToken);

  /// Acquires the workspace lock and recovers an interrupted operation (prot/journal.5.scd,
  /// "Recovery").
  public Task RecoverAsync(CancellationToken cancellationToken = default) =>
      Run(async s => { _ = await s.Recover(cancellationToken); }, cancellationToken);

  /// Adopts unowned content in the workspace and returns the adopted identities
  /// (prot/lip-workspace.7.scd, "Adoption").
  public Task<IReadOnlyList<string>> AdoptAsync(CancellationToken cancellationToken = default) =>
      Run(s => s.Adopt(cancellationToken), cancellationToken);

  /// Stores a content package archive at &lt;workspace&gt;/.lip/local/&lt;sha256&gt; and returns
  /// its absolute path (prot/lip-sdk.3.scd, "Local content").
  public Task<string> StoreAsync(
      LocalPackage package,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(package);
    if (package.Archive is not { } archive) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          "LocalPackage must be obtained from EngineFactory.ReadLocalAsync to be stored.");
    }

    return Run(s => {
      cancellationToken.ThrowIfCancellationRequested();
      return Task.FromResult(s.StoreLocal(Workspace, archive));
    }, cancellationToken);
  }

  /// Installs the content package of a local mod at path and returns its identity
  /// (prot/lip-workspace.7.scd, "Content packages").
  public Task<string> ImportLocalModAsync(
      string path,
      CancellationToken cancellationToken = default) =>
      Run(s => s.ImportLocalMod(path, ToMcmod(new OperationOptions(), cancellationToken)),
          cancellationToken);

  /// Uninstalls the content package of a local mod by identity.
  public Task ReleaseLocalModAsync(
      string identity,
      CancellationToken cancellationToken = default) =>
      Run(s => s.ReleaseLocalMod(identity, ToMcmod(new OperationOptions(), cancellationToken)),
          cancellationToken);

  /// Copies directory into mods/&lt;folder&gt;/ and drops any droppable local-mod owner in one
  /// transaction (prot/lip-sdk.3.scd, "Mod folders").
  public Task<bool> ImportModFolderAsync(
      string folder,
      string directory,
      Func<string, bool> replace,
      CancellationToken cancellationToken = default) =>
      Run(s => s.ImportModFolder(folder, directory, replace, cancellationToken), cancellationToken);

  /// Drops the state record of a droppable local-mod owner of mods/&lt;folder&gt;/ before
  /// deletion (prot/lip-sdk.3.scd, "Mod folders").
  public Task<bool> ReleaseModFolderAsync(
      string folder,
      CancellationToken cancellationToken = default) =>
      Run(s => s.ReleaseModFolder(folder, cancellationToken), cancellationToken);

  /// Deletes the cache directory (prot/lip-cache.1.scd).
  public Task CacheCleanAsync(CancellationToken cancellationToken = default) =>
      Run(_ => {
        cancellationToken.ThrowIfCancellationRequested();
        return _cache.Clean();
      }, cancellationToken);

  /// Returns the size in bytes of the files in the cache directory (prot/lip-cache.1.scd).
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

  private static McmodOperationOptions ToMcmod(
      OperationOptions options, CancellationToken cancellationToken) =>
      new(options.DryRun, cancellationToken, IgnoreScripts: options.IgnoreScripts,
          NoDependencies: options.NoDependencies);

  private async Task Run(Func<McmodService, Task> operation, CancellationToken cancellationToken) =>
      await Run<bool>(async service => {
        await operation(service);
        return true;
      }, cancellationToken);

  private async Task<T> Run<T>(
      Func<McmodService, Task<T>> operation, CancellationToken cancellationToken) {
    HostEnvironment.Use(_host.Environment);
    McmodService service = CreateService();
    try {
      return await operation(service);
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "The operation was cancelled.", ex);
    }
    catch (ArgumentException ex) {
      throw new LipException(ErrorCodes.PkgInvalidArgument, ex.Message, ex);
    }
  }

  internal McmodService CreateService() {
    Url? githubProxy = string.IsNullOrEmpty(_network.GithubProxyValue)
        ? null
        : Url.Parse(_network.GithubProxyValue);
    FileDownloader fileDownloader = new(_ui, githubProxy, _host.Environment);
    IArchiveProvider archiveProvider = SdkTestHooks.ArchiveProviderFor(_host.Environment)
        ?? new ArchiveProvider(_network.Git, _cache, _fs, fileDownloader, _network.Archives);
    return new McmodService(
        _fs,
        _ui,
        new LockStore(_fs),
        archiveProvider,
        new ArchiveReader(),
        new McmodInstaller(_fs, _host.CommandRunner, _ui, _host.Reporter),
        () => Workspace,
        resolverCache: _network.Resolver,
        readLoaderSupport: _catalog.GetLoaderSupportAsync,
        gameProvider: _host.GameProvider,
        confirmer: _host.Confirmer,
        engineOptions: Options);
  }

  internal sealed class NetworkCache(
      string? githubProxyValue, Url? githubProxy, IEnvironment environment) {
    public string? GithubProxyValue { get; } = githubProxyValue;
    public GitRemoteClient Git { get; } = new(githubProxy, GitObjectCache.Shared, environment);
    public ArchiveMemory Archives { get; } = new();
    public ResolverCache Resolver { get; } = new();
  }
}
