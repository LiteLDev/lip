using System.IO.Abstractions;
using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Mcmod;
using Lip.Sdk.Internal.Mcmod.Install;
using Lip.Sdk.Internal.Mcmod.Resolution;
using Lip.Sdk.Internal.Services;
using Lip.Sdk.Internal.Storage;
using Semver;

namespace Lip.Sdk.Internal.Engine;

/// The operations of a LipClient on one workspace (protocol/lip-workspace.7.scd), for one call.
internal sealed class WorkspaceEngine {
  private readonly IFileSystem _fs;
  private readonly Host _host;
  private readonly IUserInteraction _ui;
  private readonly EngineNetwork _network;
  private readonly CacheService _cache;

  /// network is that of the LipClient, whose engines share it.
  public WorkspaceEngine(IFileSystem fs, string workspace, Host host, EngineNetwork network) {
    _fs = fs;
    _host = host.Confirmer is null ? host with { Confirmer = new Unattended() } : host;
    _network = network;
    Workspace = fs.Path.GetFullPath(workspace);
    _ui = new ReporterUserInteraction(host.Reporter);
    _cache = new CacheService(fs, _ui, host.Environment.CacheDir);
  }

  public string Workspace { get; }

  private HostProfile Profile => _host.Profile;

  /// Plans what InstallAsync (or UpdateAsync when update is true) of requests would do without
  /// modifying the workspace.
  public Task<IReadOnlyList<PlannedPackage>> PlanAsync(
      IReadOnlyList<string> requests,
      bool update,
      CancellationToken cancellationToken) =>
      RunChange(
          (s, options) => s.Plan(update, requests, options),
          new OperationOptions(DryRun: true), cancellationToken);

  /// Installs requests (protocol/lip-install.1.scd).
  public Task InstallAsync(
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken) =>
      RunChange((s, o) => s.Install(requests, o), options, cancellationToken);

