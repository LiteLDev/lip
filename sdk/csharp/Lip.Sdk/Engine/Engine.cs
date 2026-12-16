using System.IO.Abstractions;
using System.Text;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;
using Lip.Sdk.PublicApi;
using Lip.Sdk.Services;
using GameVersion = Lip.Sdk.Versions.GameVersion;
using McmodOperationOptions = Lip.Sdk.Mcmod.OperationOptions;

namespace Lip.Sdk.Engine;

/// The operations of the module engine (prot/lip-sdk.3.scd, "engine"): opening an engine, and
/// reading the content package of a local path.
public static class EngineFactory {
  /// An engine of the workspace whose root is workspace, in the environment of options, with
  /// the host interfaces of host. Reads nothing: the operations of the engine read the
  /// workspace. Throws LipException (ERR_PKG_INVALID_ARGUMENT) when the side of options is
  /// neither "server" nor "client", and (ERR_PKG_INVALID_GITHUB_PROXY) when its GitHub proxy
  /// is neither null, "" nor a URL.
  public static Engine Open(string workspace, EngineOptions options, HostServices host) {
    _ = McmodService.SideOf(options);
    if (options.GithubProxy is { Length: > 0 } proxy && !ConfigService.IsUri(proxy)) {
      throw new LipException(ErrorCodes.PkgInvalidGithubProxy,
          $"The GitHub proxy of an engine is a URL prefix like https://example.com/, or empty"
          + $" to reach GitHub directly, not '{proxy}'.");
    }

    return new Engine(new FileSystem(), workspace, options, host);
  }

  /// The content package of the content that a local path names (prot/lip-package.7.scd,
  /// "Content packages", "Local paths"): a mod, a pack, an addon or a world, a directory or a
  /// ZIP file, as its name and its files say; its package file has one entry for side and
  /// platform. Throws LipException when side is neither "server" nor "client", and
  /// Mcmod.ArchiveUnavailableException when path names nothing or cannot be read, or names no
  /// content (a local package file, a modpack file or a LeviMC package, which are installed
  /// by their paths, or files that are no content), or not content of the type that the
  /// extension of its name gives.
  public static Task<LocalPackage> ReadLocalAsync(
      string path, string side, string platform, CancellationToken cancellationToken = default) =>
      ReadLocal(new FileSystem(), path, new EngineOptions(side, platform), cancellationToken);

  internal static async Task<LocalPackage> ReadLocal(
      IFileSystem fs, string path, EngineOptions environment,
      CancellationToken cancellationToken) {
    LipEnvironment target = new(McmodService.SideOf(environment), environment.Platform);
    cancellationToken.ThrowIfCancellationRequested();
    (LocalContentPackage package, string name, byte[] archive) =
        await LocalContent.ReadPath(fs, path, target);
    return new LocalPackage(
        package.Id, package.Version.ToString(), name, package.Type.ToToml(),
        Encoding.UTF8.GetBytes(package.PackageFile), archive);
  }
}

/// The workspace operations of either side on one workspace (prot/lip-sdk.3.scd, "engine";
/// prot/lip-workspace.7.scd), in the environment of its options (EngineOptions), with the host
/// interfaces of its host (Host.HostServices): the hook commands run through its command
/// runner, the game is installed by its game provider once its confirmer agrees, and what the
/// engine tells the user goes to its reporter. An operation runs in the environment of the host
/// (HostServices.Environment) when it has one, otherwise in Host.HostEnvironment.Current. Every
/// operation can be cancelled; one that is cancelled while it changes the workspace is undone
/// (prot/lip-workspace.7.scd, "Atomicity").
public sealed class Engine {
  private readonly IFileSystem _fs;
  private readonly HostServices _host;
  private readonly IUserInteraction _ui;

  internal Engine(IFileSystem fs, string workspace, EngineOptions options, HostServices host) {
    _fs = fs;
    // A host without a confirmer asks nobody (prot/lip-sdk.3.scd, "Unattended hosts").
    host = host.Confirmer is null ? host with { Confirmer = new Unattended() } : host;
    _host = host;
    Workspace = fs.Path.GetFullPath(workspace);
    Options = options;
    _ui = new ReporterInteraction(host.Reporter);
  }

  /// The services of one operation, created in its environment, so that each reads the network,
  /// the cache and the workspace anew, as each command of lip does.
  private sealed record Services(CacheService Cache, McmodService Service);

  /// The absolute path of the workspace root.
  public string Workspace { get; }

  /// The environment of the operations.
  public EngineOptions Options { get; }

