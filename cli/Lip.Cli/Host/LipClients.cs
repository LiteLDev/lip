using System.IO.Abstractions;
using Lip.Cli.Infrastructure;
using Lip.Cli.Modules.Catalog;
using Lip.Cli.Modules.CurseForge;

namespace Lip.Cli.Host;

/// What the CLI uses for one workspace: the host and the client of the SDK (lip-sdk(3)), the
/// configuration, the catalogue and CurseForge.
public sealed class LipWorkspace {
  private readonly Func<Stream>? _hookOutput;
  private readonly LipEnvironment _environment = Invocation.Current.Environment;

  internal LipWorkspace(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      LipHost host,
      string workspaceRoot,
      ConfigStore configStore,
      Func<Stream>? hookOutput = null) {
    FileSystem = fileSystem;
    UserInteraction = userInteraction;
    Host = host;
    Lip = new LipClient(host);
    WorkspaceRoot = fileSystem.Path.GetFullPath(workspaceRoot);
    _hookOutput = hookOutput;
    ConfigStore = configStore;
    Catalog = Modules.Catalog.Catalog.Open(
        new CatalogOptions("server", GameSetup.ServerPlatform), host.Environment);
    CurseForge = Modules.CurseForge.CurseForge.Open(CurseForgeApiKey.Value, host.Environment);
  }

  public IFileSystem FileSystem { get; }

  public IUserInteraction UserInteraction { get; }

  /// The host without the configuration (ConfiguredHostAsync).
  public LipHost Host { get; }

  public string WorkspaceRoot { get; }

  public ConfigStore ConfigStore { get; }

  public CatalogClient Catalog { get; }

  public CurseForgeClient CurseForge { get; }

  /// The SDK for what follows no setting: reading what is installed, recovering and the cache.
  public LipClient Lip { get; }

  /// The SDK for an operation, or a preview and its operation, which follows the configuration as
  /// it is now.
  public async Task<LipClient> ConfiguredLipAsync(CancellationToken cancellationToken = default) =>
      new(await ConfiguredHostAsync(cancellationToken));

  /// The host with the settings that the SDK follows, as the user configuration is now.
  public async Task<LipHost> ConfiguredHostAsync(
      CancellationToken cancellationToken = default) {
    IReadOnlyList<Setting> settings = await ConfigStore.ListAsync(Scope.User, cancellationToken);
    string? Value(string key) => settings.Single(setting => setting.Key == key).Value;
    return Host with {
      Config = new HostConfig(
          Value(ConfigKeys.GithubProxy) ?? AutomaticGithubProxy() ?? "",
          IgnoreScripts: Value(ConfigKeys.RunHooks) == "false"),
    };
  }

  public async Task<string?> ConfiguredGithubProxyAsync(CancellationToken cancellationToken = default) =>
      await ConfigStore.GetAsync(Scope.User, ConfigKeys.GithubProxy, cancellationToken);

  public string? AutomaticGithubProxy() => _environment.AutomaticGithubProxy();

  public async Task<string?> LanguageAsync(CancellationToken cancellationToken = default) =>
      await ConfigStore.GetAsync(Scope.User, ConfigKeys.Language, cancellationToken);

  public LipWorkspace WithUserInteraction(IUserInteraction ui) =>
      LipClients.Create(FileSystem, ui, _hookOutput, WorkspaceRoot);

  public StateFile? ReadState() => LipClient.ReadState(WorkspaceRoot);

