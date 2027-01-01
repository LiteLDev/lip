using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Abstractions;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Mcmod.Compat;
using Lip.Sdk.Internal.Sources;
using Lip.Sdk.Internal.Storage;

namespace Lip.Sdk.Internal.Mcmod.Install;

/// Thrown when installing or uninstalling a package fails (protocol/lip-workspace.7.scd, "Installing
/// and uninstalling"). Failures detected while planning leave the workspace untouched.
internal class McmodInstallException(
    string message, Exception? inner = null, string code = ErrorCodes.PkgOperationFailed)
    : LipException(code, message, inner);

/// Thrown when an asset of a package cannot be obtained (protocol/lip-workspace.7.scd, "Installing
/// and uninstalling" step 2). Name and Version: the package, as messages name it. IssuesUrl:
/// where to report a problem of the package to its author, when known.
internal class AssetUnavailableException(string message, Exception inner, Candidate candidate)
    : McmodInstallException(message, inner, ErrorCodes.PkgDownloadFailed) {
  public string Name { get; } = PackageDisplay.Name(candidate);

  public string Version { get; } = candidate.Package.Version.ToString();

  public string? IssuesUrl { get; } = PackageDisplay.IssuesUrl(candidate);
}

/// Thrown when a path of the workspace names more than one existing file or directory, its paths
/// being case-insensitive (protocol/lip-workspace.7.scd, "Environment and layout"). Names: the names
/// of those files or directories, which equal each other ignoring case.
internal class AmbiguousPathException(string path, IReadOnlyList<string> names)
    : McmodInstallException(
        $"'{path}' names more than one file or directory of the workspace"
        + $" ({string.Join(", ", names.Select(n => $"'{n}'"))}) to the programs that Wine runs for"
        + " a Windows platform, as they ignore case. Rename or merge them, then try again.",
        code: ErrorCodes.PkgFileConflict);