  /// What lip install of requests (or, with update, lip update) would do, as their dry run
  /// computes it (step 3 of prot/lip-workspace.7.scd, "Carrying out an operation"): the game
  /// it installs, first, then the packages it uninstalls, installs or replaces in installation
  /// order, and those of which only whether they are explicitly installed changes. Fails as the
  /// operation would.
  public Task<IReadOnlyList<PlannedPackage>> PlanAsync(
      IReadOnlyList<string> requests, bool update, CancellationToken cancellationToken = default) =>
      Run(s => s.Service.Plan(update, requests, ToMcmod(new OperationOptions(DryRun: true), cancellationToken)));

  /// lip install of requests (prot/lip-install.1.scd), as prot/lip-workspace.7.scd defines it
  /// for the environment of the engine.
  public Task InstallAsync(
      IReadOnlyList<string> requests, OperationOptions options,
      CancellationToken cancellationToken = default) =>
      Run(s => s.Service.Install(requests, ToMcmod(options, cancellationToken)));

  /// lip update of requests (prot/lip-update.1.scd); without requests, every explicitly
  /// installed package. Throws LipException (ERR_PKG_INVALID_ARGUMENT), changing nothing, with
  /// OperationOptions.NoDependencies.
  public Task UpdateAsync(
      IReadOnlyList<string> requests, OperationOptions options,
      CancellationToken cancellationToken = default) {
    if (options.NoDependencies) {
      throw new LipException(ErrorCodes.PkgInvalidArgument,
          "An update has no form without dependencies: update the packages with theirs.");
    }

    return Run(s => s.Service.Update(requests, ToMcmod(options, cancellationToken)));
  }

  /// lip uninstall of requests (prot/lip-uninstall.1.scd).
  public Task UninstallAsync(
      IReadOnlyList<string> requests, OperationOptions options,
      CancellationToken cancellationToken = default) =>
      Run(s => s.Service.Uninstall(requests, ToMcmod(options, cancellationToken)));

  /// lip list (prot/lip-list.1.scd).
  public Task<InstalledList> ListAsync(CancellationToken cancellationToken = default) =>
      Run(async s => {
        IReadOnlyList<Mcmod.InstalledPackage> packages = await s.Service.List();
        cancellationToken.ThrowIfCancellationRequested();
        return new InstalledList(
            [.. packages.Where(p => p.Explicit).Select(p => $"{p.Identity}@{p.Version}").Distinct()],
            [.. packages.Where(p => !p.Explicit).Select(p => $"{p.Identity}@{p.Version}").Distinct()]);
      });

  /// The installed packages, from the state file, in installation order.
  public Task<IReadOnlyList<InstalledPackage>> PackagesAsync(
      CancellationToken cancellationToken = default) =>
      Run<IReadOnlyList<InstalledPackage>>(async s => {
        IReadOnlyList<Mcmod.InstalledPackage> packages = await s.Service.List();
        cancellationToken.ThrowIfCancellationRequested();
        return [
          .. packages.Select(p => new InstalledPackage(
              p.Identity, p.Id, p.Variant, p.Version, p.Name, p.Description, p.Logo, p.Tags,
              p.Explicit, p.Source ?? "", p.Files)),
        ];
      });

  /// The game of the workspace (prot/lip-workspace.7.scd, "The game"): the one that the game
  /// provider of the host reports, as it reports it; without a game provider, the one that the
  /// state file records; null when it has none.
  public Task<GameVersion?> GameAsync(CancellationToken cancellationToken = default) =>
      Run(s => s.Service.Game(cancellationToken));

  /// Whether an interrupted operation left its journal in the workspace (prot/journal.5.scd,
  /// "Recovery"), which the next operation finishes or undoes first.
  public Task<bool> HasJournalAsync(CancellationToken cancellationToken = default) =>
      Run(s => {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(s.Service.HasJournal());
      });

  /// Takes the workspace lock and finishes or undoes what an interrupted operation left in the
  /// journal (prot/journal.5.scd, "Recovery"), as every operation does first.
  public Task RecoverAsync(CancellationToken cancellationToken = default) =>
      Run(s => s.Service.Recover(cancellationToken));

  /// Adopts the content of the workspace that no package owns (prot/lip-workspace.7.scd,
  /// "Adoption"), as every operation does first; returns the identities adopted.
  public Task<IReadOnlyList<string>> AdoptAsync(CancellationToken cancellationToken = default) =>
      Run(s => s.Service.Adopt(cancellationToken));

