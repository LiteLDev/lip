using System.IO.Abstractions;
using Lip.Cli.Infrastructure;
using Lip.Cli.Modules.Catalog;
using Lip.Cli.Modules.CurseForge;
using Lip.Sdk;
using Lip.Sdk.Config;
using Lip.Sdk.Engine;
using Lip.Sdk.Host;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Versions;

namespace Lip.Cli.Host;

/// Thin CLI host composition over lip-sdk(3) modules: holds HostServices, ConfigStore,
/// CatalogClient, CurseForgeClient, and opens Engine instances for a workspace.
public sealed class LipWorkspace {
  private static readonly string[] s_protectedDirs = [CliAssetHandler.ModsDirectory];
  private readonly Func<Stream>? _hookOutput;
  private Engine? _engine;
  private string? _engineProxy;

  internal LipWorkspace(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      HostServices host,
      string workspaceRoot,
      Func<Stream>? hookOutput = null) {
    FileSystem = fileSystem;
    UserInteraction = userInteraction;
    Host = host;
    WorkspaceRoot = fileSystem.Path.GetFullPath(workspaceRoot);
    _hookOutput = hookOutput;
    ConfigStore = Config.Open(host, WorkspaceRoot);
    Catalog = Lip.Cli.Modules.Catalog.Catalog.Open(
        new CatalogOptions("server", GameSetup.ServerPlatform), host);
    CurseForge = Lip.Cli.Modules.CurseForge.CurseForge.Open(CurseForgeApiKey.Value, host);
  }

  public IFileSystem FileSystem { get; }

  public IUserInteraction UserInteraction { get; }

  public HostServices Host { get; }

  public string WorkspaceRoot { get; }

  public ConfigStore ConfigStore { get; }

  public CatalogClient Catalog { get; }

  public CurseForgeClient CurseForge { get; }

  /// Opens or reuses an Engine configured with the current effective github_proxy.
  public async Task<Engine> OpenEngineAsync(CancellationToken cancellationToken = default) {
    string effectiveProxy = await EffectiveGithubProxyAsync(cancellationToken);
    if (_engine is not null && _engineProxy == effectiveProxy) {
      return _engine;
    }

    _engineProxy = effectiveProxy;
    _engine = EngineFactory.Open(
        WorkspaceRoot,
        new EngineOptions("server", GameSetup.ServerPlatform, effectiveProxy, ProtectedDirs: s_protectedDirs),
        Host);
    return _engine;
  }

  /// Creates a new Engine for a fresh operation or preview-then-apply pair.
  public async Task<Engine> CreateFreshEngineAsync(CancellationToken cancellationToken = default) {
    string effectiveProxy = await EffectiveGithubProxyAsync(cancellationToken);
    return EngineFactory.Open(
        WorkspaceRoot,
        new EngineOptions("server", GameSetup.ServerPlatform, effectiveProxy, ProtectedDirs: s_protectedDirs),
        Host);
  }

  public async Task<string?> ConfiguredGithubProxyAsync(CancellationToken cancellationToken = default) =>
      await ConfigStore.GetAsync(Scope.User, Config.GithubProxy, cancellationToken);

  public async Task<string> EffectiveGithubProxyAsync(CancellationToken cancellationToken = default) {
    string? configured = await ConfiguredGithubProxyAsync(cancellationToken);
    bool inChina = Config.IsMainlandChina(Host.Environment.TimeZone, Host.Environment.Locales);
    return Config.EffectiveGithubProxy(configured, configured is not null, inChina);
  }

  public string? AutomaticGithubProxy() =>
      Config.IsMainlandChina(Host.Environment.TimeZone, Host.Environment.Locales)
          ? Config.EffectiveGithubProxy(null, configured: false, inMainlandChina: true)
          : null;

  public async Task<bool> RunHooksSettingAsync(CancellationToken cancellationToken = default) =>
      !string.Equals(
          await ConfigStore.GetAsync(Scope.User, Config.RunHooks, cancellationToken),
          "false",
          StringComparison.OrdinalIgnoreCase);

  public async Task<bool> IgnoreScriptsAsync(
      bool noHooksFlag, CancellationToken cancellationToken = default) =>
      noHooksFlag || !await RunHooksSettingAsync(cancellationToken);

  public async Task<string?> LanguageAsync(CancellationToken cancellationToken = default) =>
      await ConfigStore.GetAsync(Scope.User, Config.Language, cancellationToken);

  public LipWorkspace WithUserInteraction(IUserInteraction ui) =>
      LipClients.Create(FileSystem, ui, _hookOutput, WorkspaceRoot);

  public StateFile? ReadState() => PackageFile.ReadState(WorkspaceRoot);

