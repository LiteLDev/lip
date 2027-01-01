using Flurl.Http;
using Lip.Cli.Commands;
using Lip.Cli.Daemon;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Cli.Internal;
using Lip.Cli.Modules.Catalog;
using Lip.Cli.Servers;
using Lip.Cli.Tui;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Workspaces;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Lip.Cli;

/// Carries out a command (protocol/lip.1.scd) for the current invocation (Invocation).
public static class LipApp {
  public const string DaemonGroup = "daemon";

  public static bool RunsInDaemon(string[] args) =>
      args.Length > 0 && !args[0].StartsWith('-') && args[0] != DaemonGroup;

  public static async Task<int> RunInProcess(string[] args) {
    using IDisposable signals = Signals.Listen(Invocation.Process.Signal);
    return await Run(
        args, ConsoleProfile.CreateStandardOutput(), ConsoleProfile.CreateStandardError());
  }

  public static int RunInterface(
      ITerminal terminal,
      string workingDirectory,
      Language? clientLanguage,
      Action<string> farewell,
      DeepLink? link = null,
      string? openFile = null) {
    System.IO.Abstractions.FileSystem fileSystem = new();
    HostEnvironment environment = Invocation.Current.Environment.ForSdk;
    GithubProbe probe = new(async (url, token) => {
      using IFlurlResponse response = await CliHttp.Request(url, environment)
          .AllowAnyHttpStatus()
          .GetAsync(HttpCompletionOption.ResponseHeadersRead, token);
      return response.StatusCode;
    });
    return new App(new AppOptions {
      Terminal = terminal,
      CreateClient = (interaction, hookOutput, workspace) =>
          LipClients.Create(fileSystem, interaction, hookOutput, workspace),
      Catalog = Catalog.Open(new CatalogOptions("server", GameSetup.ServerPlatform), environment),
      ProbeGithub = async (proxy, token) =>
          await probe.Check(proxy, token) is null ? null : "Could not reach GitHub.",
      Version = DaemonProcess.Version,
      WorkingDirectory = workingDirectory,
      Link = link,
      OpenFile = openFile,
      Workspaces = WorkspaceList.InStateDirectory(fileSystem),
      Servers = ServerSessions.Shared,
      ClientLanguage = clientLanguage,
      DaemonStatus = DaemonStatus,
      Farewell = farewell,
    }).Run();
  }

  private static async Task<DaemonState?> DaemonStatus(CancellationToken cancellationToken) {
    DaemonEndpoint endpoint = DaemonEndpoint.ForCurrentUser();
    await using Stream? connection = await endpoint.TryConnect(cancellationToken);
    if (connection is null) {
      return null;
    }

    Welcome daemon = await DaemonStatusCommand.Client(endpoint).Greet(connection);
    return new DaemonState(daemon.Version, daemon.ProcessId, daemon.Commands);
  }

  public static async Task<int> Run(string[] args, IAnsiConsole output, IAnsiConsole error) {
    Invocation invocation = Invocation.Current;
    ConsoleUserInteraction userInteraction = new(error, invocation);
    LipWorkspace workspace = LipClients.Create(userInteraction);

    CommandApp app = new();
    app.Configure(config => {
      config.ConfigureConsole(output);
      config.Settings.Registrar.RegisterInstance(workspace);
      config.Settings.Registrar.RegisterInstance<IUserInteraction>(userInteraction);
      config.Settings.Registrar.RegisterInstance(new CommandOutput(invocation.Out, output));
      config.Settings.Registrar.RegisterInstance<ICommandInterceptor>(
          new UnexpectedArgumentsInterceptor());

      config.SetApplicationName("lip");
      config.SetApplicationVersion(DaemonProcess.Version);

      config.SetExceptionHandler((ex, resolver) =>
          ErrorReporter.Report(
              resolver?.Resolve(typeof(IRemainingArguments)) is IRemainingArguments remaining
                  ? UnexpectedArgumentsInterceptor.Find(remaining) ?? ex
                  : ex,
              args,
              invocation.IsCancellationRequested,
              error));

      config.AddBranch("cache", cache => {
        cache.SetDefaultCommand<MissingSubcommandCommand>();
        cache.AddCommand<CacheCleanCommand>("clean")
            .WithDescription("Cleans the local cache");
      });

      config.AddBranch("config", config => {
        config.SetDefaultCommand<MissingSubcommandCommand>();
        config.AddCommand<ConfigGetCommand>("get")
            .WithDescription("Gets a configuration value");
        config.AddCommand<ConfigSetCommand>("set")
            .WithDescription("Sets a configuration value");
        config.AddCommand<ConfigListCommand>("list")
            .WithDescription("Lists all configuration values");
        config.AddCommand<ConfigDeleteCommand>("delete")
            .WithDescription("Resets a configuration value to its default");
      });

      config.AddBranch(DaemonGroup, daemon => {
        daemon.SetDefaultCommand<MissingSubcommandCommand>();
        daemon.AddCommand<DaemonStatusCommand>("status")
            .WithDescription("Shows whether the daemon of lip runs");
        daemon.AddCommand<DaemonStopCommand>("stop")
            .WithDescription("Stops the daemon of lip");
      });

      config.AddBranch("pkg", pkg => {
        pkg.SetDefaultCommand<MissingSubcommandCommand>();
        pkg.AddCommand<PkgInitCommand>("init")
            .WithDescription("Creates a lip.toml for a new package");
        pkg.AddCommand<PkgMigrateCommand>("migrate")
            .WithDescription("Migrates the tooth.json in the current directory to lip.toml");
        pkg.AddCommand<PkgExportCommand>("export")
            .WithDescription("Exports the workspace as a modpack");
      });

      config.AddCommand<SetupCommand>("setup")
          .WithDescription("Sets up the game and the loader of the server");

      config.AddCommand<InstallCommand>("install")
          .WithDescription("Installs packages");

      config.AddCommand<ListCommand>("list")
          .WithDescription("Lists installed packages");

      config.AddCommand<RunCommand>("run")
          .WithDescription("Runs the server of the workspace");

      config.AddCommand<SelfUpdateCommand>("self-update")
          .WithDescription("Updates lip itself to its latest release");

      config.AddCommand<UninstallCommand>("uninstall")
          .WithDescription("Uninstalls packages");

      config.AddCommand<UpdateCommand>("update")
          .WithDescription("Updates packages");
    });

    if (UnexpectedArgumentsInterceptor.FindSeparator(args) is { } separatorError) {
      return ErrorReporter.Report(separatorError, args, cancelled: false, error);
    }

    if (UnexpectedArgumentsInterceptor.FindEmptyValue(args) is { } emptyValueError) {
      return ErrorReporter.Report(emptyValueError, args, cancelled: false, error);
    }

    try {
      return await app.RunAsync(args, invocation.Cancellation);
    }
    catch (Exception ex) {
      return ErrorReporter.Report(ex, args, invocation.IsCancellationRequested, error);
    }
  }
}
