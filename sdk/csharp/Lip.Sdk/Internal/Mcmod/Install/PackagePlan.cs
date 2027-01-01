using System.Text.Json;
using Lip.Sdk.Internal.Sources;
using Lip.Sdk.Internal.Storage;

namespace Lip.Sdk.Internal.Mcmod.Install;

/// What installing or uninstalling one package does to the workspace, planned and checked before
/// anything changes (protocol/lip-workspace.7.scd, "Installing and uninstalling"). Name: the package
/// name, for messages. Root: the absolute workspace root, where scripts run. OwnedFiles: for an
/// install, the files the package owns afterwards (workspace-relative, '/'-separated) when the
/// workspace is as planned; hook commands may change which files matching preserve are kept, and
/// McmodInstaller.Apply returns the files it owns as it happened. Paths: how the paths of the
/// workspace are compared, for the environment of the operation.
internal sealed record PackagePlan(
    string Name,
    string Root,
    IReadOnlyList<string> OwnedFiles,
    IReadOnlyList<PlannedStep> Steps,
    WorkspacePaths Paths) {
  /// Per-asset-type opaque state produced by IAssetHandler.PlanInstallAsync (for install) or read
  /// from state.json (for uninstall).
  public IReadOnlyDictionary<string, JsonElement>? AssetData { get; init; }

  /// Distinct asset types declared by the package's selected entry.
  public IReadOnlyList<string> AssetTypes { get; init; } = [];

  /// Folded identities of installed packages whose files this package may override
  /// (strict transitive dependencies, protocol/lip-workspace.7.scd, "Installing and uninstalling").
  public IReadOnlySet<string> OverridableOwners { get; init; } = new HashSet<string>();

  /// The hooks of the entry of the package, whose hooks hash says whether the user confirmed
  /// them (protocol/lip-workspace.7.scd, "Confirming hook commands").
  public EntryHooks Hooks { get; init; } = new();

  /// The version of the package, for asking about its hook commands (HookConfirmation).
  public string Version { get; init; } = "";

  /// The absolute paths the plan writes or restores.
  public IEnumerable<string> WrittenPaths =>
      Steps.OfType<WriteStep>().Select(s => s.FullPath)
          .Concat(Steps.OfType<RestoreFileStep>().Select(s => s.FullPath));

  /// Whether the plan runs a hook command.
  public bool RunsHooks => Steps.OfType<ScriptStep>().Any(s => s.Commands.Count > 0);

  /// Whether the plan may change the workspace (protocol/lip-workspace.7.scd, "Terms"): it writes a
  /// file, restores an overridden file, deletes a file or a directory, or, when hook commands of
  /// the operation run (hooksRun), writes a file planned to be kept or deletes what they leave
  /// matching when it runs (protocol/lip-workspace.7.scd, "Atomicity" rule 4); without them the
  /// workspace stays as planned. Hook commands alone are no change.
  public bool MayChange(bool hooksRun) => Steps.Any(s => s switch {
    WriteStep w => hooksRun || !w.PlannedKeep,
    RestoreFileStep or DeleteFileStep or DeleteDirectoryStep => true,
    DeleteMatchesStep m => hooksRun && (m.OwnedFiles.Count > 0 || m.Purge.Count > 0),
    _ => false,
  });
}

/// The result of applying a PackagePlan: the workspace-relative files the package owns afterwards,
/// and any files of other installed packages that it overrode.
internal sealed record ApplyResult(
    IReadOnlyList<string> OwnedFiles,
    IReadOnlyList<FileOverride> Overrides);

/// One step of a package plan. Paths are absolute.
internal abstract record PlannedStep;

/// Runs the hook commands of a member of hooks (e.g. "pre_install") in turn, with the command
/// runner of the host (protocol/lip-workspace.7.scd, "Terms").
internal sealed record ScriptStep(string Stage, IReadOnlyList<string> Commands) : PlannedStep;

/// Writes the file of an archive, replacing what is there. Target is workspace-relative.
/// Preserve: the globs of preserve of the package; a file there when the step runs that matches
/// one is kept instead. PlannedKeep: whether the file is kept with the workspace as planned,
/// i.e. unless hook commands change it. Executable: whether the file written gets the mode 0755
/// when lip does not run on Windows (protocol/lip-package.7.scd, "The server"). Owned: whether the
/// package owns the file it writes. SkipIfExists: whether the write is skipped if the target
/// already exists.
internal sealed record WriteStep(
    string Target,
    string FullPath,
    ISource Source,
    string Key,
    IReadOnlyList<PathGlob> Preserve,
    bool PlannedKeep = false,
    bool Executable = false,
    bool Owned = true,
    bool SkipIfExists = false) : PlannedStep;

/// Restores a file that the package being uninstalled had overridden, from its saved copy under
/// .lip/overrides/&lt;Backup&gt;, returning ownership to Owner.
internal sealed record RestoreFileStep(
    string Target,
    string FullPath,
    string Owner,
    string Backup,
    bool Executable) : PlannedStep;

/// Deletes a file, if it still exists then.
internal sealed record DeleteFileStep(string FullPath) : PlannedStep;

/// Deletes a directory when the operation commits, if it is empty then.
internal sealed record DeleteDirectoryStep(string FullPath) : PlannedStep;

/// Deletes what uninstallation steps 2–4 match when it runs but the plan did not foresee, such as
/// files that hook commands created (protocol/lip-workspace.7.scd, "Atomicity" rule 4), and only
/// when a hook command of the operation ran before it: the owned
/// files not matching preserve, and the paths matching purge, except what another package owns
/// then. Paths are relative.
internal sealed record DeleteMatchesStep(
    IReadOnlyList<string> OwnedFiles, IReadOnlyList<PathGlob> Purge) : PlannedStep;
