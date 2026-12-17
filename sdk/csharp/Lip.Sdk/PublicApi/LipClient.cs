using System.IO.Abstractions;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Flurl;
using Flurl.Http;
using Lip.Sdk.Catalog;
using Lip.Sdk.Config;
using Lip.Sdk.Git;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Json;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Compat;
using Lip.Sdk.Mcmod.Install;
using Lip.Sdk.ModConfig;
using Lip.Sdk.Modpack;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Services;

using EngineOptions = Lip.Sdk.Engine.EngineOptions;
using GameVersion = Lip.Sdk.Mcmod.GameVersion;
using PlannedPackage = Lip.Sdk.Engine.PlannedPackage;

namespace Lip.Sdk.PublicApi;

/// The commands of lip (prot/lip.1.scd) over the services that carry them out.
public sealed class LipClient {
  private readonly IFileSystem _fileSystem;
  private readonly IUserInteraction _userInteraction;
  private readonly ICacheService _cacheService;
  private readonly ConfigStore _configService;
  // The service of a command, given whether it is a dry run, its session, if any, and what it
  // tells the user.
  private readonly Func<bool, OperationSession?, IUserInteraction, Task<McmodService>>
      _createMcmodService;
  // The absolute path of the workspace root.
  private readonly Func<string> _workspaceRoot;

  /// A client whose commands are those of mcmodService, in the workspace whose root is workspace,
  /// an absolute path, or the current directory of the file system when it is not given. host,
  /// when given, is what the host does for the commands (Host), as mcmodService was created
  /// with it.
  public LipClient(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      ICacheService cacheService,
      ConfigStore configService,
      McmodService mcmodService,
      string? workspace = null,
      HostServices? host = null)
      : this(
          fileSystem,
          userInteraction,
          cacheService,
          configService,
          (_, _, _) => Task.FromResult(mcmodService),
          workspace is null ? fileSystem.Directory.GetCurrentDirectory : () => workspace) {
    Host = host;
  }

  private LipClient(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      ICacheService cacheService,
      ConfigStore configService,
      Func<bool, OperationSession?, IUserInteraction, Task<McmodService>> createMcmodService,
      Func<string> workspaceRoot) {
    _fileSystem = fileSystem;
    _userInteraction = userInteraction;
    _cacheService = cacheService;
    _configService = configService;
    _createMcmodService = createMcmodService;
    _workspaceRoot = workspaceRoot;
  }

  /// The file system that the commands read and write.
  public IFileSystem FileSystem => _fileSystem;

  /// What the commands ask the user and tell them.
  public IUserInteraction UserInteraction => _userInteraction;

  /// A client whose commands read the configuration, migrating liprc.json
  /// (prot/lip-compatibility.7.scd, "liprc.json"), only when they need it: commands that do not,
  /// such as lip pkg init, work whatever the configuration directory holds. A dry run reads
  /// liprc.json without migrating it. host gives what the host does for the commands
  /// (Host.HostServices): running hook commands, installing the game, asking the user. The
  /// workspace root is workspace, an absolute path, when it is given (the working directory of
  /// the command, or the workspace that the interface selected, prot/lip-tui.1.scd,
  /// "Workspaces"), otherwise the current directory of the file system. engine is the
  /// environment of the workspace operations (Engine.EngineOptions), that of lip without it: the
  /// side server and the platform win-x64; its GitHub proxy is not used, the commands follow
  /// github_proxy.
  public static LipClient Create(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      HostServices host,
      string? workspace = null,
      EngineOptions? engine = null) {
    Func<string> workspaceRoot = workspace is not null
        ? () => workspace
        : fileSystem.Directory.GetCurrentDirectory;
    ConfigStore configService = new(fileSystem, userInteraction, workspaceRoot);
    CacheService cacheService = new(fileSystem, userInteraction);
    // The file of LeviLamina in the catalogue is kept in the cache (prot/lip-catalog.7.scd,
    // "Files"), and in memory for every command of the client.
    ModCatalogClient catalog = new(cache: cacheService);
    return new(
        fileSystem,
        userInteraction,
        cacheService,
        configService,
        (dryRun, session, ui) => CreateMcmodService(
            fileSystem, ui, cacheService, configService, dryRun, host,
            workspaceRoot, session, catalog, engine),
        workspaceRoot) {
      Host = host,
    };
  }

