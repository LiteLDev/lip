using System.ComponentModel;
using System.Text;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Cli.Modules.Modpack;
using Lip.Sdk;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Versions;
using Spectre.Console.Cli;

namespace Lip.Cli.Commands;

/// lip pkg export (protocol/lip-pkg.1.scd, "lip pkg export").
public class PkgExportCommand(LipWorkspace workspace, IUserInteraction userInteraction)
    : AsyncCommand<PkgExportCommand.Settings> {
  private readonly LipWorkspace _workspace = workspace;
  private readonly IUserInteraction _userInteraction = userInteraction;

  public class Settings : CommandSettings {
    [CommandArgument(0, "[FILE]")]
    [Description("The modpack file to write; by default <name>-<version>.mcmodpack here")]
    public string? File { get; init; }

    [CommandOption("--id <ID>")]
    [Description("The package id of the modpack; by default modpack.local/<folder name>")]
    public string? Id { get; init; }

    [CommandOption("--version <VERSION>")]
    [Description("The version of the modpack; by default 1.0.0")]
    public string? Version { get; init; }

    [CommandOption("--name <NAME>")]
    [Description("The name of the modpack; by default the name of the folder")]
    public string? Name { get; init; }

    [CommandOption("--no-worlds")]
    [Description("Leave the worlds out of the modpack")]
    public bool NoWorlds { get; init; }

    [CommandOption("-n|--dry-run")]
    [Description("Show what the modpack would share without writing it")]
    public bool DryRun { get; init; }
  }

  public override async Task<int> ExecuteAsync(
      CommandContext context, Settings settings, CancellationToken cancellationToken) {
    string root = _workspace.WorkspaceRoot;
    StateFile? state = PackageFile.ReadState(root);
    if (state?.Game is not { } recordedGame
        || Versions.ParseGame(recordedGame.Build) is not { } game) {
      throw new LipException(
          ErrorCodes.PkgGameVersionUnsupported,
          "This workspace has no game installed by lip, so a modpack of it cannot name the game"
          + " to set up.");
    }

    GameVersion effectiveGame = game with { BuildHint = recordedGame.BuildHint };
    ModpackPlan plan = await Modpack.PlanAsync(
        root, state, effectiveGame, cancellationToken: cancellationToken);
    string dirName = _workspace.FileSystem.Path.GetFileName(
        _workspace.FileSystem.Path.TrimEndingDirectorySeparator(root));
    string id = settings.Id ?? DefaultModpackId(dirName);
    string version = settings.Version ?? "1.0.0";
    string name = settings.Name ?? dirName;
    ModpackMeta meta = new(id, version, name, "");
    List<string> excluded = settings.NoWorlds
        ? [.. plan.Items.Where(i => i.Kind == Kind.World).Select(i => i.Id)]
        : [];
    string defaultFile = $"{id[(id.LastIndexOf('/') + 1)..]}-{version}.mcmodpack";
    string path = _workspace.FileSystem.Path.GetFullPath(
        _workspace.FileSystem.Path.Combine(root, settings.File ?? defaultFile));

    StringBuilder summary = new();
    List<ModpackItem> included = [.. plan.Items.Where(i => !excluded.Contains(i.Id))];
    summary.AppendLine($"Modpack {id} {version} ({included.Count} items):");
    foreach (ModpackItem item in included) {
      summary.AppendLine($"  [{item.Kind}] {item.Name}");
    }

    await _userInteraction.PrintInfo(summary.ToString().TrimEnd());

    if (!settings.DryRun) {
      await plan.WriteAsync(
          root, excluded, meta, path, cancellationToken: cancellationToken);
    }

    await _userInteraction.PrintSuccess(settings.DryRun
        ? $"Would write the modpack {path}."
        : $"Wrote the modpack {path}. Install it elsewhere with 'lip install <path to it>'.");
    return 0;
  }

  internal static string DefaultModpackId(string directoryName) {
    StringBuilder slug = new();
    foreach (char c in directoryName.ToLowerInvariant()) {
      if (c is (>= 'a' and <= 'z') or (>= '0' and <= '9')) {
        slug.Append(c);
      } else if (slug.Length > 0 && slug[^1] != '-') {
        slug.Append('-');
      }
    }

    string trimmed = slug.ToString().Trim('-');
    return "modpack.local/" + (trimmed.Length == 0 ? "modpack" : trimmed);
  }
}