  /// The game and the packages of the workspace, as Engine.GameAsync and Engine.PackagesAsync
  /// tell them, and the state file when withState asks for it. When lip provides the game, one
  /// read of the state file gives all of them, and the packages leave out the game.
  internal async Task<InstalledState> ReadInstalledAsync(
      bool withState = false, CancellationToken cancellationToken = default) {
    Engine engine = await OpenEngineAsync(cancellationToken);
    cancellationToken.ThrowIfCancellationRequested();
    if (Host.GameProvider is BdsGameProvider && ReadStateOrNull() is {
      Side: "server", Platform: GameSetup.ServerPlatform
    } state) {
      return new InstalledState(
          BdsGameProvider.GameOf(state),
          [.. state.Packages.Select(p => new InstalledPackage(
              Ids.Identity(p.Manifest.Id, p.Variant), p.Manifest.Id, p.Variant,
              p.Manifest.Version, p.Manifest.Info?.Name, p.Manifest.Info?.Description,
              p.Manifest.Info?.Logo, p.Manifest.Info?.Tags ?? [], p.Explicit, p.Ref ?? "",
              p.Files, p.AssetData))],
          state);
    }

    // Without a state file, with one that the engine refuses, or with another game provider,
    // the engine tells.
    GameVersion? game = await engine.GameAsync(cancellationToken);
    IReadOnlyList<InstalledPackage> packages = await engine.PackagesAsync(cancellationToken);
    return new InstalledState(game, packages, withState ? ReadState() : null);
  }

  private StateFile? ReadStateOrNull() {
    try {
      return ReadState();
    }
    catch (Exception ex) when (ex is not OperationCanceledException) {
      return null;
    }
  }
}

/// What a workspace has installed (LipWorkspace.ReadInstalledAsync).
internal sealed record InstalledState(
    GameVersion? Game, IReadOnlyList<InstalledPackage> Packages, StateFile? State);

/// Composes HostServices and LipWorkspace for the current Invocation.
public static class LipClients {
  public static LipWorkspace Create(IUserInteraction userInteraction) =>
      Create(new FileSystem(), userInteraction);

  public static LipWorkspace Create(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      Func<Stream>? hookOutput = null,
      string? workspace = null) {
    Invocation invocation = Invocation.Current;
    string root = workspace ?? (invocation == Invocation.Process
        ? fileSystem.Directory.GetCurrentDirectory()
        : invocation.WorkingDirectory);
    HostServices host = Services(fileSystem, userInteraction, hookOutput, root);
    return new LipWorkspace(fileSystem, userInteraction, host, root, hookOutput);
  }

  public static HostServices Services(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      Func<Stream>? hookOutput = null,
      string? workspace = null) {
    LipEnvironment environment = Invocation.Current.Environment;
    WorkspaceSystemPreparer systemPreparer = new(fileSystem, userInteraction);
    CatalogClient catalog = Catalog.Open(
        new CatalogOptions("server", GameSetup.ServerPlatform),
        new HostServices(environment));
    return new HostServices(
        environment,
        GameProvider: new BdsGameProvider(
            fileSystem,
            userInteraction,
            new FileDownloader(userInteraction, environment: environment),
            systemPreparer,
            catalog: catalog),
        CommandRunner: new CommandRunner(hookOutput),
        Reporter: new UserInteractionReporter(userInteraction),
        Confirmer: new UserInteractionConfirmer(
            userInteraction,
            systemPreparer,
            () => workspace ?? fileSystem.Directory.GetCurrentDirectory()),
        AssetHandler: new CliAssetHandler(fileSystem, environment.CacheDir),
        SourceProvider: new CliSourceProvider(fileSystem, environment, CurseForgeApiKey.Value));
  }

  public static void UseOptions(
      LipWorkspace workspace,
      bool acceptRosettaLicense,
      bool assumeYes,
      GameConsent game = GameConsent.Never,
      bool acceptEula = false) {
    if (workspace.Host.GameProvider is BdsGameProvider provider) {
      provider.AcceptRosettaLicense = acceptRosettaLicense;
    }

    if (workspace.Host.Confirmer is UserInteractionConfirmer confirmer) {
      confirmer.AcceptRosettaLicense = acceptRosettaLicense;
      confirmer.AssumeYes = assumeYes;
      confirmer.Game = game;
      confirmer.AcceptEula = acceptEula;
    }
  }

  /// Before lip carries out a setup, confirms any left-out packages from Engine.PlanSetupAsync
  /// (protocol/lip-setup.1.scd, "Setting up"; protocol/lip-sdk.3.scd, "Workspace setup").
  /// Nothing is planned when the workspace has no package that a setup could leave out.
  public static async Task ConfirmLeftOutAsync(
      LipWorkspace workspace,
      Engine engine,
      SetupRequest request,
      CancellationToken cancellationToken) {
    if (!MayLeaveOut(workspace)) {
      return;
    }

    await ConfirmLeftOutAsync(
        workspace,
        () => engine.PlanSetupAsync(request, cancellationToken));
  }

