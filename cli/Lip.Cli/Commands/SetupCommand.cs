using System.ComponentModel;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Sdk.Engine;
using Lip.Sdk.Versions;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Lip.Cli.Commands;

/// lip setup (protocol/lip-setup.1.scd).
public class SetupCommand(LipWorkspace workspace, IUserInteraction userInteraction)
    : AsyncCommand<SetupCommand.Settings> {
  private const string LoaderName = "levilamina";

  private readonly LipWorkspace _workspace = workspace;
  private readonly IUserInteraction _userInteraction = userInteraction;

  public class Settings : CommandSettings {
    [CommandOption("--game <VERSION>")]
    [Description("The version of the game (Minecraft Bedrock Dedicated Server), e.g. 1.21.0;"
        + " without it, the newest game, or with --loader the newest game that the loader fits")]
    public string? Game { get; init; }

    [CommandOption("--build <BUILD>")]
    [Description("The build of the server: windows (the default) or linux")]
    public string? Build { get; init; }

    [CommandOption("--loader <LOADER>")]
    [Description("The loader: levilamina (the newest version for the game) or"
        + " levilamina@<version>; without it, the game is set up without a loader")]
    public string? Loader { get; init; }

    [CommandOption("--no-loader")]
    [Description("Set up the game without a loader, as without --loader")]
    public bool NoLoader { get; init; }

    [CommandOption("--accept-eula")]
    [Description("Accept the Minecraft EULA and the Privacy Policy without being asked")]
    public bool AcceptEula { get; init; }

    [CommandOption("--accept-rosetta-license")]
    [Description("Accept the license of Rosetta 2 without being asked, when lip installs it"
        + " on a Mac with Apple silicon to run the server")]
    public bool AcceptRosettaLicense { get; init; }

    [CommandOption("--no-hooks")]
    [Description("Run no hook command of the packages")]
    public bool NoHooks { get; init; }

    [CommandOption("-y|--yes")]
    [Description("Run the hook commands of the packages without asking, also those you have not"
        + " let run before")]
    public bool Yes { get; init; }

    [CommandOption("-n|--dry-run")]
    [Description("Run without making any changes")]
    public bool DryRun { get; init; }

    public override ValidationResult Validate() {
      try {
        _ = Request();
        return ValidationResult.Success();
      }
      catch (FormatException ex) {
        return ValidationResult.Error(ex.Message);
      }
    }

    public SetupRequest Request() {
      if (Game is not null && Versions.Parse(Game) is null) {
        throw new FormatException(
            $"--game '{Game}' is not a version: write it like 1.21.0, without a leading 'v'.");
      }

      string build = Build switch {
        null or "windows" => "windows",
        "linux" => "linux",
        _ => throw new FormatException(
            $"--build '{Build}' is not a build: it is windows or linux."),
      };

      if (Loader is not null && NoLoader) {
        throw new FormatException("--loader and --no-loader cannot be given together.");
      }

      if (Loader is null) {
        return new SetupRequest(Game, build, Loader: false, null, []);
      }

      string[] parts = Loader.Split('@', 2);
      string? loaderVersion = null;
      if (!parts[0].Equals(LoaderName, StringComparison.OrdinalIgnoreCase)
          || (parts.Length == 2 && Versions.Parse(parts[1]) is null)) {
        throw new FormatException(
            $"--loader '{Loader}' is not a loader: it is levilamina, or levilamina@<version>"
            + " such as levilamina@1.0.0.");
      }

      if (parts.Length == 2) {
        loaderVersion = parts[1];
      }

      return new SetupRequest(Game, build, Loader: true, loaderVersion, []);
    }
  }

  public override async Task<int> ExecuteAsync(
      CommandContext context, Settings settings, CancellationToken cancellationToken) {
    SetupRequest request = settings.Request();
    LipClients.UseOptions(
        _workspace, settings.AcceptRosettaLicense, settings.Yes, GameConsent.License,
        settings.AcceptEula);
    Engine engine = await _workspace.OpenEngineAsync(cancellationToken);
    if (!settings.DryRun) {
      await LipClients.ConfirmLeftOutAsync(_workspace, engine, request, cancellationToken);
    }

    bool ignoreScripts = await _workspace.IgnoreScriptsAsync(settings.NoHooks, cancellationToken);
    using IDisposable? tx = settings.DryRun ? null : Invocation.Current.EnterTransaction();
    await engine.SetupAsync(
        request,
        new OperationOptions(settings.DryRun, ignoreScripts),
        cancellationToken);
    if (settings.DryRun) {
      await _userInteraction.PrintInfo("Dry run: nothing was changed.");
    } else {
      await _userInteraction.PrintSuccess(
          "The server is set up. Run it with 'lip run', or install mods with 'lip install'.");
    }

    return 0;
  }
}
