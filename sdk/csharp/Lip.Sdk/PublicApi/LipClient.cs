using System.IO.Abstractions;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Flurl;
using Flurl.Http;
using Lip.Sdk.Catalog;
using Lip.Sdk.Config;
using Lip.Sdk.Git;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Json;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Compat;
using Lip.Sdk.Mcmod.Install;
using Lip.Sdk.Mcmod.Lock;
using Lip.Sdk.Services;

namespace Lip.Sdk.PublicApi;

/// The commands of lip (prot/lip.1.scd) over the services that carry them out.
public sealed class LipClient {
  private readonly IFileSystem _fileSystem;
  private readonly IUserInteraction _userInteraction;
  private readonly ICacheService _cacheService;
  private readonly ConfigService _configService;
  // The service of a command, given whether it is a dry run, and its session, if any.
  private readonly Func<bool, OperationSession?, Task<McmodService>> _createMcmodService;
  // The absolute path of the workspace root.
  private readonly Func<string> _workspaceRoot;

  public LipClient(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      ICacheService cacheService,
      ConfigService configService,
      McmodService mcmodService)
      : this(
          fileSystem,
          userInteraction,
          cacheService,
          configService,
          (_, _) => Task.FromResult(mcmodService),
          fileSystem.Directory.GetCurrentDirectory) {
  }

  private LipClient(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      ICacheService cacheService,
      ConfigService configService,
      Func<bool, OperationSession?, Task<McmodService>> createMcmodService,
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

  public static LipClient Create(IUserInteraction userInteraction) =>
      Create(new FileSystem(), userInteraction);

  /// A client whose commands read the configuration, migrating liprc.json
  /// (prot/lip-compatibility.7.scd, "liprc.json"), only when they need it: commands that do not,
  /// such as lip pkg init, work whatever the configuration directory holds. A dry run reads
  /// liprc.json without migrating it.
  public static LipClient Create(IFileSystem fileSystem, IUserInteraction userInteraction) =>
      Create(fileSystem, userInteraction, hookOutput: null);

  /// As above; hook commands write their output to the stream that hookOutput opens for each,
  /// instead of the standard error of lip. The workspace is the working directory of the current
  /// invocation (Invocation): of the file system for this process, otherwise that of the client
  /// that the invocation is of.
  public static LipClient Create(
      IFileSystem fileSystem, IUserInteraction userInteraction, Func<Stream>? hookOutput) =>
      Create(fileSystem, userInteraction, hookOutput, workspace: null);

  /// As above, with workspace, an absolute path, as the workspace root when it is given: the
  /// workspace that the interface selected (prot/lip-tui.1.scd, "Workspaces").
  public static LipClient Create(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      Func<Stream>? hookOutput,
      string? workspace) =>
      Create(fileSystem, userInteraction, hookOutput, workspace, gameProvider: null);

  /// As above, with the host that installs the game (Host.IGameProvider; prot/lip-package.7.scd,
  /// "Dependency kinds"); without it, an operation that would change the game fails.
  public static LipClient Create(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      Func<Stream>? hookOutput,
      string? workspace,
      Host.IGameProvider? gameProvider) {
    Invocation invocation = Invocation.Current;
    Func<string> workspaceRoot = workspace is not null
        ? () => workspace
        : invocation == Invocation.Process
            ? fileSystem.Directory.GetCurrentDirectory
            : () => invocation.WorkingDirectory;
    ConfigService configService = new(fileSystem, userInteraction, workspaceRoot);
    CacheService cacheService = new(fileSystem, userInteraction);
    // The file of LeviLamina in the catalogue is kept in the cache (prot/lip-catalog.7.scd,
    // "Files"), and in memory for every command of the client.
    ModCatalogClient catalog = new(cache: cacheService);
    return new(
        fileSystem,
        userInteraction,
        cacheService,
        configService,
        (dryRun, session) => CreateMcmodService(
            fileSystem, userInteraction, cacheService, configService, dryRun, hookOutput,
            workspaceRoot, session, catalog, gameProvider),
        workspaceRoot);
  }

  /// The service of the commands that may reach GitHub, which reads github_proxy; for a dry run,
  /// without writing the configuration. With a session, what the service reads of the network
  /// is what the other services of the session read of it; the configuration, the workspace
  /// and the cache it reads itself.
  private static async Task<McmodService> CreateMcmodService(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      CacheService cacheService,
      ConfigService configService,
      bool dryRun,
      Func<Stream>? hookOutput,
      Func<string> workspaceRoot,
      OperationSession? session,
      ModCatalogClient catalog,
      Host.IGameProvider? gameProvider) {
    // An empty github_proxy, like an absent one, means GitHub is reached directly
    // (prot/config.toml.5.scd, "User configuration").
    // Not configured, it is the automatic proxy in mainland China (prot/config.toml.5.scd,
    // "Region").
    string? githubProxyValue = await configService.GetEffectiveGithubProxy(dryRun);
    Url? githubProxy = string.IsNullOrEmpty(githubProxyValue) ? null : Url.Parse(githubProxyValue);
    string described = ConfigService.DescribeProxy(githubProxyValue);
    RunTrace.Write("config", githubProxy is null
        ? $"github_proxy {described}: GitHub is reached directly"
        : $"GitHub is reached through github_proxy {described}");
    OperationSession.Network network = session?.NetworkFor(githubProxyValue, githubProxy)
        ?? new OperationSession.Network(githubProxyValue, githubProxy);
    // Every download of the command, the system dependencies' included, goes through
    // github_proxy as config.toml.md defines.
    FileDownloader fileDownloader = new(userInteraction, githubProxy);

    CommandRunner commandRunner = new(hookOutput);
    // One provider per command, sharing what the session shares (OperationSession).
    // The versions of the repositories of LiteLDev are read from the catalogue
    // (prot/lip-package.7.scd, "Remote repositories"), as kept for every command of the client.
    ArchiveProvider archiveProvider = new(
        network.Git, cacheService, fileSystem, fileDownloader, network.Archives,
        ArchiveProvider.CatalogVersionReader(catalog));

    return new(
        fileSystem,
        userInteraction,
        new LockStore(fileSystem),
        archiveProvider,
        new ArchiveReader(),
        new McmodInstaller(fileSystem, commandRunner, userInteraction),
        workspaceRoot,
        systemPreparer: SystemDependencies.Create(fileSystem, fileDownloader, userInteraction),
        resolverCache: network.Resolver,
        readLoaderSupport: catalog.GetLoaderSupport,
        gameProvider: gameProvider);
  }

  /// The service of a command; a dry run (prot/lip.1.scd, "Dry run") reads the configuration
  /// without writing it.
  private Task<McmodService> GetMcmodService(
      bool dryRun = false, OperationSession? session = null) =>
      _createMcmodService(dryRun, session);

  public async Task CacheClean() {
    await _cacheService.Clean();
  }

  /// How many bytes the regular files of the cache directory (prot/lip-userspace.7.scd,
  /// "Cache") hold; 0 when it does not exist.
  public long CacheSize() {
    IDirectoryInfo cache = _fileSystem.DirectoryInfo.New(LipDirectories.Cache);
    return cache.Exists
        ? cache.EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length)
        : 0;
  }