  /// Updates requests, or all explicitly installed packages when requests is empty
  /// (protocol/lip-update.1.scd).
  public Task UpdateAsync(
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken) {
    if (options.NoDependencies) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          "An update has no form without dependencies.");
    }

    return RunChange((s, o) => s.Update(requests, o), options, cancellationToken);
  }

  /// Uninstalls requests (protocol/lip-uninstall.1.scd).
  public Task UninstallAsync(
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken) =>
      RunChange((s, o) => s.Uninstall(requests, o), options, cancellationToken);

  /// Plans a single-transaction atomic workspace setup without modifying the workspace and
  /// without calling Confirmer (protocol/lip-setup.1.scd; protocol/lip-sdk.3.scd, "Workspace setup").
  public Task<SetupPlan> PlanSetupAsync(
      SetupRequest request,
      CancellationToken cancellationToken) {
    (McmodSetupRequest internalReq, IReadOnlyList<string> extras) = ParseSetupRequest(request);
    return RunChange(
        (s, options) => s.PlanSetup(internalReq, extras, options),
        new OperationOptions(DryRun: true), cancellationToken);
  }

  /// Carries out a single-transaction atomic workspace setup (protocol/lip-setup.1.scd;
  /// protocol/lip-sdk.3.scd, "Workspace setup").
  public Task SetupAsync(
      SetupRequest request,
      OperationOptions options,
      CancellationToken cancellationToken) {
    (McmodSetupRequest internalReq, IReadOnlyList<string> extras) = ParseSetupRequest(request);
    return RunChange(
        (s, o) => s.Setup(internalReq, extras, o), options, cancellationToken);
  }

  /// Lists installed packages as explicit and implicit "&lt;identity&gt;@&lt;version&gt;"
  /// (protocol/lip-list.1.scd).
  public Task<InstalledList> ListAsync(CancellationToken cancellationToken) =>
      Run(async s => {
        IReadOnlyList<McmodInstalledPackage> packages = await s.List();
        cancellationToken.ThrowIfCancellationRequested();
        return new InstalledList(
            [.. packages.Where(p => p.Explicit).Select(p => $"{p.Identity}@{p.Version}").Distinct()],
            [.. packages.Where(p => !p.Explicit).Select(p => $"{p.Identity}@{p.Version}").Distinct()]);
      }, cancellationToken);

  /// Lists all installed packages from the state file in installation order.
  public Task<IReadOnlyList<InstalledPackage>> PackagesAsync(
      CancellationToken cancellationToken) =>
      Run<IReadOnlyList<InstalledPackage>>(async s => {
        IReadOnlyList<McmodInstalledPackage> packages = await s.List();
        cancellationToken.ThrowIfCancellationRequested();
        return [
          .. packages.Select(p => new InstalledPackage(
              p.Identity, p.Id, p.Variant, p.Version, p.Name, p.Description, p.Logo, p.Tags,
              p.Explicit, p.Source ?? "", p.Files, p.AssetData)),
        ];
      }, cancellationToken);

  /// Returns the game of the workspace, or null when none is installed (protocol/lip-workspace.7.scd,
  /// "The game").
  public Task<GameVersion?> GameAsync(CancellationToken cancellationToken) =>
      Run(s => s.Game(cancellationToken), cancellationToken);

  /// Whether an interrupted operation left .lip/journal in the workspace
  /// (protocol/lip-workspace.7.scd, "Atomicity", rule 5).
  public Task<bool> HasJournalAsync(CancellationToken cancellationToken) =>
      Run(s => {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(s.HasJournal());
      }, cancellationToken);

  /// Acquires the workspace lock and recovers an interrupted operation
  /// (protocol/lip-workspace.7.scd, "Atomicity", rule 5).
  public Task RecoverAsync(CancellationToken cancellationToken) =>
      Run(async s => { _ = await s.Recover(cancellationToken); }, cancellationToken);

  /// Delegates unowned content discovery to Host.AssetHandler.ScanUnownedAsync and records
  /// adopted packages in state.json (protocol/lip-workspace.7.scd, "Adoption").
  public Task<IReadOnlyList<string>> AdoptAsync(CancellationToken cancellationToken) =>
      Run(s => s.Adopt(cancellationToken), cancellationToken);

  /// Stores a content package archive at &lt;workspace&gt;/.lip/local/&lt;sha256&gt; and returns
  /// its absolute path (protocol/lip-sdk.3.scd, "Local content").
  public Task<string> StoreAsync(
      LocalPackage package,
      CancellationToken cancellationToken) {
    ArgumentNullException.ThrowIfNull(package);
    if (package.Archive is not { } archive) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          "LocalPackage must be obtained from LipClient.ReadLocalAsync to be stored.");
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
      CancellationToken cancellationToken) =>
      Run(s => s.ReleaseLocalOwner(pathPrefix, cancellationToken), cancellationToken);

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

  /// Runs an operation that installs or uninstalls packages, or plans to.
  private Task RunChange(
      Func<McmodService, McmodOperationOptions, Task> operation,
      OperationOptions options,
      CancellationToken cancellationToken) =>
      RunChange<bool>(async (service, internalOptions) => {
        await operation(service, internalOptions);
        return true;
      }, options, cancellationToken);

  private Task<T> RunChange<T>(
      Func<McmodService, McmodOperationOptions, Task<T>> operation,
      OperationOptions options,
      CancellationToken cancellationToken) {
    McmodOperationOptions internalOptions = new(
        options.DryRun, cancellationToken,
        IgnoreScripts: options.IgnoreScripts || _host.Config is { IgnoreScripts: true },
        NoDependencies: options.NoDependencies);
    return Run(
        service => operation(service, internalOptions), cancellationToken, PhaseOf(options));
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
      Phase phase = Phase.Other) {
    bool changes = phase != Phase.Other;
    EngineSession session = (changes ? _network.Take(Workspace) : null) ?? new EngineSession();
    return await OperationScope.Run(_fs, _host, async () => {
      T result = await operation(CreateService(session));
      if (phase == Phase.Plan) {
        _network.Keep(
            Workspace, new EngineSession(session.Archives.Handover(), session.Resolver.Handover()));
      }

      return result;
    }, cancellationToken);
  }

  internal McmodService CreateService() => CreateService(new EngineSession());

  private McmodService CreateService(EngineSession session) {
    FileDownloader fileDownloader = new(_ui, _network.GithubProxy, _host.Environment);
    IArchiveProvider archiveProvider = SdkTestHooks.ArchiveProviderFor(_host.Environment)
        ?? new ArchiveProvider(
            _network.Git, _cache, _fs, fileDownloader, session.Archives, _host.SourceProvider) {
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
        profile: Profile,
        assetHandler: _host.AssetHandler,
        sourceProvider: _host.SourceProvider);
  }

  private enum Phase {
    Other,
    Plan,
    Apply,
  }
}