  /// The game and the packages of the workspace, as LipClient.GameAsync and LipClient.PackagesAsync
  /// tell them, and the state file when withState asks for it. When lip provides the game, one
  /// read of the state file gives all of them, and the packages leave out the game.
  internal async Task<InstalledState> ReadInstalledAsync(
      bool withState = false, CancellationToken cancellationToken = default) {
    cancellationToken.ThrowIfCancellationRequested();
    if (Host.GameProvider is BdsGameProvider && ReadStateOrNull() is {
      Side: "server", Platform: GameSetup.ServerPlatform
    } state) {
      return new InstalledState(
          BdsGameProvider.GameOf(state),
          [.. state.Packages.Select(p => new InstalledPackage(
              LipClient.Identity(p.Manifest.Id, p.Variant), p.Manifest.Id, p.Variant,
              p.Manifest.Version, p.Manifest.Info?.Name, p.Manifest.Info?.Description,
              p.Manifest.Info?.Logo, p.Manifest.Info?.Tags ?? [], p.Explicit, p.Ref ?? "",
              p.Files, p.AssetData))],
          state);
    }

    // Without a state file, with one that the SDK refuses, or with another game provider,
    // the SDK tells.
    GameVersion? game = await Lip.GameAsync(WorkspaceRoot, cancellationToken);
    IReadOnlyList<InstalledPackage> packages =
        await Lip.PackagesAsync(WorkspaceRoot, cancellationToken);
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

/// Composes the host and the LipWorkspace for the current Invocation.
public static class LipClients {
  /// The workspaces of lip: those of the server on win-x64.
  public static HostProfile Profile { get; } = new(
      "server", GameSetup.ServerPlatform, ProtectedDirs: [CliAssetHandler.ModsDirectory]);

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
    LipEnvironment system = invocation.Environment;
    HostEnvironment environment = system.ForSdk;
    ConfigStore config = new(
        fileSystem, userInteraction, LipDirectories.ConfigOf(invocation),
        fileSystem.Path.GetFullPath(root));
    WorkspaceSystemPreparer systemPreparer = new(fileSystem, userInteraction, config);
    CatalogClient catalog = Catalog.Open(
        new CatalogOptions("server", GameSetup.ServerPlatform),
        environment);
    LipHost host = new(
        environment,
        Profile,
        GameProvider: new BdsGameProvider(
            fileSystem,
            userInteraction,
            new FileDownloader(userInteraction, environment: environment),
            systemPreparer,
            catalog: catalog),
        CommandRunner: new CommandRunner(hookOutput),
        Reporter: new UserInteractionReporter(userInteraction),
        Confirmer: new UserInteractionConfirmer(userInteraction, systemPreparer, () => root),
        AssetHandler: new CliAssetHandler(fileSystem, environment.CacheDir),
        SourceProvider: new CliSourceProvider(fileSystem, environment, CurseForgeApiKey.Value));
    return new LipWorkspace(fileSystem, userInteraction, host, root, config, hookOutput);
  }

  public static void UseOptions(
      LipWorkspace workspace,
      bool acceptRosettaLicense,
      bool assumeYes,
      GameConsent game = GameConsent.Never,
      bool acceptEula = false,
      bool dryRun = false) {
    workspace.ConfigStore.DryRun = dryRun;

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

  /// Before lip carries out a setup, confirms any left-out packages from LipClient.PlanSetupAsync
  /// (protocol/lip-setup.1.scd, "Setting up"; protocol/lip-sdk.3.scd, "Workspace setup").
  /// Nothing is planned when the workspace has no package that a setup could leave out.
  public static async Task ConfirmLeftOutAsync(
      LipWorkspace workspace,
      LipClient lip,
      SetupRequest request,
      CancellationToken cancellationToken) {
    if (!MayLeaveOut(workspace)) {
      return;
    }

    await ConfirmLeftOutAsync(
        workspace,
        () => lip.PlanSetupAsync(workspace.WorkspaceRoot, request, cancellationToken));
  }

  /// Whether a setup could leave out a package: an explicitly installed one other than the
  /// loader. Assumed when the state file cannot be read, is yet to be recovered, or is to be
  /// derived from a tooth_lock.json (protocol/lip-compatibility.7.scd, "tooth_lock.json").
  private static bool MayLeaveOut(LipWorkspace workspace) {
    IFileSystem fs = workspace.FileSystem;
    bool Exists(string file) => fs.File.Exists(fs.Path.Join(workspace.WorkspaceRoot, file));
    if (Exists(LipClient.JournalFileName)) {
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
      LipClient lip,
      IReadOnlyList<string> packages,
      bool update,
      CancellationToken cancellationToken) =>
      ConfirmLeftOutForPlanAsync(
          workspace,
          workspace.ReadState(),
          () => lip.PlanAsync(workspace.WorkspaceRoot, packages, update, cancellationToken));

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
            .Select(p => NormalizeIdentity(LipClient.Identity(p.Manifest.Id, p.Variant))),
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
        ? LipClient.PackageKey(identity)
        : $"{LipClient.PackageKey(identity[..hash])}#{identity[(hash + 1)..]}";
  }
}