  /// Keeps the archive of a content package at .lip/local/&lt;sha256&gt; of the workspace
  /// (prot/lip-sdk.3.scd, "Local content"), unless it is there, and returns its absolute path,
  /// the package argument that installs it (prot/lip-workspace.7.scd, "Content packages").
  /// Throws LipException when it cannot be written.
  public Task<string> StoreAsync(LocalPackage package, CancellationToken cancellationToken = default) =>
      Run(s => {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(s.Service.StoreLocal(Workspace, package.Archive));
      });

  /// Installs the content package of a local mod, by the package argument of its archive in
  /// .lip/local (prot/lip-workspace.7.scd, "Content packages"), and returns its identity
  /// (Mcmod.McmodService.ImportLocalMod).
  public Task<string> ImportLocalModAsync(
      string path, CancellationToken cancellationToken = default) =>
      Run(s => s.Service.ImportLocalMod(path, ToMcmod(new OperationOptions(), cancellationToken)));

  /// Uninstalls the content package of a local mod by its identity
  /// (Mcmod.McmodService.ReleaseLocalMod).
  public Task ReleaseLocalModAsync(string identity, CancellationToken cancellationToken = default) =>
      Run(s => s.Service.ReleaseLocalMod(identity, ToMcmod(new OperationOptions(), cancellationToken)));

  /// lip cache clean (prot/lip-cache.1.scd).
  public Task CacheCleanAsync(CancellationToken cancellationToken = default) =>
      Run(s => {
        cancellationToken.ThrowIfCancellationRequested();
        return s.Cache.Clean();
      });

  /// How many bytes the regular files of the cache directory (prot/lip-userspace.7.scd,
  /// "Cache") hold; 0 when it does not exist.
  public Task<long> CacheSizeAsync(CancellationToken cancellationToken = default) =>
      Run(_ => {
        cancellationToken.ThrowIfCancellationRequested();
        IDirectoryInfo cache = _fs.DirectoryInfo.New(HostEnvironment.Current.CacheDirectory);
        return Task.FromResult(cache.Exists
            ? cache.EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length)
            : 0L);
      });

  private static McmodOperationOptions ToMcmod(
      OperationOptions options, CancellationToken cancellationToken) =>
      new(options.DryRun, cancellationToken, IgnoreScripts: options.IgnoreScripts,
          NoDependencies: options.NoDependencies);

  private async Task Run(Func<Services, Task> operation) =>
      await Run<bool>(async services => {
        await operation(services);
        return true;
      });

  private async Task<T> Run<T>(Func<Services, Task<T>> operation) {
    if (_host.Environment is { } environment) {
      HostEnvironment.Use(environment);
    }

    CacheService cache = new(_fs, _ui);
    string root = Workspace;
    string? proxy = Options.GithubProxy;
    McmodService service = LipClient.NewMcmodService(
        _fs, _ui, cache, _host, () => root,
        new OperationSession.Network(
            proxy, string.IsNullOrEmpty(proxy) ? null : Flurl.Url.Parse(proxy)),
        new Catalog.ModCatalogClient(cache: cache), Options);
    return await operation(new Services(cache, service));
  }

  /// What the engine tells the user, through the reporter of the host (Host.IReporter), if any;
  /// it asks nothing.
  private sealed class ReporterInteraction(IReporter? reporter) : IUserInteraction {
    public Task PrintInfo(string message) {
      reporter?.Info(message);
      return Task.CompletedTask;
    }

    public Task PrintSuccess(string message) {
      reporter?.Success(message);
      return Task.CompletedTask;
    }

    public Task PrintWarning(string message) {
      reporter?.Warning(message);
      return Task.CompletedTask;
    }

    public Task PrintError(string message) {
      reporter?.Error(message);
      return Task.CompletedTask;
    }

    public Task RunWithProgress(string message, Func<IProgress<double>, Task> action) {
      reporter?.Info(message);
      return action(new Progress<double>());
    }

    public Task ReportProgress(Lip.Sdk.Progress progress) {
      if (reporter is not null
          && Enum.TryParse(progress.Stage.ToString(), out Host.ProgressStage stage)
          && Enum.TryParse(progress.Unit.ToString(), out Host.ProgressUnit unit)) {
        reporter.Progress(new Host.Progress(
            progress.Id, stage, progress.Package is { Length: > 0 } package ? package : null,
            unit, progress.Current, progress.Total, progress.Done));
      }

      return Task.CompletedTask;
    }

    public Task<string> Ask(string question) =>
        throw new CannotAskException($"lip needs {question}, but an engine asks nobody.");
  }
}