  /// What the host does for the commands, when the client was created with it.
  public HostServices? Host { get; private init; }

  /// The service of the commands that may reach GitHub, which reads github_proxy; for a dry run,
  /// without writing the configuration. With a session, what the service reads of the network
  /// is what the other services of the session read of it; the configuration, the workspace
  /// and the cache it reads itself.
  private static async Task<McmodService> CreateMcmodService(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      CacheService cacheService,
      ConfigStore configService,
      bool dryRun,
      HostServices host,
      Func<string> workspaceRoot,
      OperationSession? session,
      ModCatalogClient catalog,
      EngineOptions? engine) {
    // An empty github_proxy, like an absent one, means GitHub is reached directly
    // (prot/config.toml.5.scd, "User configuration").
    // Not configured, it is the automatic proxy in mainland China (prot/config.toml.5.scd,
    // "Region").
    Config.ConfigStore store = dryRun ? configService.AsDryRun() : configService;
    string? configured = await store.GithubProxyAsync();
    string githubProxyValue = Config.GithubProxy.Effective(configured, store.InMainlandChina);
    Url? githubProxy = string.IsNullOrEmpty(githubProxyValue) ? null : Url.Parse(githubProxyValue);
    string described = Config.GithubProxy.Describe(
        configured is null && githubProxyValue.Length == 0 ? null : githubProxyValue);
    RunTrace.Write("config", githubProxy is null
        ? $"github_proxy {described}: GitHub is reached directly"
        : $"GitHub is reached through github_proxy {described}");
    OperationSession.Network network = session?.NetworkFor(githubProxyValue, githubProxy)
        ?? new OperationSession.Network(githubProxyValue, githubProxy);
    return NewMcmodService(
        fileSystem, userInteraction, cacheService, host, workspaceRoot, network, catalog, engine);
  }

  /// The service of the workspace operations of a command, or of an engine
  /// (Engine.EngineFactory.Open), that reaches GitHub through the GitHub proxy of network.
  internal static McmodService NewMcmodService(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      CacheService cacheService,
      HostServices host,
      Func<string> workspaceRoot,
      OperationSession.Network network,
      ModCatalogClient catalog,
      EngineOptions? engine) {
    Url? githubProxy = string.IsNullOrEmpty(network.GithubProxyValue)
        ? null
        : Url.Parse(network.GithubProxyValue);
    // Every download of the command goes through
    // github_proxy as config.toml.md defines.
    FileDownloader fileDownloader = new(userInteraction, githubProxy);

    // One provider per command, sharing what the session shares (OperationSession).
    ArchiveProvider archiveProvider = new(
        network.Git, cacheService, fileSystem, fileDownloader, network.Archives);

    return new(
        fileSystem,
        userInteraction,
        new LockStore(fileSystem),
        archiveProvider,
        new ArchiveReader(),
        new McmodInstaller(fileSystem, host.CommandRunner, userInteraction),
        workspaceRoot,
        resolverCache: network.Resolver,
        readLoaderSupport: catalog.GetLoaderSupportAsync,
        gameProvider: host.GameProvider,
        confirmer: host.Confirmer,
        engineOptions: engine);
  }

  /// The service of a command; a dry run (prot/lip.1.scd, "Dry run") reads the configuration
  /// without writing it.
  private Task<McmodService> GetMcmodService(
      bool dryRun = false, OperationSession? session = null) =>
      _createMcmodService(dryRun, session, _userInteraction);