  /// The packages of the state file that lip install (or, with update, lip update) of packages
  /// would write, the game among them, in installation order (McmodService.Plan), as their dry
  /// run computes it.
  public async Task<IReadOnlyList<InstalledPackage>> Plan(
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
  /// (McmodService.ImportLocalMod).
  public async Task<bool> ImportLocalMod(
      string folder,
      string directory,
      Func<string, bool> replace,
      CancellationToken cancellationToken = default) =>
      await (await GetMcmodService()).ImportLocalMod(
          folder, directory, replace, cancellationToken);

  /// Drops the record of the content package that owns mods/&lt;folder&gt;
  /// (McmodService.ReleaseLocalMod).
  public async Task<bool> ReleaseLocalMod(
      string folder, CancellationToken cancellationToken = default) =>
      await (await GetMcmodService()).ReleaseLocalMod(folder, cancellationToken);

  /// lip config delete (prot/lip-config.1.scd); workspace is --workspace.
  public async Task ConfigDelete(string key, bool workspace = false) {
    await _configService.Delete(key, workspace);
  }

  /// lip config get: the value of the key, or null when it has none.
  public async Task<string?> ConfigGet(string key, bool workspace = false) {
    return await _configService.Get(key, workspace);
  }

  /// lip config list: every key of the scope with its value, null when it has none.
  public async Task<IDictionary<string, string?>> ConfigList(bool workspace = false) {
    return await _configService.List(workspace);
  }

  /// lip config set; the value may be empty.
  public async Task ConfigSet(string key, string value, bool workspace = false) {
    await _configService.Set(key, value, workspace);
  }

  /// Writes a lip.toml with one entry for the server on win-x64 (prot/lip-pkg.1.scd,
  /// "lip pkg init"), asking
  /// the user for its package id. Fails when lip.toml exists, or when the user cannot be asked.
  public async Task Init() {
    string directory = _workspaceRoot();
    string name = PackageFormat.FileName;
    string path = _fileSystem.Path.Join(directory, name);
    if (_fileSystem.Directory.Exists(path)) {
      throw new InvalidOperationException(
          $"A directory named {name} exists in {directory}, so lip pkg init cannot write {name} "
          + $"there. Move or rename that directory and run 'lip pkg init' again.");
    }

    if (_fileSystem.File.Exists(path)) {
      throw new InvalidOperationException(
          $"{name} already exists in {directory}, and lip pkg init does not replace it. To edit "
          + $"the package, change {name} by hand; to start over, delete {name} and run 'lip pkg "
          + "init' again.");
    }

    string id = await _userInteraction.AskValid(
        "the package id of the package (a Go module path, e.g. github.com/owner/repo)",
        answer => Golang.Module.CheckPath(answer) is Exception ex
            ? ex.Message
            : null);

    JsonObject document = new() {
      [PackageFormat.FormatKey] = PackageFormat.Format,
      ["id"] = id,
      ["version"] = "0.1.0",
      ["variants"] = new JsonObject {
        [""] = new JsonArray(new JsonObject {
          ["side"] = "server",
          ["platform"] = "win-x64",
        }),
      },
    };

    // Asking may take a while; a lip.toml written meanwhile is not replaced.
    RunTrace.Write("init", $"writing {name} in {directory} for {id}");
    Stream stream;
    try {
      stream = _fileSystem.File.Open(path, FileMode.CreateNew);
    }
    catch (IOException ex)
        when (_fileSystem.File.Exists(path) || _fileSystem.Directory.Exists(path)) {
      throw new IOException(
          $"{name} was created in {directory} by another program while lip was asking, and lip "
          + $"pkg init does not replace it. Delete {name} and run 'lip pkg init' again to start "
          + "over.", ex);
    }

    using (stream) {
      await stream.WriteAsync(Encoding.UTF8.GetBytes(TomlJson.Serialize(document)));
    }
  }

  /// lip install (prot/lip-install.1.scd). acceptEula: --accept-eula, for an install carried out
  /// as a setup; confirmed: the user confirmed the plan that its dry run showed (the interface).
  /// session: the session of the command (OperationSession), if it has one.
  /// acceptRosettaLicense: --accept-rosetta-license. Returns what the install changed, or, as a
  /// dry run, would change.
  public async Task<OperationResult> Install(
      IEnumerable<string> packages,
      bool dryRun,
      CancellationToken cancellationToken = default,
      bool acceptEula = false,
      bool confirmed = false,
      OperationSession? session = null,
      bool acceptRosettaLicense = false,
      bool noHooks = false,
      bool assumeYes = false,
      bool noDependencies = false) {
    return await (await GetMcmodService(dryRun, session)).Install(
        [.. packages],
        new OperationOptions(
            dryRun, cancellationToken, acceptEula, confirmed, acceptRosettaLicense,
            await NoHooks(noHooks), assumeYes, noDependencies));
  }

  /// lip setup (prot/lip-setup.1.scd). acceptEula: --accept-eula; confirmed: the user confirmed
  /// the plan that its dry run showed (the interface). session: the session of the command, if
  /// it has one. acceptRosettaLicense: --accept-rosetta-license. Returns what the setup changed,
  /// or, as a dry run, would change.
  public async Task<OperationResult> Setup(
      SetupRequest request,
      bool dryRun,
      CancellationToken cancellationToken = default,
      bool acceptEula = false,
      bool confirmed = false,
      OperationSession? session = null,
      bool acceptRosettaLicense = false,
      bool noHooks = false,
      bool assumeYes = false) {
    return await (await GetMcmodService(dryRun, session)).Setup(
        request,
        new OperationOptions(
            dryRun, cancellationToken, acceptEula, confirmed, acceptRosettaLicense,
            await NoHooks(noHooks), assumeYes));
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
  public async Task<string?> GithubProxy() => await _configService.GetGithubProxy(dryRun: true);

  /// The GitHub proxy that the commands use (prot/config.toml.5.scd, "User configuration" and
  /// "Region"): github_proxy, or the automatic proxy when it is not configured; null or "" when
  /// GitHub is reached directly. Reading it migrates liprc.json as a command that is not a dry
  /// run does (prot/lip-compatibility.7.scd, "liprc.json").
  public async Task<string?> EffectiveGithubProxy() =>
      await _configService.GetEffectiveGithubProxy();

  /// Whether an operation runs no hook command: with --no-hooks, or when run_hooks is false
  /// (prot/lip-workspace.7.scd, "Confirming hook commands").
  private async Task<bool> NoHooks(bool noHooks) =>
      noHooks || !await _configService.GetRunHooks(dryRun: true);

  /// The automatic proxy when the user is in mainland China, or null: the proxy that lip uses
  /// when github_proxy is not configured (prot/config.toml.5.scd, "Region").
  public string? AutomaticGithubProxy() => _configService.AutomaticGithubProxy();

  /// The value of language: en, zh-Hans or zh-Hant, or null when it has no value
  /// (prot/config.toml.5.scd, "User configuration"), read without writing a file.
  public async Task<string?> Language() => await _configService.GetLanguage(dryRun: true);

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
  public async Task<IReadOnlyList<ModConfig>> ListModConfigs() {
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
      await ModpackExport.Write(_fileSystem, root, plan, path);
    }

    return path;
  }

  /// Migrates the tooth.json of format 1, 2 or 3 in the current directory to a lip.toml
  /// (RepositoryMigrator, prot/lip-compatibility.7.scd, "lip pkg migrate"), asking the user for
  /// missing values. Everything dropped or converted with another meaning is reported as a warning.
  public async Task Migrate() {
    IReadOnlyList<string> notes = await RepositoryMigrator.Migrate(
        _fileSystem, _workspaceRoot(), _userInteraction);

    foreach (string note in notes) {
      await _userInteraction.PrintWarning(note);
    }
  }

  /// Runs the server of the workspace (prot/lip-run.1.scd) for the current invocation
  /// (Invocation) and returns its exit code. The server reads what lip reads from input; it is
  /// asked to stop when the invocation receives SIGINT, SIGTERM or SIGHUP, or on Windows a console
  /// control signal, none of which then ends lip, or when it is abandoned. inputIsConsole: input is
  /// an interactive Windows console. acceptRosettaLicense: --accept-rosetta-license.
  public async Task<int> Run(
      Stream input, bool inputIsConsole, bool acceptRosettaLicense = false) {
    Invocation invocation = Invocation.Current;
    return await (await GetMcmodService()).Run(
        input,
        inputIsConsole,
        invocation.ListenForStop,
        PipedProgramStarter.ForCurrent(),
        new ServerRunOptions { AcceptRosettaLicense = acceptRosettaLicense });
  }

  /// Runs the server as Run does, started by starter and asked to stop through listen: for the
  /// interface (prot/lip-tui.1.scd, "Server"), which reads the output of the server itself.
  public async Task<int> Run(
      Stream input,
      StopListener listen,
      IProgramStarter starter,
      ServerRunOptions? options = null) {
    return await (await GetMcmodService()).Run(
        input, inputIsConsole: false, listen, starter, options);
  }

  /// Installs what the programs of the workspace in the current directory need of the system,
  /// when it is not installed: the Wine of lip off Windows, and the Visual C++ runtime
  /// (prot/lip-workspace.7.scd, "System dependencies"). Operations and lip run do so by
  /// themselves when they need it; this does it ahead of them, e.g. while setting up.
  /// acceptRosettaLicense: --accept-rosetta-license.
  public async Task PrepareSystem(
      CancellationToken cancellationToken = default, bool acceptRosettaLicense = false) {
    await (await GetMcmodService()).PrepareSystem(acceptRosettaLicense, cancellationToken);
  }

  /// lip uninstall (prot/lip-uninstall.1.scd). session: the session of the command, if it
  /// has one. acceptRosettaLicense: --accept-rosetta-license. Returns what the uninstall
  /// changed, or, as a dry run, would change.
  public async Task<OperationResult> Uninstall(
      IEnumerable<string> packages,
      bool dryRun,
      CancellationToken cancellationToken = default,
      OperationSession? session = null,
      bool acceptRosettaLicense = false,
      bool noHooks = false,
      bool assumeYes = false,
      bool confirmed = false,
      bool noDependencies = false) {
    return await (await GetMcmodService(dryRun, session)).Uninstall(
        [.. packages],
        new OperationOptions(
            dryRun, cancellationToken, Confirmed: confirmed,
            AcceptRosettaLicense: acceptRosettaLicense, NoHooks: await NoHooks(noHooks),
            AssumeYes: assumeYes, NoDependencies: noDependencies));
  }

  /// Updates the given packages to the requested (or newest) version; without packages, every
  /// explicitly installed package. session: the session of the command, if it has one.
  /// acceptRosettaLicense: --accept-rosetta-license. Returns what the update changed, or, as a
  /// dry run, would change.
  public async Task<OperationResult> Update(
      IEnumerable<string> packages,
      bool dryRun,
      CancellationToken cancellationToken = default,
      OperationSession? session = null,
      bool acceptRosettaLicense = false,
      bool noHooks = false,
      bool assumeYes = false,
      bool confirmed = false) {
    return await (await GetMcmodService(dryRun, session)).Update(
        [.. packages],
        new OperationOptions(
            dryRun, cancellationToken, Confirmed: confirmed,
            AcceptRosettaLicense: acceptRosettaLicense, NoHooks: await NoHooks(noHooks),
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
            dryRun, cancellationToken, Confirmed: confirmed, NoHooks: await NoHooks(false)));
  }
}
