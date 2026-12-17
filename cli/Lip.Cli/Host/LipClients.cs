using System.IO.Abstractions;
using Lip.Cli.Infrastructure;
using Lip.Sdk;
using Lip.Sdk.Catalog;
using Lip.Sdk.Config;
using Lip.Sdk.CurseForge;
using Lip.Sdk.Engine;
using Lip.Sdk.Host;
using Lip.Sdk.PackageFile;

namespace Lip.Cli.Host;

/// Thin CLI host composition over lip-sdk(3) modules: holds HostServices, ConfigStore,
/// CatalogClient, CurseForgeClient, and opens Engine instances for a workspace.
public sealed class LipWorkspace {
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
    Catalog = Lip.Sdk.Catalog.Catalog.Open(
        new CatalogOptions("server", GameSetup.ServerPlatform), host);
    CurseForge = Lip.Sdk.CurseForge.CurseForge.Open(CurseForgeApiKey.Value, host);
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
        new EngineOptions("server", GameSetup.ServerPlatform, effectiveProxy),
        Host);
    return _engine;
  }

  /// Creates a new Engine for a fresh operation or preview-then-apply pair.
  public async Task<Engine> CreateFreshEngineAsync(CancellationToken cancellationToken = default) {
    string effectiveProxy = await EffectiveGithubProxyAsync(cancellationToken);
    return EngineFactory.Open(
        WorkspaceRoot,
        new EngineOptions("server", GameSetup.ServerPlatform, effectiveProxy),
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
}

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
            () => workspace ?? fileSystem.Directory.GetCurrentDirectory()));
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
  /// (prot/lip-setup.1.scd, "Setting up"; prot/lip-sdk.3.scd, "Workspace setup").
  public static async Task ConfirmLeftOutAsync(
      LipWorkspace workspace,
      Engine engine,
      SetupRequest request,
      CancellationToken cancellationToken) =>
      await ConfirmLeftOutAsync(
          workspace,
          () => engine.PlanSetupAsync(request, cancellationToken));

  internal static async Task ConfirmLeftOutAsync(
      LipWorkspace workspace,
      Func<Task<SetupPlan>> planAsync) {
    SetupPlan plan;
    try {
      plan = await planAsync();
    }
    catch (Exception ex) when (ex is not OperationCanceledException) {
      return;
    }

    if (plan.LeftOut.Count == 0) {
      return;
    }

    IUserInteraction ui = workspace.UserInteraction;
    string[] names = [.. plan.LeftOut.Select(GameSetup.Abbreviate)];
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
}