  /// The same client, whose workspace operations tell the user through userInteraction instead:
  /// with a SilentUserInteraction, a host carries out a dry run to show its plan itself
  /// (OperationResult.LeftOut). A client created with a service keeps the service.
  public LipClient WithUserInteraction(IUserInteraction userInteraction) =>
      new(_fileSystem, userInteraction, _cacheService, _configService, _createMcmodService,
          _workspaceRoot) {
        Host = Host,
      };

  public async Task CacheClean() {
    await _cacheService.Clean();
  }

  /// How many bytes the regular files of the cache directory (prot/lip-userspace.7.scd,
  /// "Cache") hold; 0 when it does not exist.
  public long CacheSize() {
    IDirectoryInfo cache = _fileSystem.DirectoryInfo.New(Lip.Sdk.Host.HostEnvironment.Current.CacheDirectory);
    return cache.Exists
        ? cache.EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length)
        : 0;
  }

  /// What lip install (or, with update, lip update) of packages would do (McmodService.Plan),
  /// as their dry run computes it: the game it installs, first, then the packages it uninstalls,
  /// installs or replaces, or marks.
  public async Task<IReadOnlyList<PlannedPackage>> Plan(
      bool update,
      IEnumerable<string> packages,
      CancellationToken cancellationToken = default,
      OperationSession? session = null) =>
      await (await GetMcmodService(dryRun: true, session)).Plan(
          update, [.. packages], new OperationOptions(true, cancellationToken));

  /// Whether an interrupted operation left its journal in the workspace (McmodService.HasJournal).
  public async Task<bool> HasJournal() => (await GetMcmodService(dryRun: true)).HasJournal();

  /// Finishes or undoes an interrupted operation of the workspace (McmodService.Recover);
  /// returns whether there was one.
  public async Task<bool> Recover(CancellationToken cancellationToken = default) =>
      await (await GetMcmodService()).Recover(cancellationToken);

  /// Adopts the content of the workspace that no package owns (McmodService.Adopt); returns the
  /// identities of the packages adopted.
  public async Task<IReadOnlyList<string>> Adopt(CancellationToken cancellationToken = default) =>
      await (await GetMcmodService()).Adopt(cancellationToken);

  /// Copies a directory into mods/&lt;folder&gt; as a mod that the user put there
  /// (McmodService.ImportModFolder).
  public async Task<bool> ImportModFolder(
      string folder,
      string directory,
      Func<string, bool> replace,
      CancellationToken cancellationToken = default) =>
      await (await GetMcmodService()).ImportModFolder(
          folder, directory, replace, cancellationToken);

  /// Drops the record of the content package that owns mods/&lt;folder&gt;
  /// (McmodService.ReleaseModFolder).
  public async Task<bool> ReleaseModFolder(
      string folder, CancellationToken cancellationToken = default) =>
      await (await GetMcmodService()).ReleaseModFolder(folder, cancellationToken);

  /// Installs the content package of a local mod by the package argument of its archive in
  /// .lip/local, and returns its identity (McmodService.ImportLocalMod).
  public async Task<string> ImportLocalMod(
      string path, CancellationToken cancellationToken = default) =>
      await (await GetMcmodService()).ImportLocalMod(
          path, new OperationOptions(CancellationToken: cancellationToken,
              IgnoreScripts: await NoHooks(false)));

  /// Uninstalls the content package of a local mod by its identity
  /// (McmodService.ReleaseLocalMod).
  public async Task ReleaseLocalMod(
      string identity, CancellationToken cancellationToken = default) =>
      await (await GetMcmodService()).ReleaseLocalMod(
          identity, new OperationOptions(CancellationToken: cancellationToken,
              IgnoreScripts: await NoHooks(false)));

  /// lip config delete (prot/lip-config.1.scd); workspace is --workspace.
  public async Task ConfigDelete(string key, bool workspace = false) {
    await _configService.DeleteAsync(ScopeOf(workspace), key);
  }

  /// lip config get: the value of the key, or null when it has none.
  public async Task<string?> ConfigGet(string key, bool workspace = false) {
    return await _configService.GetAsync(ScopeOf(workspace), key);
  }

  /// lip config list: every key of the scope with its value, null when it has none.
  public async Task<IDictionary<string, string?>> ConfigList(bool workspace = false) {
    return (await _configService.ListAsync(ScopeOf(workspace)))
        .ToDictionary(setting => setting.Key, setting => setting.Value);
  }

  /// lip config set; the value may be empty.
  public async Task ConfigSet(string key, string value, bool workspace = false) {
    await _configService.SetAsync(ScopeOf(workspace), key, value);
  }

  private static Scope ScopeOf(bool workspace) => workspace ? Scope.Workspace : Scope.User;

  /// Writes a lip.toml with one entry for the server on win-x64 (prot/lip-pkg.1.scd,
  /// "lip pkg init"), asking
  /// the user for its package id. Fails when lip.toml exists, or when the user cannot be asked.
  public async Task Init() {
    string directory = _workspaceRoot();
    PackageFiles.CheckInit(_fileSystem, directory);
    string id = await _userInteraction.AskValid(
        "the package id of the package (a Go module path, e.g. github.com/owner/repo)",
        answer => Golang.Module.CheckPath(answer) is Exception ex
            ? ex.Message
            : null);

    // Asking may take a while; a lip.toml written meanwhile is not replaced.
    await PackageFiles.WriteInitAsync(_fileSystem, directory, id);
  }

  /// lip install (prot/lip-install.1.scd). acceptEula: --accept-eula, for an install carried out
  /// as a setup; confirmed: the user confirmed the plan that its dry run showed (the interface).
  /// session: the session of the command (OperationSession), if it has one. Returns what the
  /// install changed, or, as a dry run, would change.
  public async Task<OperationResult> Install(
      IEnumerable<string> packages,
      bool dryRun,
      CancellationToken cancellationToken = default,
      bool acceptEula = false,
      bool confirmed = false,
      OperationSession? session = null,
      bool noHooks = false,
      bool assumeYes = false,
      bool noDependencies = false) {
    return await (await GetMcmodService(dryRun, session)).Install(
        [.. packages],
        new OperationOptions(
            dryRun, cancellationToken, acceptEula, confirmed, await NoHooks(noHooks),
            assumeYes, NoDependencies: noDependencies));
  }

  /// lip setup (prot/lip-setup.1.scd). acceptEula: --accept-eula; confirmed: the user confirmed
  /// the plan that its dry run showed (the interface). session: the session of the command, if
  /// it has one. Returns what the setup changed, or, as a dry run, would change.
  public async Task<OperationResult> Setup(
      SetupRequest request,
      bool dryRun,
      CancellationToken cancellationToken = default,
      bool acceptEula = false,
      bool confirmed = false,
      OperationSession? session = null,
      bool noHooks = false,
      bool assumeYes = false) {
    return await (await GetMcmodService(dryRun, session)).Setup(
        request,
        new OperationOptions(
            dryRun, cancellationToken, acceptEula, confirmed, await NoHooks(noHooks),
            assumeYes));
  }

  /// The versions of the game that the interface offers for a server setup (prot/lip-tui.1.scd,
  /// "Server setup"). With a session, the builds list is read once in it.
  public async Task<IReadOnlyList<GameVersion>> GameVersions(OperationSession? session = null) =>
      await (await GetMcmodService(dryRun: true, session)).GameVersions();

  /// The versions of LeviLamina that fit a game version (prot/lip-tui.1.scd, "Server setup"):
  /// the versions of LeviLamina for it that the file of LeviLamina in the catalogue tells,
  /// those that are not prereleases first, each from the newest. Throws
  /// Catalog.CatalogUnavailableException when that file cannot be read.
  public async Task<IReadOnlyList<Semver.SemVersion>> LoaderVersions(
      Semver.SemVersion game,
      CancellationToken cancellationToken = default,
      OperationSession? session = null) =>
      await (await GetMcmodService(dryRun: true, session)).LoaderVersions(
          game, cancellationToken);

  /// The versions of a package id: of the version tags of its repository, or of the server
  /// (prot/lip-package.7.scd, "Resolution"), read as a dry run reads them.
  public async Task<IReadOnlyList<Semver.SemVersion>> PackageVersions(string id) =>
      await (await GetMcmodService(dryRun: true)).PackageVersions(id);

  /// The value of github_proxy: a URI, "" (GitHub is reached directly), or null when it is not
  /// configured (prot/config.toml.5.scd, "User configuration"), read without writing a file.
  public async Task<string?> GithubProxy() =>
      await _configService.AsDryRun().GithubProxyAsync();

  /// The GitHub proxy that the commands use (prot/config.toml.5.scd, "User configuration" and
  /// "Region"): github_proxy, or the automatic proxy when it is not configured; null or "" when
  /// GitHub is reached directly. Reading it migrates liprc.json as a command that is not a dry
  /// run does (prot/lip-compatibility.7.scd, "liprc.json").
  public async Task<string?> EffectiveGithubProxy() =>
      await _configService.EffectiveGithubProxyAsync();

  /// Whether an operation runs no hook command: with --no-hooks, or when run_hooks is false
  /// (prot/lip-workspace.7.scd, "Confirming hook commands").
  private async Task<bool> NoHooks(bool noHooks) =>
      noHooks || !await _configService.AsDryRun().RunHooksAsync();

  /// The automatic proxy when the user is in mainland China, or null: the proxy that lip uses
  /// when github_proxy is not configured (prot/config.toml.5.scd, "Region").
  public string? AutomaticGithubProxy() => _configService.AutomaticGithubProxy();

  /// The value of language: en, zh-Hans or zh-Hant, or null when it has no value
  /// (prot/config.toml.5.scd, "User configuration"), read without writing a file.
  public async Task<string?> Language() =>
      await _configService.AsDryRun().GetAsync(Scope.User, ConfigStore.LanguageKey);

  /// Installed packages as "identity@version": explicitly installed ones and dependency packages,
  /// in installation order (prot/lip-list.1.scd).
  public async Task<(IEnumerable<string> ExplicitInstalled, IEnumerable<string> ImplicitInstalled)> List() {
    IReadOnlyList<InstalledPackage> packages = await (await GetMcmodService()).List();

    return (
        packages.Where(p => p.Explicit).Select(p => $"{p.Identity}@{p.Version}").Distinct(),
        packages.Where(p => !p.Explicit).Select(p => $"{p.Identity}@{p.Version}").Distinct());
  }

  /// The installed packages, in installation order (prot/lip-list.1.scd).
  public async Task<IReadOnlyList<InstalledPackage>> ListPackages() =>
      await (await GetMcmodService()).List();

  /// The installed mods and their configuration files (prot/lip-tui.1.scd, "Configuration").
  public async Task<IReadOnlyList<ModConfigFiles>> ListModConfigs() {
    string root = _workspaceRoot();
    LockFile? lockFile = await new LockStore(_fileSystem).Load(root);
    return ModConfigs.Find(_fileSystem, root, lockFile);
  }

  /// The text of a configuration file of the workspace, at a '/'-separated path relative to it,
  /// or null when it does not exist (prot/lip-tui.1.scd, "Configuration").
  public async Task<string?> ReadConfigFile(string path) {
    string full = ConfigFilePath(path);
    if (!_fileSystem.File.Exists(full)) {
      return null;
    }

    // Decoded as it is, a byte order mark included, so that writing it back keeps it; a file
    // that is not UTF-8 cannot be read, rather than be written back with its bytes replaced.
    return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
        .GetString(await _fileSystem.File.ReadAllBytesAsync(full));
  }

  /// Reads the body of an https URL that a schema reference names; replaceable by tests.
  public Func<string, CancellationToken, Task<byte[]>> GetSchema { get; set; } =
      static (url, cancellationToken) =>
          url.WithTimeout(TimeSpan.FromSeconds(15)).GetBytesAsync(cancellationToken: cancellationToken);

  /// The schema of a configuration file of a mod, at a '/'-separated path relative to the
  /// workspace, whose text and value are given; null when it has none (prot/lip-tui.1.scd,
  /// "Schemas"). Throws ConfigSchemaException.
  public Task<ConfigSchema?> LoadConfigSchema(string path, string text, JsonNode value) {
    string[] segments = path.Split('/');
    string modDirectory = _fileSystem.Path.Join(_workspaceRoot(), segments[0], segments[1]);
    return ConfigSchema.Load(
        _fileSystem, ConfigFilePath(path), modDirectory, text, value, GetSchema, _cacheService);
  }

  /// Writes a configuration file of the workspace atomically (prot/lip-protocol.7.scd, "Files").
  public async Task WriteConfigFile(string path, string text) {
    string full = ConfigFilePath(path);
    string temporary = full + ".tmp";
    await _fileSystem.File.WriteAllBytesAsync(temporary, Encoding.UTF8.GetBytes(text));
    try {
      _fileSystem.File.Move(temporary, full, overwrite: true);
    }
    catch {
      try {
        _fileSystem.File.Delete(temporary);
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
        // The renaming failed already; that is what the user hears of.
      }

      throw;
    }
  }

  private string ConfigFilePath(string path) {
    if (path.Length == 0 || path.StartsWith('/') || path.Contains('\\') || path.Contains(':')
        || path.Split('/').Any(segment => segment is "" or "." or "..")) {
      throw new ArgumentException($"'{path}' is not a path in the workspace.", nameof(path));
    }

    return _fileSystem.Path.Join(_workspaceRoot(), path);
  }

  /// What lip pkg export would share of the workspace with the options (prot/lip-pkg.1.scd,
  /// "lip pkg export"), without writing anything or telling the user. Throws as ExportModpack
  /// does when the workspace cannot be exported or an option is not valid.
  public async Task<ModpackPlan> PlanModpack(ModpackOptions options) {
    string root = _workspaceRoot();
    LockFile? lockFile = await new LockStore(_fileSystem).Load(root);
    return ModpackExport.Plan(_fileSystem, root, lockFile, options);
  }

  /// lip pkg export (prot/lip-pkg.1.scd, "lip pkg export"): writes messages naming what the
  /// modpack archive of the workspace shares, and, unless dryRun, writes the archive to file, a
  /// path relative to the workspace, or by default its default name there. Returns the absolute
  /// path of the archive.
  public async Task<string> ExportModpack(ModpackOptions options, string? file, bool dryRun) {
    string root = _workspaceRoot();
    ModpackPlan plan = await PlanModpack(options);
    string path = _fileSystem.Path.GetFullPath(
        _fileSystem.Path.Combine(root, file ?? plan.DefaultFileName));

    StringBuilder message = new();
    void Group(string title, IEnumerable<string> lines) {
      List<string> list = [.. lines];
      message.AppendLine($"{title} ({list.Count}):");
      foreach (string line in list) {
        message.AppendLine($"  {line}");
      }
    }

    Group("Packages pinned by version", plan.Pinned.Select(p => $"{p.Identity} {p.Version}"));
    static string Files(int count) => count == 1 ? "1 file" : $"{count} files";
    Group("Packs", plan.Packs.Select(d => $"{d.Path}/ ({Files(d.Files.Count)})"));
    Group("Addons", plan.Addons.Select(a => $"{InternalPackages.Display(a.Id)}"
        + $" ({string.Join(", ", a.Packs.Select(p => p.Path + "/"))})"));
    Group("Worlds", plan.Worlds.Select(d => $"{d.Path}/ ({Files(d.Files.Count)})"));
    Group("Mod folders", plan.BundledModDirectories.Select(d =>
        $"{d}/ ({Files(plan.FilesIn(d))})"));
    Group("Other files", plan.Files
        .Where(f => !plan.BundledModDirectories.Any(
            d => f.Path.StartsWith(d + "/", StringComparison.Ordinal)))
        .Select(f => f.Path));
    Group("Mod configuration files", plan.Configs.Select(f => f.Path));
    await _userInteraction.PrintInfo(message.ToString().TrimEnd());

    if (!dryRun) {
      await ModpackExport.WriteAsync(_fileSystem, root, plan, path);
    }

    return path;
  }

  /// Migrates the tooth.json of format 1, 2 or 3 in the current directory to a lip.toml
  /// (PackageFiles.MigrateAsync, prot/lip-compatibility.7.scd, "lip pkg migrate"), asking the user for
  /// missing values. Everything dropped or converted with another meaning is reported as a warning.
  public async Task Migrate() {
    IReadOnlyList<string> notes = await PackageFiles.MigrateAsync(
        _fileSystem, _workspaceRoot(), _userInteraction);

    foreach (string note in notes) {
      await _userInteraction.PrintWarning(note);
    }
  }

  /// What lip run reads of the workspace through the SDK (WorkspaceForRun), for every server that
  /// one lip run starts.
  public async Task<WorkspaceForRun> OpenForRun() => new(await GetMcmodService());

  /// The absolute path of the workspace root.
  public string WorkspaceRoot => _fileSystem.Path.GetFullPath(_workspaceRoot());

  /// lip uninstall (prot/lip-uninstall.1.scd). session: the session of the command, if it
  /// has one. Returns what the uninstall changed, or, as a dry run, would change.
  public async Task<OperationResult> Uninstall(
      IEnumerable<string> packages,
      bool dryRun,
      CancellationToken cancellationToken = default,
      OperationSession? session = null,
      bool noHooks = false,
      bool assumeYes = false,
      bool confirmed = false,
      bool noDependencies = false) {
    return await (await GetMcmodService(dryRun, session)).Uninstall(
        [.. packages],
        new OperationOptions(
            dryRun, cancellationToken, Confirmed: confirmed,
            IgnoreScripts: await NoHooks(noHooks),
            AssumeYes: assumeYes, NoDependencies: noDependencies));
  }

  /// Updates the given packages to the requested (or newest) version; without packages, every
  /// explicitly installed package. session: the session of the command, if it has one. Returns
  /// what the update changed, or, as a dry run, would change.
  public async Task<OperationResult> Update(
      IEnumerable<string> packages,
      bool dryRun,
      CancellationToken cancellationToken = default,
      OperationSession? session = null,
      bool noHooks = false,
      bool assumeYes = false,
      bool confirmed = false) {
    return await (await GetMcmodService(dryRun, session)).Update(
        [.. packages],
        new OperationOptions(
            dryRun, cancellationToken, Confirmed: confirmed,
            IgnoreScripts: await NoHooks(noHooks),
            AssumeYes: assumeYes));
  }

  /// Updates every mod that the user installed, each to the highest version that fits, or as
  /// its branch, tag, commit, URL or local path is now (McmodService.UpdateMods): what the
  /// interface means by updating all. session: the session of the command, if it has one.
  public async Task<OperationResult> UpdateMods(
      bool dryRun,
      CancellationToken cancellationToken = default,
      OperationSession? session = null,
      bool confirmed = false) {
    return await (await GetMcmodService(dryRun, session)).UpdateMods(
        new OperationOptions(
            dryRun, cancellationToken, Confirmed: confirmed, IgnoreScripts: await NoHooks(false)));
  }
}

/// What lip run (prot/lip-run.1.scd) reads of the workspace through the SDK, with the services
/// of one command: lip prepares the system and runs the server itself.
public sealed class WorkspaceForRun {
  private readonly McmodService _service;

  internal WorkspaceForRun(McmodService service) {
    _service = service;
  }

  /// Steps 2 and 3 of lip run: takes the workspace lock, recovers an interrupted operation,
  /// releases the lock, and returns the workspace as the server is run for
  /// (McmodService.ReadForRun).
  public Task<RunWorkspace> Read() => _service.ReadForRun();
}