  /// Whether a setup could leave out a package: an explicitly installed one other than the
  /// loader. Assumed when the state file cannot be read, is yet to be recovered, or is to be
  /// derived from a tooth_lock.json (protocol/lip-compatibility.7.scd, "tooth_lock.json").
  private static bool MayLeaveOut(LipWorkspace workspace) {
    IFileSystem fs = workspace.FileSystem;
    bool Exists(string file) => fs.File.Exists(fs.Path.Join(workspace.WorkspaceRoot, file));
    if (Exists(PackageFile.JournalFileName)) {
      return true;
    }

    StateFile? state;
    try {
      state = workspace.ReadState();
    }
    catch (Exception ex) when (ex is not OperationCanceledException) {
      return true;
    }

    if (state is null) {
      return Exists("tooth_lock.json");
    }

    StatePackage? loader = GameSetup.Loader(state);
    return state.Packages.Any(p => p.Explicit && !ReferenceEquals(p, loader)
        && !GameSetup.IsGameId(p.Manifest.Id));
  }

  /// Before lip install or lip update carries out a command that may trigger a modpack setup
  /// (protocol/lip-install.1.scd, "Setting up"; protocol/lip-update.1.scd, "Updating a pack"), silently
  /// plans the operation and asks the user to confirm any currently explicitly installed
  /// non-loader packages that would be left out (uninstalled).
  public static Task ConfirmLeftOutForPlanAsync(
      LipWorkspace workspace,
      Engine engine,
      IReadOnlyList<string> packages,
      bool update,
      CancellationToken cancellationToken) =>
      ConfirmLeftOutForPlanAsync(
          workspace,
          workspace.ReadState(),
          () => engine.PlanAsync(packages, update, cancellationToken));

  internal static async Task ConfirmLeftOutForPlanAsync(
      LipWorkspace workspace,
      StateFile? state,
      Func<Task<IReadOnlyList<PlannedPackage>>> planAsync) {
    if (state is null || state.Packages.Count == 0) {
      return;
    }

    HashSet<string> kept = new(
        state.Packages
            .Where(p => p.Explicit
                && !GameSetup.IsGameId(p.Manifest.Id)
                && !GameSetup.IsLoaderRepository(p.Manifest.Id))
            .Select(p => NormalizeIdentity(Ids.Identity(p.Manifest.Id, p.Variant))),
        StringComparer.Ordinal);
    if (kept.Count == 0) {
      return;
    }

    IReadOnlyList<PlannedPackage> planned;
    try {
      using ((workspace.Host.Reporter as UserInteractionReporter)?.Mute()) {
        planned = await planAsync();
      }
    }
    catch (Exception ex) when (ex is not OperationCanceledException) {
      return;
    }

    List<string> leftOut = [
      .. planned
          .Where(p => p.Action == "uninstall"
              && kept.Contains(NormalizeIdentity(p.Identity)))
          .Select(p => p.Identity)
          .Distinct(StringComparer.Ordinal),
    ];
    if (leftOut.Count > 0) {
      await PromptLeftOutAsync(workspace, leftOut);
    }
  }

  internal static async Task ConfirmLeftOutAsync(
      LipWorkspace workspace,
      Func<Task<SetupPlan>> planAsync) {
    SetupPlan plan;
    try {
      using ((workspace.Host.Reporter as UserInteractionReporter)?.Mute()) {
        plan = await planAsync();
      }
    }
    catch (Exception ex) when (ex is not OperationCanceledException) {
      return;
    }

    if (plan.LeftOut.Count == 0) {
      return;
    }

    await PromptLeftOutAsync(workspace, plan.LeftOut);
  }

  private static async Task PromptLeftOutAsync(
      LipWorkspace workspace, IReadOnlyList<string> leftOut) {
    IUserInteraction ui = workspace.UserInteraction;
    string[] names = [.. leftOut.Select(GameSetup.Abbreviate)];
    string packages = string.Join(", ", names);
    await ui.PrintWarning(
        $"These packages have no version for the requested setup, so the setup uninstalls them: {packages}");
    string answer;
    try {
      answer = await ui.Ask("yes to uninstall them, or anything else to stop");
    }
    catch (CannotAskException ex) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          $"lip setup would uninstall {packages}, but cannot ask you to confirm it here. Uninstall"
          + $" them first with 'lip uninstall {string.Join(' ', names)}', then set up again.",
          ex);
    }

    if (!GameSetup.IsYes(answer)) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          "You did not confirm uninstalling the packages, so lip did not change the workspace.");
    }
  }

  private static string NormalizeIdentity(string identity) {
    int hash = identity.IndexOf('#');
    return hash < 0
        ? Ids.PackageKey(identity)
        : $"{Ids.PackageKey(identity[..hash])}#{identity[(hash + 1)..]}";
  }
}