/// Installs and uninstalls packages (protocol/lip-workspace.7.scd, "Installing and uninstalling").
///
/// Built-in asset types are ONLY "self" and "zip" (carrying out their placements). Any other asset
/// type is delegated to IAssetHandler (protocol/lip-sdk.3.scd, "Host interfaces"); if no handler
/// is configured or Handles returns false, planning fails early with ERR_PKG_UNSUPPORTED_ASSET.
///
/// Protected directories (HostProfile.ProtectedDirs) are never deleted by purge or
/// empty-directory cleanup. .lip, where lip keeps the lock, is never written, deleted or matched.
internal partial class McmodInstaller(
    IFileSystem fileSystem,
    ICommandRunner? commandRunner,
    IUserInteraction userInteraction,
    IReporter? reporter = null,
    IAssetHandler? assetHandler = null) {
  private readonly IFileSystem _fs = fileSystem;
  private readonly ICommandRunner? _commandRunner = commandRunner;
  private readonly IUserInteraction _ui = userInteraction;
  private readonly IReporter _reporter = reporter ?? HostContext.NullReporter;
  private readonly IAssetHandler? _assetHandler = assetHandler;

  /// Whether the file system of each workspace root ignores case (IgnoresCase), once known.
  private readonly ConcurrentDictionary<string, bool> _ignoresCase = new(StringComparer.Ordinal);

  /// Plans installing the package into the workspace as the view shows it, and adds the planned
  /// writes to the view. Fetches the archive and the assets (a dry run reports the plan too).
  /// Throws McmodInstallException when the package cannot be installed, e.g. when an asset type is
  /// unsupported or a file is owned by another installed package.
  public async Task<PackagePlan> PlanInstall(
      Candidate candidate,
      InstallContext context,
      WorkspaceView view,
      CancellationToken cancellationToken = default) {
    Package package = candidate.Package;
    PackageEntry entry = package.Entry;
    string name = package.Identity;
    string label = Label(package);
    string root = _fs.Path.GetFullPath(context.WorkspaceRoot);
    WorkspacePaths paths = WorkspacePaths.For(context.Environment, context.ProtectedDirs);
    RunTrace.Write("install", $"Planning to install {label} from {candidate.Source}"
        + $" into {root} ({candidate.Assets.Count} assets)");

    CheckAssetTypes(package);

    // Every asset is obtained before anything is written or run.
    List<(string Mount, ISource Source)> mounts = [];
    for (int i = 0; i < candidate.Assets.Count; i++) {
      try {
        mounts.Add((Mount(i), await candidate.Assets[i].Open()));
      }
      catch (ArchiveUnavailableException ex) {
        throw new AssetUnavailableException(
            $"Cannot install {label}: lip could not obtain asset {i}"
            + $" ({DescribeAsset(entry, i)}) of the package, so nothing was changed.",
            ex,
            candidate);
      }
    }

    MountSource source = new(mounts);
    (List<InternalPlannedWrite> plan, Dictionary<string, JsonElement> assetData) =
        await Plan(candidate, source, mounts, root, context, view, paths, cancellationToken);
    foreach (InternalPlannedWrite write in plan) {
      if (!write.Keep) {
        view.AddFile(write.FullPath);
      }
    }

    // Whether a file matching preserve is kept is decided when it is written, after the hook
    // commands before it (protocol/lip-workspace.7.scd, "Installing and uninstalling"); the plan
    // expects the workspace as it is.
    RunTrace.Write("install", $"{name}: {plan.Count(w => !w.Keep)} files to write,"
        + $" {plan.Count(w => w.Keep)} existing files to keep");

    if (context.DryRun) {
      // The caller tells the user what the package would install; the files are for the trace.
      foreach (InternalPlannedWrite write in plan) {
        RunTrace.Write("install", write.Keep
            ? $"Would keep {write.Target}"
            : $"Would write {write.Target}");
      }
    } else {
      // Fetch content now, so that a fetch failure changes nothing. A file expected to be kept
      // is fetched too: it is written when a hook command deleted it.
      try {
        await source.Prefetch(
            plan.Where(w => w.Source == source).Select(w => w.SourceKey).Distinct());
      }
      catch (Exception ex) when (ex is not OperationCanceledException) {
        throw new McmodInstallException(
            $"Cannot install {label}: lip could not get the files of the package, so"
            + " nothing was changed.",
            ex);
      }
    }

    // pre_install, the writes, post_install.
    List<PlannedStep> steps = [];
    if (entry.Hooks.PreInstall.Count > 0) {
      steps.Add(new ScriptStep("pre_install", entry.Hooks.PreInstall));
    }

    steps.AddRange(plan.Select(w => new WriteStep(
        w.Target, w.FullPath, w.Source, w.SourceKey, entry.PreserveFiles, w.Keep, false,
        w.Owned, w.SkipIfExists)));
    if (entry.Hooks.PostInstall.Count > 0) {
      steps.Add(new ScriptStep("post_install", entry.Hooks.PostInstall));
    }

    return new PackagePlan(name, root, OwnedFiles(plan), steps, paths) {
      Hooks = entry.Hooks,
      AssetData = assetData.Count > 0 ? assetData : null,
      AssetTypes = [.. entry.Assets.Select(a => a.Type.ToToml()).Distinct(StringComparer.Ordinal)],
      OverridableOwners = context.OverridableOwners ?? new HashSet<string>(),
    };
  }

  /// The files of an asset that installing a package will likely read, for fetching them ahead:
  /// those that its placements name, or the file embedded in it. Reads nothing.
  internal static List<string> LikelyKeys(EntryAsset asset, ISource source) {
    List<string> keys = [];
    if (!asset.IsBuiltIn) {
      return keys;
    }

    List<(string Path, string Key)> files = [.. source.Keys.Select(k => (k, k))];
    if (asset.Type == AssetType.Self) {
      string packageFile = files.Any(f => f.Path == PackageFormat.FileName)
          ? PackageFormat.FileName
          : ToothCompat.ToothFileName;
      files.RemoveAll(f => f.Path == packageFile);
    }

    foreach (EntryPlacement placement in asset.Placements) {
      try {
        PlanPlacement("", 0, placement, files, (_, key) => keys.Add(key));
      }
      catch (McmodInstallException) {
        // Reported when the package is planned.
      }
    }

    return keys;
  }

  /// Fails early with ERR_PKG_UNSUPPORTED_ASSET before downloading or writing anything if any
  /// non-built-in asset type is not handled by the host's IAssetHandler.
  private void CheckAssetTypes(Package package) {
    IReadOnlyList<EntryAsset> assets = package.Entry.Assets;
    for (int i = 0; i < assets.Count; i++) {
      if (!assets[i].IsBuiltIn) {
        string assetType = assets[i].Type.ToToml();
        if (_assetHandler is null || !_assetHandler.Handles(assetType)) {
          throw new LipException(
              ErrorCodes.PkgUnsupportedAsset,
              $"Cannot install {Label(package)}: asset {i} has type \"{assetType}\", which is not"
              + " handled by the host's AssetHandler.");
        }
      }
    }
  }

  /// What a plan tells of installing a package (protocol/lip-sdk.3.scd, "Planning"): its hook
  /// commands, once its asset types are known to be supported. No asset is obtained and no file
  /// is checked.
  public PackagePlan PreviewInstall(Candidate candidate, string root, WorkspacePaths paths) {
    CheckAssetTypes(candidate.Package);
    EntryHooks hooks = candidate.Package.Entry.Hooks;
    return Preview(candidate.Package.Identity, root, paths, hooks,
        new ScriptStep("pre_install", hooks.PreInstall),
        new ScriptStep("post_install", hooks.PostInstall));
  }

  /// What a plan tells of uninstalling a package: its hook commands.
  public PackagePlan PreviewUninstall(
      LockedPackage package, string root, LipEnvironment environment, WorkspacePaths paths) {
    EntryHooks hooks = LockedEntry(package, environment).Hooks;
    return Preview(package.Identity, root, paths, hooks,
        new ScriptStep("pre_uninstall", hooks.PreUninstall),
        new ScriptStep("post_uninstall", hooks.PostUninstall));
  }

  private PackagePlan Preview(
      string name, string root, WorkspacePaths paths, EntryHooks hooks, params ScriptStep[] steps) =>
      new(name, _fs.Path.GetFullPath(root), [],
          [.. steps.Where(s => s.Commands.Count > 0)], paths) { Hooks = hooks };

  /// Plans uninstalling the package from the workspace as the view shows it, and adds the
  /// planned deletions to the view. A dry run reports the plan.
  public Task<PackagePlan> PlanUninstall(
      LockedPackage package, InstallContext context, WorkspaceView view) {
    PackageEntry entry = LockedEntry(package, context.Environment);
    string root = _fs.Path.GetFullPath(context.WorkspaceRoot);
    WorkspacePaths paths = WorkspacePaths.For(context.Environment, context.ProtectedDirs);
    RunTrace.Write("install", $"Planning to uninstall {package.Identity} {package.Version}"
        + $" from {root} ({package.Files.Count} owned files recorded)");

    // The paths to delete are planned against the workspace before pre_uninstall runs; a
    // DeleteMatchesStep deletes what matches only after hook commands ran. Each deletion is
    // checked again against the owners when it is carried out (Apply).
    FileOwners activeOwners = context.Owners
        ?? Owners(root, context.Lock.Packages, context.Environment);
    bool IsOwnedByAnother(string path) =>
        activeOwners.OwnerOf(path) is string owner
        && !PackageNames.AreEqual(owner, package.Identity);

    SpellingCache names = new(_fs);
    Dictionary<string, FileOverride> overrideByPath = new(paths.Comparer);
    if (package.Overrides is not null) {
      foreach (FileOverride item in package.Overrides) {
        string normalized = NormalizeRelative(item.Path);
        string resolved = LongName(root, normalized, paths, names) ?? normalized;
        overrideByPath[resolved] = item;
      }
    }

    // 2. Owned files not matching preserve_files: restore overridden files, delete the rest.
    List<string> files = [];
    HashSet<string> fileSet = new(paths.Comparer);
    List<(string Path, FileOverride Override)> restores = [];
    HashSet<string> restoreSet = new(paths.Comparer);
    List<string> ownedToDelete = [];
    foreach (string recorded in package.Files.Select(NormalizeRelative)) {
      // A path whose long name cannot be read is not deleted: it might name .lip.
      string file = LongName(root, recorded, paths, names) ?? "";
      if (!IsSafeRelativePath(file) || paths.IsLipPath(file)
          || IsOwnedByAnother(file)) {
        RunTrace.Write("install", $"{package.Identity}: not deleting {recorded}: it is not a"
            + " safe workspace path, is inside .lip, or another package owns it");
        continue;
      }
      if (MatchesAny(entry.PreserveFiles, file, paths)) {
        RunTrace.Write("install", $"{package.Identity}: keeping {file} (preserve_files)");
        continue;
      }
      if (overrideByPath.TryGetValue(file, out FileOverride? overrode)) {
        if (restoreSet.Add(file)) {
          restores.Add((file, overrode));
        }
        continue;
      }
      ownedToDelete.Add(file);
      if (view.FileExists(ToFullPath(root, file)) && fileSet.Add(file)) {
        files.Add(file);
      }
    }

    // 3. Paths matching remove_files that no other package owns.
    List<string> directories = [];
    HashSet<string> directorySet = new(paths.Comparer);
    foreach (PathGlob glob in entry.RemoveFiles) {
      foreach ((string path, bool isDirectory) in EnumerateMatches(root, glob, view, paths)) {
        if (isDirectory) {
          if (!paths.IsProtectedDirectory(path) && directorySet.Add(path)) {
            directories.Add(path);
          }
        } else if (!IsOwnedByAnother(path) && !restoreSet.Contains(path) && fileSet.Add(path)) {
          files.Add(path);
        }
      }
    }

    if (context.DryRun) {
      // The caller tells the user what the package would uninstall; the files are for the trace.
      foreach ((string file, FileOverride overrode) in restores) {
        RunTrace.Write("install", $"Would restore {file} (owned by {overrode.Owner})");
      }
      foreach (string file in files) {
        RunTrace.Write("install", $"Would delete {file}");
      }
      foreach (string directory in directories) {
        RunTrace.Write("install", $"Would delete {directory}/ (if empty after deletion)");
      }
    }

    List<PlannedStep> steps = [];
    if (entry.Hooks.PreUninstall.Count > 0) {
      steps.Add(new ScriptStep("pre_uninstall", entry.Hooks.PreUninstall));
    }

    foreach ((string file, FileOverride overrode) in restores) {
      string full = ToFullPath(root, file);
      if (!view.FileExists(full) && _fs.File.Exists(_fs.Path.Join(
          root, LockStore.LipDirectory, LockStore.OverridesDirectory, overrode.Backup))) {
        view.AddFile(full);
      }

      steps.Add(new RestoreFileStep(file, full, overrode.Owner, overrode.Backup, overrode.Executable));
    }

    foreach (string file in files) {
      string full = ToFullPath(root, file);
      view.DeleteFile(full);
      steps.Add(new DeleteFileStep(full));
    }

    // Directory patterns delete whole directories, except what other packages own. Deepest
    // first, so that a matched directory containing matched directories empties bottom-up.
    HashSet<string> scheduled = new(paths.Comparer);
    foreach (string directory in directories.OrderByDescending(d => d.Count(c => c == '/'))) {
      string full = ToFullPath(root, directory);
      if (view.DirectoryExists(full) && view.IsEmpty(full)) {
        view.DeleteDirectory(full);
        scheduled.Add(full);
        steps.Add(new DeleteDirectoryStep(full));
      }
    }

    // 4. Directories that became empty because of the deletions above. Deepest first, so that
    // each directory is checked once, after everything below it.
    HashSet<string> checkedDirectories = new(paths.Comparer);
    IEnumerable<string> parents = files.Concat(directories)
        .Select(path => _fs.Path.GetDirectoryName(ToFullPath(root, path)))
        .OfType<string>()
        .Distinct(paths.Comparer)
        .OrderByDescending(dir => dir.Count(c => c == _fs.Path.DirectorySeparatorChar));
    foreach (string parent in parents) {
      for (string? dir = parent;
          dir is not null && IsInside(root, dir) && checkedDirectories.Add(dir);
          dir = _fs.Path.GetDirectoryName(dir)) {
        string relative = _fs.Path.GetRelativePath(root, dir)
            .Replace(_fs.Path.DirectorySeparatorChar, '/');
        if (!view.DirectoryExists(dir) || !view.IsEmpty(dir)
            || paths.IsProtectedDirectory(relative)) {
          break;
        }

        view.DeleteDirectory(dir);
        scheduled.Add(dir);
        steps.Add(new DeleteDirectoryStep(dir));
      }
    }

    // Matched directories that are not empty yet, and their ancestors, are deleted at commit if
    // a later step of the operation empties them.
    HashSet<string> later = new(paths.Comparer);
    foreach (string directory in directories) {
      for (string? dir = ToFullPath(root, directory);
          dir is not null && IsInside(root, dir) && later.Add(dir);
          dir = _fs.Path.GetDirectoryName(dir)) {
        string relative = _fs.Path.GetRelativePath(root, dir)
            .Replace(_fs.Path.DirectorySeparatorChar, '/');
        if (paths.IsProtectedDirectory(relative)) {
          break;
        }

        if (!scheduled.Contains(dir) && _fs.Directory.Exists(dir)) {
          steps.Add(new DeleteDirectoryStep(dir));
        }
      }
    }

    steps.Add(new DeleteMatchesStep(ownedToDelete, entry.RemoveFiles));

    if (entry.Hooks.PostUninstall.Count > 0) {
      steps.Add(new ScriptStep("post_uninstall", entry.Hooks.PostUninstall));
    }

    RunTrace.Write("install", $"{package.Identity}: {files.Count} files and"
        + $" {steps.OfType<DeleteDirectoryStep>().Count()} directories to delete");
    return Task.FromResult(new PackagePlan(package.Identity, root, [], steps, paths) {
      Hooks = entry.Hooks,
      AssetData = package.AssetData,
      AssetTypes = [.. entry.Assets.Select(a => a.Type.ToToml()).Distinct(StringComparer.Ordinal)],
    });
  }

  /// Runs the steps of a plan, making every file change through the transaction, and returns the
  /// files the package owns afterwards and any files of other packages it overrode
  /// (workspace-relative, '/'-separated; none for an uninstall). Each write is checked against
  /// the write rules as the workspace and owners are then (protocol/lip-workspace.7.scd, "Installing
  /// and uninstalling"), and adds the file it writes to owners; a file that another package owns
  /// then is not deleted. Throws McmodInstallException when a step fails; the caller rolls the
  /// transaction back.
  public async Task<ApplyResult> Apply(
      PackagePlan plan,
      WorkspaceTransaction transaction,
      FileOwners owners,
      CancellationToken cancellationToken) {
    RunTrace.Write("install", $"Applying the plan of {plan.Name} ({plan.Steps.Count} steps)");
    WorkspacePaths paths = plan.Paths;
    List<string> owned = [];
    HashSet<string> ownedSet = new(paths.Comparer);
    List<FileOverride> overrides = [];
    SpellingCache names = new(_fs);
    WriteBatch batch = new(transaction, plan.Name, cancellationToken);
    try {
      await ApplySteps(plan, transaction, owners, owned, ownedSet, overrides, names, batch,
          cancellationToken);
      await batch.Flush();
    }
    catch (Exception ex) when (batch.Count > 0 && ex is not OperationCanceledException) {
      // A failure of an earlier write comes first, as when files are written one by one.
      await batch.Flush();
      throw;
    }
    finally {
      batch.Dispose();
    }

    return new ApplyResult(owned, overrides);
  }

  private async Task ApplySteps(
      PackagePlan plan,
      WorkspaceTransaction transaction,
      FileOwners owners,
      List<string> owned,
      HashSet<string> ownedSet,
      List<FileOverride> overrides,
      SpellingCache names,
      WriteBatch batch,
      CancellationToken cancellationToken) {
    WorkspacePaths paths = plan.Paths;
    foreach (PlannedStep step in plan.Steps) {
      if (step is not WriteStep) {
        // Hook commands and every other step see the files written before them.
        await batch.Flush();
        names.Clear();
      }
      cancellationToken.ThrowIfCancellationRequested();
      switch (step) {
        case ScriptStep script:
          if (script.Commands.Count > 0) {
            // A hook command runs only once the journal exists (protocol/lip-workspace.7.scd,
            // "Carrying out an operation").
            transaction.Begin();
          }

          await RunScripts(plan.Name, script.Stage, script.Commands, plan.Root);
          if (script.Commands.Count > 0) {
            transaction.HookRuns();
          }

          break;
        case WriteStep write: {
            if (batch.Count > 0 && (batch.Full || batch.Overlaps(write.Target)
                || write.Target.Contains('~') || write.SkipIfExists
                || MatchesAny(write.Preserve, write.Target, paths)
                || (owners.OwnerOf(write.Target) is string before
                    && !PackageNames.AreEqual(before, plan.Name)))) {
              await batch.Flush();
            }

            // The write rules see the target by its long names as the workspace is now: a
            // directory that an earlier write or a hook command created can give a short name in
            // it a meaning it did not have when the plan was made (protocol/lip-workspace.7.scd,
            // "Installing and uninstalling").
            string target = LongName(plan.Root, write.Target, paths, names)
                ?? throw new McmodInstallException(
                    $"Cannot install {plan.Name}: lip cannot tell which file '{write.Target}'"
                    + " names, as it cannot read the long name of a short name in it, so it"
                    + " does not write it.");
            if (paths.IsLipPath(target)) {
              throw new McmodInstallException(
                  $"Cannot install {plan.Name}: it writes '{target}', inside"
                  + $" {LockStore.LipDirectory}, which is reserved for lip. Report this to the"
                  + " author of the package.");
            }
            string full = ToFullPath(plan.Root, target);
            string? overriddenOwner = null;
            if (write.Owned && owners.OwnerOf(target) is string owner
                && !PackageNames.AreEqual(owner, plan.Name)) {
              if (!plan.OverridableOwners.Contains(PackageNames.Fold(owner))) {
                throw new McmodInstallException(
                    $"Cannot install {plan.Name}: it writes '{target}', which belongs to {owner}."
                    + " Uninstall one of the packages first, or ask the authors of the packages to"
                    + " resolve the conflict.",
                    code: ErrorCodes.PkgFileConflict);
              }

              overriddenOwner = owner;
            }

            // An existing file with SkipIfExists, or matching preserve (unless overriding another
            // package's file), is kept (protocol/lip-workspace.7.scd, "Installing and uninstalling").
            if (write.SkipIfExists && _fs.File.Exists(full)) {
              RunTrace.Write("install", $"{plan.Name}: keeping the existing {target} (skip_if_exists)");
              break;
            }

            if (overriddenOwner is null && MatchesAny(write.Preserve, target, paths)
                && _fs.File.Exists(full)) {
              RunTrace.Write("install", $"{plan.Name}: keeping the existing {target} (preserve)");
              break;
            }

            if (overriddenOwner is not null && _fs.File.Exists(full)) {
              FileOverride saved = await SaveOverrideBackup(
                  plan.Root, target, full, overriddenOwner, cancellationToken);
              overrides.RemoveAll(o => paths.AreEqual(o.Path, target));
              overrides.Add(saved);
              RunTrace.Write("install",
                  $"{plan.Name}: overriding {target} (owned by {overriddenOwner},"
                  + $" backup {saved.Backup})");
            }

            bool batched = batch.Enabled && overriddenOwner is null && !target.Contains('~')
                && ReadsSideBySide(write.Source, write.Key);
            if (!batched) {
              await batch.Flush();
            }

            try {
              if (batched) {
                batch.Add(target, full, await write.Source.OpenRead(write.Key), write.Executable);
              } else {
                await using Stream content = await write.Source.OpenRead(write.Key);
                await transaction.WriteFile(full, content, cancellationToken, write.Executable);
              }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) {
              throw new McmodInstallException(
                  $"Cannot install {plan.Name}: lip cannot write '{target}'.", ex,
                  ErrorCodes.PkgOperationFailed);
            }

            names.Written(plan.Root, target);

            // The files of a world are owned by no package.
            if (!write.Owned) {
              break;
            }

            owners.Add(target, plan.Name);
            if (ownedSet.Add(target)) {
              owned.Add(target);
            }
            break;
          }
        case RestoreFileStep restore: {
            if (OwnedByAnother(plan, owners, restore.FullPath)) {
              break;
            }

            string backupPath = _fs.Path.Join(
                plan.Root, LockStore.LipDirectory, LockStore.OverridesDirectory, restore.Backup);
            try {
              if (_fs.File.Exists(backupPath)) {
                await using Stream backup = _fs.File.OpenRead(backupPath);
                await transaction.WriteFile(
                    restore.FullPath, backup, cancellationToken, restore.Executable);
                RunTrace.Write("install",
                    $"{plan.Name}: restored {restore.Target} for {restore.Owner}"
                    + $" from backup {restore.Backup}");
              } else {
                RunTrace.Write("install",
                    $"{plan.Name}: override backup {restore.Backup} for {restore.Target} is"
                    + " missing; deleting overridden file");
                if (_fs.File.Exists(restore.FullPath)) {
                  transaction.DeleteFile(restore.FullPath);
                }
              }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) {
              throw new McmodInstallException(
                  $"Cannot uninstall {plan.Name}: lip cannot restore '{restore.Target}'.", ex,
                  ErrorCodes.PkgOperationFailed);
            }

            owners.Release(restore.Target, plan.Name);
            break;
          }
        case DeleteFileStep delete:
          try {
            // An earlier package of the operation may own it now, and a hook command may have
            // deleted it.
            if (OwnedByAnother(plan, owners, delete.FullPath)) {
              break;
            }
            if (_fs.File.Exists(delete.FullPath)) {
              transaction.DeleteFile(delete.FullPath);
            } else {
              RunTrace.Write("install", $"{plan.Name}: {delete.FullPath} is already gone");
            }
          }
          catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            throw new McmodInstallException(
                $"Cannot uninstall {plan.Name}: lip cannot delete"
                + $" '{WorkspaceErrors.Show(_fs, plan.Root, delete.FullPath)}'.",
                ex,
                ErrorCodes.PkgOperationFailed);
          }

          break;
        case DeleteDirectoryStep directory:
          try {
            transaction.DeleteDirectoryOnCommit(directory.FullPath);
          }
          catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            throw new McmodInstallException(
                $"Cannot uninstall {plan.Name}: lip cannot record that it deletes the directory"
                + $" '{WorkspaceErrors.Show(_fs, plan.Root, directory.FullPath)}'.",
                ex,
                ErrorCodes.PkgOperationFailed);
          }

          break;
        case DeleteMatchesStep matches:
          // Without hook commands, the workspace is as planned.
          if (transaction.HooksRan) {
            DeleteMatches(plan, matches, transaction, owners);
          }

          break;
        default:
          throw new ArgumentException(
              $"lip planned a step it does not know ({step}). This is a bug in lip.",
              nameof(plan));
      }
    }
  }

  /// Whether the content of a file is held by the SDK, so that it may be read beside others.
  /// Archives of the host are read one file after another.
  private static bool ReadsSideBySide(ISource source, string key) => source switch {
    ZipSource or GitTreeSource or SingleFileSource => true,
    MountSource mounts => mounts.Inner(key) is var (inner, innerKey) && inner is not null
        && ReadsSideBySide(inner, innerKey),
    DeferredSource { IfOpened: { } opened } => ReadsSideBySide(opened, key),
    _ => false,
  };

  /// Writes of files that do not overlap, held back to be written side by side.
  private sealed class WriteBatch(
      WorkspaceTransaction transaction, string name, CancellationToken cancellationToken)
      : IDisposable {
    private const int MaxFiles = 32;

    private readonly List<(string Target, string Path, Stream Content, bool Executable)> _files = [];
    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _parents = new(StringComparer.OrdinalIgnoreCase);

    public bool Enabled => transaction.WritesInParallel;

    public int Count => _files.Count;

    public bool Full => _files.Count >= MaxFiles;

    private static string Folded(string target) {
      try {
        return target.Normalize();
      }
      catch (ArgumentException) {
        return target;
      }
    }

    private static IEnumerable<string> Parents(string target) {
      for (int slash = target.IndexOf('/'); slash > 0; slash = target.IndexOf('/', slash + 1)) {
        yield return target[..slash];
      }
    }

    public bool Overlaps(string target) {
      string folded = Folded(target);
      return _paths.Contains(folded) || _parents.Contains(folded)
          || Parents(folded).Any(_paths.Contains);
    }

    public void Add(string target, string path, Stream content, bool executable) {
      string folded = Folded(target);
      _files.Add((target, path, content, executable));
      _paths.Add(folded);
      _parents.UnionWith(Parents(folded));
    }

    public async Task Flush() {
      if (_files.Count == 0) {
        return;
      }

      Exception Failed(int i, Exception ex) => new McmodInstallException(
          $"Cannot install {name}: lip cannot write '{_files[i].Target}'.", ex,
          ErrorCodes.PkgOperationFailed);
      try {
        if (_files.Count == 1) {
          try {
            await transaction.WriteFile(
                _files[0].Path, _files[0].Content, cancellationToken, _files[0].Executable);
          }
          catch (Exception ex) when (ex is not OperationCanceledException) {
            throw Failed(0, ex);
          }
        } else {
          await transaction.WriteFiles(
              [.. _files.Select(f => (f.Path, f.Content, f.Executable))], cancellationToken,
              Failed);
        }
      }
      finally {
        Dispose();
      }
    }

    public void Dispose() {
      foreach ((_, _, Stream content, _) in _files) {
        content.Dispose();
      }

      _files.Clear();
      _paths.Clear();
      _parents.Clear();
    }
  }

  /// Saves a content-addressed copy of an overridden file into &lt;root&gt;/.lip/overrides/&lt;sha256&gt;.
  private async Task<FileOverride> SaveOverrideBackup(
      string root,
      string target,
      string full,
      string owner,
      CancellationToken cancellationToken) {
    try {
      string hash;
      await using (Stream original = _fs.File.OpenRead(full)) {
        hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(original, cancellationToken));
      }

      bool executable = !OperatingSystem.IsWindows()
          && _fs.File.GetUnixFileMode(full).HasFlag(UnixFileMode.UserExecute);
      string directory = _fs.Path.Join(root, LockStore.LipDirectory, LockStore.OverridesDirectory);
      string backupPath = _fs.Path.Join(directory, hash);
      if (!_fs.File.Exists(backupPath)) {
        _fs.Directory.CreateDirectory(directory);
        string tempPath = _fs.Path.Join(directory, $".{hash}.{Guid.NewGuid():N}.tmp");
        try {
          await using (Stream original = _fs.File.OpenRead(full))
          await using (Stream copy = _fs.File.Create(tempPath)) {
            await original.CopyToAsync(copy, cancellationToken);
          }

          _fs.File.Move(tempPath, backupPath, overwrite: true);
        }
        catch {
          try {
            if (_fs.File.Exists(tempPath)) {
              _fs.File.Delete(tempPath);
            }
          }
          catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            // Best-effort cleanup of temp file.
          }
          throw;
        }
      }

      return new FileOverride {
        Path = target,
        Owner = owner,
        Backup = hash,
        Executable = executable,
      };
    }
    catch (Exception ex) when (ex is not OperationCanceledException) {
      throw new McmodInstallException(
          $"Cannot save backup of overridden file '{target}'.", ex, ErrorCodes.PkgOperationFailed);
    }
  }

  /// Deletes what uninstallation steps 2–4 match in the workspace as it is now
  /// (protocol/lip-workspace.7.scd, "Atomicity" rule 4), beyond what the plan already deleted. A file
  /// that another package owns now is kept, and so is a matched directory holding it.
  private void DeleteMatches(
      PackagePlan plan,
      DeleteMatchesStep step,
      WorkspaceTransaction transaction,
      FileOwners owners) {
    WorkspacePaths paths = plan.Paths;
    WorkspaceView now = new(_fs, paths: paths);
    List<string> files = [.. step.OwnedFiles];
    List<string> directories = [];
    foreach (PathGlob glob in step.Purge) {
      foreach ((string path, bool isDirectory) in EnumerateMatches(plan.Root, glob, now, paths)) {
        if (isDirectory) {
          if (!paths.IsProtectedDirectory(path)) {
            directories.Add(path);
          }
        } else {
          files.Add(path);
        }
      }
    }

    List<string> deleted = [];
    foreach (string file in files.Distinct(paths.Comparer)) {
      string full = ToFullPath(plan.Root, file);
      if (!_fs.File.Exists(full) || OwnedByAnother(plan, owners, full)) {
        continue;
      }

      RunTrace.Write("install", $"{plan.Name}: deleting {file}, which matches after hook commands");
      try {
        transaction.DeleteFile(full);
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
        throw new McmodInstallException(
            $"Cannot uninstall {plan.Name}: lip cannot delete"
            + $" '{WorkspaceErrors.Show(_fs, plan.Root, full)}'.",
            ex);
      }

      deleted.Add(file);
    }

    // Matched directories, and the directories these deletions leave empty, are deleted when the
    // operation commits if they are empty then.
    HashSet<string> scheduled = new(paths.Comparer);
    foreach (string directory in directories) {
      Schedule(ToFullPath(plan.Root, directory));
    }
    HashSet<string> walked = new(paths.Comparer);
    foreach (string path in deleted.Concat(directories)) {
      for (string? dir = _fs.Path.GetDirectoryName(ToFullPath(plan.Root, path));
          dir is not null && IsInside(plan.Root, dir) && walked.Add(dir);
          dir = _fs.Path.GetDirectoryName(dir)) {
        string relative = _fs.Path.GetRelativePath(plan.Root, dir)
            .Replace(_fs.Path.DirectorySeparatorChar, '/');
        if (paths.IsProtectedDirectory(relative)) {
          break;
        }
        Schedule(dir);
      }
    }

    void Schedule(string full) {
      if (!scheduled.Add(full) || !_fs.Directory.Exists(full)) {
        return;
      }
      try {
        transaction.DeleteDirectoryOnCommit(full);
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
        throw new McmodInstallException(
            $"Cannot uninstall {plan.Name}: lip cannot record that it deletes the directory"
            + $" '{WorkspaceErrors.Show(_fs, plan.Root, full)}'.",
            ex);
      }
    }
  }

  /// Whether a package other than the one of the plan owns the file now, so that uninstalling
  /// the package keeps it (protocol/lip-workspace.7.scd, "Installing and uninstalling").
  private bool OwnedByAnother(PackagePlan plan, FileOwners owners, string full) {
    string relative = _fs.Path.GetRelativePath(plan.Root, full)
        .Replace(_fs.Path.DirectorySeparatorChar, '/');
    if (owners.OwnerOf(relative) is not string owner || PackageNames.AreEqual(owner, plan.Name)) {
      return false;
    }

    RunTrace.Write("install", $"{plan.Name}: not deleting {relative}: {owner} owns it");
    return true;
  }

  /// The owners of the files of the installed packages (protocol/lip-workspace.7.scd, "Installing and
  /// uninstalling"), by the long names of the files, compared as the paths of the workspace are
  /// for the environment; packages are recorded in installation order so that an overriding
  /// package becomes the active owner on top of the ownership stack.
  public FileOwners Owners(
      string root, IEnumerable<LockedPackage> packages, LipEnvironment environment) {
    string full = _fs.Path.GetFullPath(root);
    WorkspacePaths paths = WorkspacePaths.For(environment);
    SpellingCache names = new(_fs);
    FileOwners owners = new(paths);
    foreach (LockedPackage package in packages) {
      string identity = package.Identity;
      foreach (string file in package.Files.Select(NormalizeRelative)) {
        owners.Add(LongName(full, file, paths, names) ?? file, identity);
      }
    }

    return owners;
  }

  /// The entry of an installed package (protocol/state.json.5.scd): the entry of its variant in
  /// its recorded package file for the environment.
  public static PackageEntry LockedEntry(LockedPackage package, LipEnvironment environment) {
    PackageFileDocument manifest;
    try {
      manifest = RecordedManifests.Parse(package.Manifest);
    }
    catch (PackageFormatException ex) {
      throw new McmodInstallException(
          $"The package file that the state file ({LockStore.LipDirectory}/"
          + $"{LockStore.FileName}) records for {package.Identity} {package.Version} is invalid."
          + " If you edited the state file by hand, undo the change.",
          ex);
    }

    string variant = package.Variant == ""
        ? "the default variant"
        : $"the variant \"{package.Variant}\"";
    return manifest.SelectEntry(package.Variant, environment)
        ?? throw new McmodInstallException(
            $"The package file that the state file ({LockStore.LipDirectory}/"
            + $"{LockStore.FileName}) records for {package.Identity} {package.Version} has no"
            + $" entry of {variant} for the side {environment.Side.ToSpecString()} and"
            + $" the platform {environment.Platform}. If you edited the state file by hand, undo"
            + " the change.");
  }

  /// A package for messages: its identity and version.
  private static string Label(Package package) =>
      $"{InternalPackages.Display(package.Identity)} {package.Version}";

  /// An asset of an entry for messages: its type and where it comes from.
  private static string DescribeAsset(PackageEntry entry, int i) {
    if (i >= entry.Assets.Count) {
      return "unknown";
    }

    EntryAsset asset = entry.Assets[i];
    string type = asset.Type.ToToml();
    return asset.Type == AssetType.Self || (asset.Urls.Count == 0 && asset.Src is null)
        ? $"type \"{type}\", the archive of the package itself"
        : $"type \"{type}\", {asset.DescribeOrigin()}";
  }

  /// Where asset i is mounted in the source of a package.
  private static string Mount(int i) => i.ToString(CultureInfo.InvariantCulture);

  /// Writes a journaled file returned by IAssetHandler.FinalizeAssetsAsync inside the active
  /// transaction (protocol/lip-sdk.3.scd, "Host interfaces").
  public async Task WriteJournaledFileAsync(
      string root,
      string relativePath,
      byte[] content,
      WorkspacePaths paths,
      WorkspaceTransaction transaction,
      CancellationToken cancellationToken) {
    string normalized = NormalizeRelative(relativePath);
    string[] segments = IsSafeRelativePath(normalized)
        ? [.. normalized.Split('/').Where(s => s != ".")]
        : [];
    if (segments.Length == 0) {
      throw new McmodInstallException(
          $"AssetHandler returned an invalid file path '{relativePath}'.",
          code: ErrorCodes.PkgFileConflict);
    }

    if (segments.Any(paths.IsInvalidName)) {
      throw new McmodInstallException(
          $"AssetHandler returned a path '{relativePath}' that is invalid on Windows.",
          code: ErrorCodes.PkgFileConflict);
    }

    string target = LongName(root, string.Join('/', segments), paths)
        ?? throw new McmodInstallException(
            $"Cannot resolve long name for '{relativePath}'.");
    if (paths.IsLipPath(target)) {
      throw new McmodInstallException(
          $"AssetHandler attempted to write '{target}' inside {LockStore.LipDirectory}.",
          code: ErrorCodes.PkgFileConflict);
    }

    string full = ToFullPath(root, target);
    if (!IsInside(root, full)) {
      throw new McmodInstallException(
          $"AssetHandler attempted to write '{target}' outside the workspace.",
          code: ErrorCodes.PkgFileConflict);
    }

    await using MemoryStream stream = new(content, writable: false);
    await transaction.WriteFile(full, stream, cancellationToken);
  }

  /// Plans the writes of step 2 of installing a package (protocol/lip-workspace.7.scd, "Installing and
  /// uninstalling").
  private async Task<(List<InternalPlannedWrite> Writes, Dictionary<string, JsonElement> AssetData)>
      Plan(
      Candidate candidate,
      MountSource source,
      IReadOnlyList<(string Mount, ISource Source)> mounts,
      string root,
      InstallContext context,
      WorkspaceView view,
      WorkspacePaths paths,
      CancellationToken cancellationToken) {
    Package package = candidate.Package;
    string label = Label(package);
    PackageEntry entry = package.Entry;

    // Target (workspace-relative) -> source, key, owned, skipIfExists. Later writes win.
    List<string> order = [];
    Dictionary<string, (string Target, ISource Source, string Key, bool Owned, bool SkipIfExists)> targets =
        new(paths.Comparer);
    SpellingCache names = new(_fs);
    void Add(string target, ISource from, string key, bool owned = true, bool skipIfExists = false) {
      // "a/./b" is "a/b". Windows drops trailing dots and spaces, which would alias another
      // path, e.g. one in .lip or owned by another package, and takes ':' for an alternate data
      // stream; so does Wine for a Windows platform.
      string[] segments = IsSafeRelativePath(target)
          ? [.. target.Split('/').Where(s => s != ".")]
          : [];
      if (segments.Length == 0) {
        throw new McmodInstallException(
            $"Cannot install {label}: its package file places a file at '{target}', which is not a"
            + " valid path inside the workspace (a relative path with '/' separators and without"
            + " '..'). Report this to the author of the package.",
            code: ErrorCodes.PkgFileConflict);
      }
      if (segments.Any(paths.IsInvalidName)) {
        throw new McmodInstallException(
            $"Cannot install {label}: its package file places a file at '{target}', which is not a"
            + " valid path on Windows (a name in it ends with '.' or a space, or contains ':')."
            + " Report this to the author of the package.",
            code: ErrorCodes.PkgFileConflict);
      }
      target = LongName(root, string.Join('/', segments), paths, names)
          ?? throw new McmodInstallException(
              $"Cannot install {label}: lip cannot tell which file '{target}' names, as it"
              + " cannot read the long name of a short name in it.");
      if (paths.IsLipPath(target)) {
        throw new McmodInstallException(
            $"Cannot install {label}: its package file places a file at '{target}', inside"
            + $" {LockStore.LipDirectory}, which is reserved for lip. Report this to the author"
            + " of the package.",
            code: ErrorCodes.PkgFileConflict);
      }
      if (!targets.ContainsKey(target)) {
        order.Add(target);
      }
      targets[target] = (target, from, key, owned, skipIfExists);
    }

    Dictionary<string, JsonElement> assetData = new(StringComparer.Ordinal);

    // Step 2.
    List<string> keys = [.. source.Keys];
    for (int i = 0; i < entry.Assets.Count; i++) {
      EntryAsset asset = entry.Assets[i];
      string prefix = Mount(i) + "/";
      List<(string Path, string Key)> files = [
        .. keys
            .Where(k => k.StartsWith(prefix, StringComparison.Ordinal))
            .Select(k => (k[prefix.Length..], k)),
      ];

      // The package file of the package is never written (protocol/lip-workspace.7.scd, "Installing
      // and uninstalling" step 2): its lip.toml, or, for an archive without one, the tooth.json it
      // is read from.
      if (asset.Type == AssetType.Self) {
        string packageFile = files.Any(f => f.Path == PackageFormat.FileName)
            ? PackageFormat.FileName
            : ToothCompat.ToothFileName;
        files.RemoveAll(f => f.Path == packageFile);
      }

      if (!asset.IsBuiltIn) {
        string assetType = asset.Type.ToToml();
        JsonElement? existingState = assetData.TryGetValue(assetType, out JsonElement prev)
            ? prev
            : null;
        using SourceArchiveReader reader = new(mounts[i].Source);
        AssetPlanResult result = await _assetHandler!.PlanInstallAsync(
            new AssetPlanRequest(
                root,
                package.Identity,
                package.Version.ToString(),
                assetType,
                asset.Origin,
                reader,
                existingState),
            cancellationToken);
        if (result.State is { ValueKind: JsonValueKind.Object } stateObj) {
          assetData[assetType] = stateObj.Clone();
        }

        foreach (PlannedWrite pw in result.Writes) {
          ISource writeSource;
          string writeKey;
          if (pw.Content is not null) {
            writeKey = pw.SourceKey ?? pw.Dest;
            writeSource = new SingleFileSource(writeKey, pw.Content);
          } else if (pw.SourceArchive is not null && pw.SourceKey is not null) {
            writeSource = ReferenceEquals(pw.SourceArchive, reader)
                && reader.Files().Contains(pw.SourceKey)
                ? reader.Inner
                : new ArchiveReaderSource(pw.SourceArchive);
            writeKey = pw.SourceKey;
          } else if (pw.SourceKey is not null) {
            writeSource = source;
            writeKey = $"{prefix}{pw.SourceKey}";
          } else {
            throw new McmodInstallException(
                $"Cannot install {label}: AssetHandler planned a write to '{pw.Dest}' with"
                + " neither content nor source key.");
          }

          Add(pw.Dest, writeSource, writeKey, owned: pw.Owned, skipIfExists: pw.SkipIfExists);
        }

        continue;
      }

      foreach (EntryPlacement placement in asset.Placements) {
        PlanPlacement(label, i, placement, files, (target, key) => Add(target, source, key));
      }
    }

    FileOwners owners = context.Owners
        ?? Owners(root, context.Lock.Packages, context.Environment);
    string? OwnerOf(string target) => owners.OtherOwnerOf(target, package.Identity);

    IReadOnlySet<string> overridable = context.OverridableOwners ?? new HashSet<string>();
    List<string> conflicts = [.. order
        .Where(t => targets[t].Owned && OwnerOf(t) is string owner
            && !overridable.Contains(PackageNames.Fold(owner)))
        .Select(t => $"{t} (owned by {OwnerOf(t)})")];
    if (conflicts.Count > 0) {
      RunTrace.Write("install", $"{label}: conflicts with installed packages: "
          + string.Join(", ", conflicts));
      throw new McmodInstallException(
          $"Cannot install {label}: it would overwrite files that belong to other installed"
          + $" packages: {string.Join(", ", conflicts)}. Uninstall those packages first, or ask"
          + " the authors of the packages to resolve the conflict.",
          code: ErrorCodes.PkgFileConflict);
    }

    List<InternalPlannedWrite> plan = [];
    HashSet<string> checkedDirectories = new(paths.Comparer);
    foreach (string normalized in order) {
      (string target, ISource from, string key, bool owned, bool skipIfExists) = targets[normalized];
      string full = ToFullPath(root, target);
      if (!IsInside(root, full)) {
        throw new McmodInstallException(
            $"Cannot install {label}: its package file places a file at '{target}', which is"
            + " outside the workspace. Report this to the author of the package.",
            code: ErrorCodes.PkgFileConflict);
      }
      if (view.DirectoryExists(full)) {
        throw new McmodInstallException(
            $"Cannot install {label}: it writes the file '{target}', but a directory of that"
            + " name is in the way. Move or delete that directory, then try again.");
      }
      for (string? parent = _fs.Path.GetDirectoryName(full);
          parent is not null && IsInside(root, parent) && checkedDirectories.Add(parent);
          parent = _fs.Path.GetDirectoryName(parent)) {
        if (view.FileExists(parent)) {
          throw new McmodInstallException(
              $"Cannot install {label}: it writes the file '{target}', but"
              + $" '{WorkspaceErrors.Show(_fs, root, parent)}' is a file, not a directory. Move"
              + " or delete that file, then try again.");
        }
      }

      bool isOverride = owned && OwnerOf(normalized) is not null;
      bool keep = (skipIfExists && view.FileExists(full))
          || (!isOverride && MatchesAny(entry.PreserveFiles, target, paths) && view.FileExists(full));
      plan.Add(new InternalPlannedWrite(
          target, from, key, full, keep, owned, skipIfExists));
    }
    return (plan, assetData);
  }

  /// Plans the writes of one placement of a "self" or "zip" asset (protocol/lip-workspace.7.scd,
  /// "Installing and uninstalling" step 2). files are the (path in the asset, key) pairs of the
  /// asset.
  private static void PlanPlacement(
      string label,
      int asset,
      EntryPlacement placement,
      IReadOnlyList<(string Path, string Key)> files,
      Action<string, string> add) {
    switch (placement.Form) {
      case PlacementForm.File: {
          (string Path, string Key)? file = files
              .Cast<(string Path, string Key)?>()
              .FirstOrDefault(f => f!.Value.Path == placement.Src);
          if (file is null) {
            throw new McmodInstallException(
                $"Cannot install {label}: its package file places the file '{placement.Src}' of"
                + $" asset {asset}, but the asset has no such file. Report this to the author of"
                + " the package.");
          }

          add(placement.Dest, file.Value.Key);
          break;
        }

      case PlacementForm.Directory: {
          List<(string Path, string Key)> matched = [
            .. files.Where(f => f.Path.StartsWith(placement.Src, StringComparison.Ordinal)),
          ];
          if (matched.Count == 0) {
            throw new McmodInstallException(
                $"Cannot install {label}: its package file places the directory '{placement.Src}'"
                + $" of asset {asset}, but the asset has no file below it. Report this to the"
                + " author of the package.");
          }

          foreach ((string path, string key) in matched) {
            add(placement.Dest + path[placement.Src.Length..], key);
          }

          break;
        }

      case PlacementForm.Glob: {
          PathGlob glob = new(placement.Src);
          string fixedPrefix = PathGlob.FixedPrefix(placement.Src);
          foreach ((string path, string key) in files.Where(f => glob.IsMatch(f.Path))) {
            add(placement.Dest + path[fixedPrefix.Length..], key);
          }

          break;
        }
    }
  }

  private static List<string> OwnedFiles(List<InternalPlannedWrite> plan) =>
      [.. plan.Where(w => !w.Keep && w.Owned).Select(w => w.Target)];

  // Hook commands get the environment variables of the host, and none of lip's own.
  private static readonly IReadOnlyDictionary<string, string> _noEnvironment =
      new Dictionary<string, string>();

  private async Task RunScripts(
      string name,
      string stage,
      IReadOnlyList<string> commands,
      string root) {
    foreach (string command in commands) {
      RunTrace.Write("install", $"{name}: running the {stage} command '{command}'");
      try {
        if (_commandRunner is null) {
          throw new CommandFailedException(
              "No command runner was provided by the host to execute hook commands.");
        }

        int exitCode = await _commandRunner.RunAsync(
            root, command, _noEnvironment, _reporter, CancellationToken.None);
        if (exitCode != 0) {
          CommandFailedException failed = new(
              $"The command exited with code {exitCode}.");
          failed.Data["Command"] = command;
          failed.Data["Working directory"] = root;
          failed.Data["Exit code"] = exitCode;
          throw failed;
        }
      }
      catch (CommandFailedException ex) {
        // What else the command runner throws is the host's failure, not the command's, and is
        // thrown as it is (ICommandRunner).
        throw new McmodInstallException(
            $"In the {stage} hook of {name}, the command '{command}' failed. File changes of this"
            + " operation are undone, but not what hook commands changed.",
            ex,
            ErrorCodes.PkgHookFailed);
      }
    }
  }

  /// Workspace paths matching the glob, as (workspace-relative path, is directory); everything
  /// below a matched directory is included. Only the glob's literal leading directory is
  /// walked, only as deep as the pattern can reach, and never through links.
  private IEnumerable<(string Path, bool IsDirectory)> EnumerateMatches(
      string root,
      PathGlob glob,
      WorkspaceView view,
      WorkspacePaths paths) {
    string[] segments = glob.Pattern.TrimEnd('/').Split('/');
    if (segments.Any(s => s is "." or "..") || StartsWithDrive(glob.Pattern)) {
      // No workspace-relative path has such a segment; never look outside the workspace.
      yield break;
    }

    int literal = 0;
    while (literal < segments.Length && !PathGlob.HasMetacharacters(segments[literal])) {
      literal++;
    }

    if (literal == segments.Length && !glob.MatchesDirectories) {
      // A literal file path.
      if (LongName(root, glob.Pattern, paths) is string file && !paths.IsLipPath(file)
          && view.FileExists(ToFullPath(root, file))) {
        yield return (file, false);
      }
      yield break;
    }

    // The walk starts at the long name of the literal leading directory, so that the paths it
    // finds are checked by their long names; the glob is matched against them as it spells that
    // directory.
    string start = string.Concat(segments[..literal].Select(s => s + "/"));
    if (LongName(root, start, paths) is not string longStart) {
      yield break;
    }
    string startFull = ToFullPath(root, longStart);
    if ((start != "" && !IsInside(root, startFull)) || !view.DirectoryExists(startFull)
        || paths.IsLipPath(longStart)) {
      yield break;
    }

    int? maxDepth = segments[literal..].Contains("**") ? null : segments.Length - literal;
    if (literal == segments.Length) {
      // A literal directory path. Protected directories are never matched, so a pattern naming
      // one removes nothing below it either.
      if (paths.IsProtectedDirectory(longStart)) {
        yield break;
      }
      yield return (longStart.TrimEnd('/'), true);
      foreach ((string, bool) entry in Walk(startFull, all: true, depth: 1)) {
        yield return entry;
      }
      yield break;
    }

    foreach ((string, bool) entry in Walk(startFull, all: false, depth: 1)) {
      yield return entry;
    }

    IEnumerable<(string Path, bool IsDirectory)> Walk(string directory, bool all, int depth) {
      List<WorkspaceView.Entry> infos = [.. view.Enumerate(directory)];
      if (paths.IgnoresCase) {
        // Entries whose names equal each other ignoring case have one path when the paths of the
        // workspace are case-insensitive, a path naming more than one existing file or
        // directory (protocol/lip-workspace.7.scd, "Environment and layout").
        foreach (IGrouping<string, string> group in infos
            .Select(e => _fs.Path.GetFileName(e.FullName))
            .GroupBy(n => n, paths.Comparer)) {
          List<string> names = [.. group.Order(StringComparer.Ordinal)];
          if (names.Count > 1) {
            string parent = _fs.Path.GetRelativePath(root, directory)
                .Replace(_fs.Path.DirectorySeparatorChar, '/');
            throw new AmbiguousPathException(
                parent == "." ? names[0] : $"{parent}/{names[0]}", names);
          }
        }
      }

      foreach (WorkspaceView.Entry info in infos) {
        string path = _fs.Path.GetRelativePath(root, info.FullName)
            .Replace(_fs.Path.DirectorySeparatorChar, '/');
        if (paths.IsLipPath(path)) {
          continue;
        }
        // A path below the long name of the start is matched as the glob spells the start. A
        // path that the start as spelled does not lead to, as when Windows drops the trailing
        // dots of a name in it, is matched as it is.
        string spelled = longStart != start && paths.StartsWith(path, longStart)
            ? start + path[longStart.Length..]
            : path;
        string suffix = info.IsDirectory ? "/" : "";
        // A path below a protected directory does not match only because that directory does
        // (protocol/lip-workspace.7.scd, "Installing and uninstalling").
        bool belowProtected = paths.IsBelowProtectedDirectory(path, out int minSegments);
        bool matched = all
            || (!(info.IsDirectory && paths.IsProtectedDirectory(path))
                && glob.IsMatch(
                    spelled + suffix, minSegments: belowProtected ? minSegments : 0,
                    ignoreCase: paths.IgnoresCase));
        if (matched) {
          yield return (path, info.IsDirectory);
        }
        if (info.IsDirectory && !info.IsLink
            && (matched || maxDepth is null || depth < maxDepth)) {
          foreach ((string, bool) entry in Walk(info.FullName, matched, depth + 1)) {
            yield return entry;
          }
        }
      }
    }
  }

  /// Whether a glob matches a workspace-relative path, ignoring case when its paths are
  /// case-insensitive.
  private static bool MatchesAny(
      IReadOnlyList<PathGlob> globs, string path, WorkspacePaths paths) =>
      globs.Any(g => g.IsMatch(path, ignoreCase: paths.IgnoresCase));

  private string ToFullPath(string root, string relative) =>
      relative.TrimEnd('/') == ""
          ? root
          : _fs.Path.GetFullPath(_fs.Path.Combine(
              root,
              relative.TrimEnd('/').Replace('/', _fs.Path.DirectorySeparatorChar)));

  /// A SpellingCache belongs to one read-only pass or one uninterrupted run of writes. Never share
  /// it between plans or across hook commands.
  private sealed class SpellingCache(IFileSystem fs) {
    private readonly Dictionary<string, DirectoryNames> _dirs = new(StringComparer.Ordinal);

    public DirectoryNames? GetOrRead(string directory, WorkspacePaths paths, out bool failed) {
      failed = false;
      if (_dirs.TryGetValue(directory, out DirectoryNames? cached)) {
        return cached;
      }

      DirectoryNames? entry = ReadDirectory(fs, directory, paths, out failed);
      if (entry is not null) {
        _dirs[directory] = entry;
      }
      return entry;
    }

    /// Remember newly created ancestors as well as the leaf. Directories not listed yet will pick
    /// up their children on the first read.
    public void Written(string root, string target) {
      if (_dirs.Count == 0 || !IsSafeRelativePath(target)) {
        return;
      }

      string directory = root;
      foreach (string name in target.Split('/')) {
        if (_dirs.TryGetValue(directory, out DirectoryNames? entry)) {
          entry.Add(name);
        }
        directory = fs.Path.Join(directory, name);
      }
    }

    public void Clear() => _dirs.Clear();
  }

  private sealed class DirectoryNames(WorkspacePaths paths) {
    public HashSet<string> Exact { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, List<string>>? PathFolded { get; } =
        paths.IgnoresCase ? new(paths.Comparer) : null;
    public Dictionary<string, string> FileSystemFolded { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    public void Add(string name) {
      if (!Exact.Add(name)) {
        return;
      }
      if (PathFolded is not null) {
        if (!PathFolded.TryGetValue(name, out List<string>? list)) {
          list = [];
          PathFolded[name] = list;
        }
        list.Add(name);
      }
      FileSystemFolded.TryAdd(name.Normalize(), name);
    }
  }

  private static DirectoryNames? ReadDirectory(
      IFileSystem fs, string directory, WorkspacePaths paths, out bool failed) {
    failed = false;
    List<string> names;
    try {
      if (!fs.Directory.Exists(directory)) {
        return null;
      }
      names = [.. fs.Directory.EnumerateFileSystemEntries(directory)
          .Select(p => fs.Path.GetFileName(p))];
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      RunTrace.Write("install", $"Cannot list {directory}: {ex.Message}");
      failed = true;
      return null;
    }

    DirectoryNames entry = new(paths);
    foreach (string name in names) {
      entry.Add(name);
    }
    return entry;
  }

  /// A workspace-relative path with each 8.3 short name in it replaced by the long name it
  /// stands for, on Windows: "LIP~1/state.json" is ".lip/state.json" when ".lip" has the
  /// short name "LIP~1". Only names that exist can be short names, and every short name contains
  /// '~', so other paths are returned as they are without asking the file system, and so are
  /// paths that are not safe workspace paths. Null when a name containing '~' exists but its
  /// long name cannot be read: such a path cannot be checked, so it fails the checks.
  ///
  /// Elsewhere, on a file system that ignores case, or when the paths of the workspace are
  /// case-insensitive, each name in the path that exists is spelled as the file system has it
  /// (Spelled): ".LIP/lock" is ".lip/lock" when ".lip" exists. Throws AmbiguousPathException when
  /// the path names more than one existing file or directory.
  private string? LongName(
      string root, string relative, WorkspacePaths paths, SpellingCache? cache = null) {
    if (!IsSafeRelativePath(relative.TrimEnd('/'))) {
      return relative;
    }
    if (!paths.OnWindows) {
      bool fileSystemIgnoresCase = IgnoresCase(root);
      return fileSystemIgnoresCase || paths.IgnoresCase
          ? Spelled(root, relative, paths, fileSystemIgnoresCase, cache)
          : relative;
    }
    if (!relative.Contains('~')) {
      return relative;
    }

    // The longest leading part of the path that exists.
    string[] segments = relative.TrimEnd('/').Split('/');
    int existing = segments.Length;
    string full = ToFullPath(root, relative);
    while (existing > 0 && !_fs.File.Exists(full) && !_fs.Directory.Exists(full)) {
      existing--;
      full = ToFullPath(root, string.Join('/', segments[..existing]));
    }
    if (!segments[..existing].Any(s => s.Contains('~'))) {
      return relative;
    }
    if (GetLongPath(root) is not string longRoot || GetLongPath(full) is not string longPath) {
      return null;
    }

    string head = _fs.Path.GetRelativePath(longRoot, longPath)
        .Replace(_fs.Path.DirectorySeparatorChar, '/');
    if (head == "." || head == ".." || head.StartsWith("../", StringComparison.Ordinal)
        || _fs.Path.IsPathRooted(head)) {
      return null;
    }

    return string.Join('/', [head, .. segments[existing..]])
        + (relative.EndsWith('/') ? "/" : "");
  }

  /// A workspace-relative path with each name in it that exists spelled as the file system has
  /// it: "MODS/a.dll" is "mods/a.dll" when "mods" exists. When the paths of the workspace are
  /// case-insensitive, a name is the existing name equal to it ignoring the case of A-Z, and a
  /// name equal to more than one so is a failure (protocol/lip-workspace.7.scd, "Environment and
  /// layout"); on a file system that ignores case, it is also the name the file system finds for
  /// it. Null when a directory on the way cannot be listed: such a path cannot be checked.
  private string? Spelled(
      string root,
      string relative,
      WorkspacePaths paths,
      bool fileSystemIgnoresCase,
      SpellingCache? cache = null) {
    string[] segments = relative.TrimEnd('/').Split('/');
    string directory = root;
    for (int i = 0; i < segments.Length; i++) {
      DirectoryNames? entry = cache is not null
          ? cache.GetOrRead(directory, paths, out bool failed)
          : ReadDirectory(_fs, directory, paths, out failed);
      if (failed) {
        return null;
      }
      if (entry is null) {
        break;
      }

      string segment = segments[i];
      string? name;
      if (paths.IgnoresCase) {
        if (entry.PathFolded!.TryGetValue(segment, out List<string>? equal)) {
          if (equal.Count > 1) {
            throw new AmbiguousPathException(
                string.Join('/', [.. segments[..i], segment]),
                [.. equal.Order(StringComparer.Ordinal)]);
          }
          name = equal[0];
        } else {
          name = null;
        }
      } else {
        name = entry.Exact.Contains(segment) ? segment : null;
      }
      if (name is null && fileSystemIgnoresCase) {
        entry.FileSystemFolded.TryGetValue(segment.Normalize(), out name);
      }
      if (name is null) {
        break;
      }
      segments[i] = name;
      directory = _fs.Path.Join(directory, name);
    }

    return string.Join('/', segments) + (relative.EndsWith('/') ? "/" : "");
  }

  /// Whether the file system of the workspace root ignores case in names, as macOS does by
  /// default: a name in the root spelled in another case finds the same entry, and no other
  /// entry has that spelling. Taken as false while the root holds no name with a letter.
  private bool IgnoresCase(string root) {
    if (_ignoresCase.TryGetValue(root, out bool known)) {
      return known;
    }

    List<string> names;
    try {
      names = [.. _fs.Directory.EnumerateFileSystemEntries(root)
          .Select(p => _fs.Path.GetFileName(p))];
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      RunTrace.Write("install", $"Cannot list {root} to tell whether it ignores case: {ex.Message}");
      return false;
    }

    bool Exists(string name) {
      string path = _fs.Path.Join(root, name);
      return _fs.File.Exists(path) || _fs.Directory.Exists(path);
    }

    foreach (string name in names) {
      string swapped = string.Concat(name.Select(
          c => char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c)));
      // A link that leads nowhere does not tell.
      if (swapped == name || !Exists(name)) {
        continue;
      }

      bool ignores = !names.Contains(swapped, StringComparer.Ordinal) && Exists(swapped);
      RunTrace.Write("install", $"The file system of {root} "
          + (ignores ? "ignores case" : "tells case apart"));
      return _ignoresCase[root] = ignores;
    }

    return false;
  }

  /// The absolute path with its 8.3 short names replaced by long names (GetLongPathNameW), or
  /// null when it cannot be found. A path of MAX_PATH characters or more is passed with the
  /// "\\?\" prefix, without which GetLongPathNameW fails on it.
  private static string? GetLongPath(string path) {
    const string Prefix = @"\\?\";
    const string UncPrefix = @"\\?\UNC\";
    string query = path.Length < 260 || path.StartsWith(Prefix, StringComparison.Ordinal)
        ? path
        : path.StartsWith(@"\\", StringComparison.Ordinal)
            ? UncPrefix + path[2..]
            : Prefix + path;
    char[] buffer = new char[query.Length + 260];
    while (true) {
      uint length = GetLongPathNameW(query, buffer, (uint)buffer.Length);
      if (length == 0) {
        return null;
      }
      if (length < buffer.Length) {
        string result = new(buffer, 0, (int)length);
        if (ReferenceEquals(query, path)) {
          return result;
        }
        return result.StartsWith(UncPrefix, StringComparison.OrdinalIgnoreCase)
            ? @"\\" + result[UncPrefix.Length..]
            : result.StartsWith(Prefix, StringComparison.Ordinal)
                ? result[Prefix.Length..]
                : result;
      }
      buffer = new char[length];
    }
  }

  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
  private static extern uint GetLongPathNameW(string shortPath, char[] longPath, uint length);

  /// Whether path is strictly below directory.
  private bool IsInside(string directory, string path) {
    string prefix = _fs.Path.WithTrailingSeparator(directory);
    return path.Length > prefix.Length && WorkspacePaths.Host.StartsWith(path, prefix);
  }

  /// A recorded path, "a/./b" being "a/b" as when it was recorded.
  internal static string NormalizeRelative(string path) =>
      path.Contains('\\') || path.Contains("./", StringComparison.Ordinal)
          || path.EndsWith('.')
          ? string.Join('/', path.Replace('\\', '/').Split('/').Where(s => s != "."))
          : path;

  /// A non-empty '/'-separated relative path as lip.schema.toml #/definitions/path allows it:
  /// without empty or ".." segments, backslashes, or a leading ASCII letter and ':'.
  private static bool IsSafeRelativePath(string path) =>
      path != ""
      && !path.Contains('\\')
      && !StartsWithDrive(path)
      && path.Split('/').All(s => s is not ("" or ".."));

  /// Whether a path starts with an ASCII letter and ':', a drive on Windows.
  private static bool StartsWithDrive(string path) =>
      path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':';

  private record InternalPlannedWrite(
      string Target,
      ISource Source,
      string SourceKey,
      string FullPath,
      bool Keep,
      bool Owned = true,
      bool SkipIfExists = false);
}
