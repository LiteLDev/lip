using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions.TestingHelpers;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Flurl;
using Lip.Sdk.Git;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Json;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Compat;
using Lip.Sdk.Mcmod.Install;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Services;
using Moq;

using EngineOptions = Lip.Sdk.Engine.EngineOptions;

namespace Lip.Sdk.Tests.Mcmod;

/// A workspace on a MockFileSystem, with the whole format 4 pipeline (real archive provider,
/// resolver, solver, installers and lock store) over a fake git remote whose repositories are
/// directories of the mock file system.
internal sealed class WorkspaceHarness {
  /// With withGame, the workspace has a game (AddGame). Without hostGame, the host reports no
  /// game for a workspace whose state file records none (StubGameProvider.DefaultGame).
  public WorkspaceHarness(bool withGame = false, bool hostGame = true) {
    Root = OperatingSystem.IsWindows() ? @"C:\ws" : "/ws";
    Fs = new MockFileSystem(new Dictionary<string, MockFileData>(), currentDirectory: Root);
    Fs.AddDirectory(Root);
    // The service and the installer change the workspace through it; the archive provider and
    // the lock store use Fs directly.
    Faults = new FaultyFileSystem(Fs);
    Git = new FakeGitRemote();
    CommandRunner = new Mock<IHookRunner>();
    Ui = new Mock<IUserInteraction>();
    Ui.Setup(u => u.PrintInfo(It.IsAny<string>()))
        .Callback((string message) => Infos.Add(message))
        .Returns(Task.CompletedTask);
    Ui.Setup(u => u.PrintWarning(It.IsAny<string>()))
        .Callback((string message) => Warnings.Add(message))
        .Returns(Task.CompletedTask);
    Ui.Setup(u => u.RunWithProgress(It.IsAny<string>(), It.IsAny<Func<IProgress<double>, Task>>()))
        .Returns((string _, Func<IProgress<double>, Task> action) => action(new Progress<double>()));

    Cache = new CacheService(Fs, Ui.Object);
    LockStore = new LockStore(Fs);
    SetUpDownloader();
    Restart();
    if (!hostGame) {
      Games.DefaultGame = null;
    }

    if (withGame) {
      AddGame();
    }
  }

  /// The builds list of the server (protocol/lip-package.7.scd, "The server"); when null, it cannot
  /// be obtained.
  public string? ServerBuilds { get; set; }

  /// How many times the builds list of the server was downloaded.
  public int ServerBuildsDownloads { get; private set; }

  private Task<string> DownloadServerBuilds() {
    ServerBuildsDownloads++;
    return ServerBuilds is { } builds
        ? Task.FromResult(builds)
        : throw new ArchiveUnavailableException("The test has no builds list of the server.");
  }

  /// The versions of LeviLamina that the loader index lists, by version.
  private readonly Dictionary<string, JsonNode> _loaderVersions = [];

  /// Whether the loader index cannot be read.
  public bool LoaderCatalogueUnavailable { get; set; }

  /// How many times the loader index was read.
  public int LoaderCatalogueReads { get; private set; }

  /// The loader index JSON: the versions that AddTag added, newest first.
  public string LoaderCatalogue() => new JsonObject {
    ["id"] = GameSetup.LoaderRepository,
    ["versions"] = new JsonArray([
      .. _loaderVersions
          .OrderByDescending(
              pair => Semver.SemVersion.Parse(pair.Key, Semver.SemVersionStyles.Strict),
              Semver.SemVersion.PrecedenceComparer)
          .Select(pair => (JsonNode)new JsonObject {
            ["version"] = pair.Key,
            ["format"] = 4,
            ["variants"] = pair.Value.DeepClone(),
          }),
    ]),
  }.ToJsonString();

  public void ListLoader(string version, string game) =>
      _loaderVersions[version] = JsonNode.Parse($$"""
          { "": [ { "side": "server", "platform": "{{Platform}}",
                    "deps": { "{{VirtualGame.LegacyId}}": "{{game}}" } } ] }
          """)!;

  public void UnlistLoader(string version) => _loaderVersions.Remove(version);

  /// Optional Host.IAssetHandler wired into McmodInstaller and McmodService by Restart.
  public IAssetHandler? AssetHandler { get; set; } = new TestMcmodAssetHandler();

  /// Optional Host.ISourceProvider wired into ArchiveProvider and McmodService by Restart.
  public ISourceProvider? SourceProvider { get; set; }

  private Task<LoaderSupport> ReadLoaderSupport(CancellationToken cancellationToken) {
    LoaderCatalogueReads++;
    if (LoaderCatalogueUnavailable) {
      throw new LipException(
          ErrorCodes.FetchLoaderDb,
          $"The test has no file at {LoaderSupport.LoaderIndexUrl}.");
    }

    return Task.FromResult(LoaderSupport.Parse(LoaderCatalogue()));
  }

  /// Starts over with a new archive provider and service, as a new lip process does, so that
  /// tags added since are seen; or, with what a session shares (PublicApi.OperationSession), as
  /// the next command of the session does.
  [MemberNotNull(nameof(ArchiveProvider), nameof(Service))]
  public void Restart(
      ArchiveMemory? memory = null,
      Lip.Sdk.Mcmod.Resolution.ResolverCache? resolverCache = null) {
    ArchiveProvider = new ArchiveProvider(
        Git, Cache, Fs, Downloader.Object, memory: memory, sourceProvider: SourceProvider);
    EngineOptions options = Engine ?? new EngineOptions("server", "win-x64", ProtectedDirs: ["mods"]);
    Service = new McmodService(
        Faults,
        Ui.Object,
        LockStore,
        ArchiveProvider,
        new ArchiveReader(),
        new McmodInstaller(Faults, new HookRunner(CommandRunner.Object), Ui.Object, assetHandler: AssetHandler),
        workspaceRoot: () => Root,
        downloadServerBuilds: DownloadServerBuilds,
        resolverCache: resolverCache,
        readLoaderSupport: ReadLoaderSupport,
        gameProvider: Games,
        confirmer: Confirmer,
        engineOptions: options,
        assetHandler: AssetHandler,
        sourceProvider: SourceProvider);
  }

  /// The environment of the engine (EngineOptions) that Restart creates the service with; that
  /// of lip when null.
  public EngineOptions? Engine { get; set; }

  /// The confirmer of the host that the service is created with (Host.IConfirmer): it answers
  /// yes when an operation would install or change the game, unless set otherwise, and asks Ui
  /// about hook commands as the engine does without a confirmer, unless a test gives it the
  /// confirmer of hook commands (StubConfirmer.Hooks) and restarts.
  public StubConfirmer Confirmer => _confirmer ??= new StubConfirmer(Ui.Object);

  private StubConfirmer? _confirmer;

  /// The host that installs the game (Lip.Sdk.Host.IGameProvider).
  /// By default, it reports the game 1.21.1 in a workspace whose state file records none, as
  /// lip install installs packages other than a pack only in a workspace with a game
  /// (protocol/lip-install.1.scd, "The game and the loader"); a test of a workspace without a game
  /// sets DefaultGame to null.
  public StubGameProvider Games => _games ??= new StubGameProvider {
    OnInstall = InstallServer,
    DefaultGame = Semver.SemVersion.Parse("1.21.1"),
  }.On(Fs);

  /// The files that InstallServer wrote, by workspace.
  private readonly Dictionary<string, List<string>> _serverFiles = [];

  /// Installs the server as a host does: extracts the archive of the build of the version that
  /// the builds list names (served by AddDownload) into the workspace, keeping the
  /// configuration files that exist. Does nothing when there is no builds list.
  private async Task InstallServer(string workspace, Semver.SemVersion version, string hint) {
    if (ServerBuilds is not { } builds) {
      return;
    }

    bool linux = hint == VirtualGame.LinuxBuild;
    string build = BedrockServer.Parse(builds).Build(linux ? "linux-x64" : "win-x64", version)
        ?? throw new InvalidOperationException($"No build of the server {version}.");
    string url = $"https://www.minecraft.net/bedrockdedicatedserver/bin-{(linux ? "linux" : "win")}"
        + $"/bedrock-server-{build}.zip";
    byte[] archive = await Downloader.Object.Download(url);
    RemoveServer(workspace);
    List<string> written = [];
    using ZipArchive zip = new(new MemoryStream(archive), ZipArchiveMode.Read);
    foreach (ZipArchiveEntry entry in zip.Entries.Where(e => !e.FullName.EndsWith('/'))) {
      string path = Fs.Path.Join(workspace, entry.FullName);
      if (entry.FullName is "server.properties" or "allowlist.json" or "permissions.json"
          && Fs.File.Exists(path)) {
        continue;
      }

      using StreamReader reader = new(entry.Open());
      Fs.Directory.CreateDirectory(Fs.Path.GetDirectoryName(path)!);
      Fs.File.WriteAllText(path, await reader.ReadToEndAsync());
      written.Add(path);
    }

    _serverFiles[workspace] = written;
  }

  /// Removes the files that InstallServer wrote in the workspace, but the configuration files,
  /// as installing another server does.
  private void RemoveServer(string workspace) {
    foreach (string path in _serverFiles.GetValueOrDefault(workspace) ?? []) {
      if (Fs.Path.GetFileName(path) is not ("server.properties" or "allowlist.json"
          or "permissions.json")) {
        Fs.File.Delete(path);
      }
    }

    _serverFiles.Remove(workspace);
  }

  private StubGameProvider? _games;


  /// Downloads: every URL added by AddDownload serves its bytes; any other fails.
  public Mock<IFileDownloader> Downloader { get; } = CreateDownloader();

  private readonly Dictionary<string, byte[]> _downloads = [];

  /// Makes a URL serve the given bytes (e.g. a ZIP file of an asset).
  public void AddDownload(string url, byte[] content) => _downloads[url] = content;

  private static Mock<IFileDownloader> CreateDownloader() => new();

  private void SetUpDownloader() {
    Downloader
        .Setup(d => d.DownloadFile(
            It.IsAny<Url>(),
            It.IsAny<System.IO.Abstractions.IFileInfo>(),
            It.IsAny<Action<Url>?>()))
        .Returns((Url url, System.IO.Abstractions.IFileInfo destination, Action<Url>? validate) => {
          if (!_downloads.TryGetValue(url.ToString(), out byte[]? content)) {
            throw new HttpRequestException($"404 {url}");
          }

          Fs.Directory.CreateDirectory(destination.DirectoryName!);
          Fs.File.WriteAllBytes(destination.FullName, content);
          validate?.Invoke(url);
          return Task.CompletedTask;
        });
    Downloader
        .Setup(d => d.Download(It.IsAny<Url>(), It.IsAny<Action<byte[], Url>?>(), It.IsAny<bool>()))
        .Returns((Url url, Action<byte[], Url>? validate, bool _) => {
          if (!_downloads.TryGetValue(url.ToString(), out byte[]? content)) {
            throw new HttpRequestException($"404 {url}");
          }

          validate?.Invoke(content, url);
          return Task.FromResult(content);
        });
  }

  public MockFileSystem Fs { get; }

  /// The file system of the service, which can be made to fail.
  public FaultyFileSystem Faults { get; }

  /// The journal of the workspace, next to its lock.
  public string JournalPath => LockStore.GetJournalPath(Root);

  public string Root { get; }

  public FakeGitRemote Git { get; }

  public Mock<IHookRunner> CommandRunner { get; }

  public Mock<IUserInteraction> Ui { get; }

  public List<string> Warnings { get; } = [];

  public List<string> Infos { get; } = [];

  public CacheService Cache { get; }

  public ArchiveProvider ArchiveProvider { get; private set; }

  public LockStore LockStore { get; }

  public McmodService Service { get; private set; }

  /// The absolute path of a workspace-relative '/'-separated path.
  public string Path(string relative) =>
      Fs.Path.Combine([Root, .. relative.Split('/', StringSplitOptions.RemoveEmptyEntries)]);

  public void AddFile(string relative, string content) =>
      Fs.AddFile(Path(relative), new MockFileData(content));

  /// Writes a ZIP file (e.g. an .mcmod) holding the given files; returns its absolute path.
  public string AddZip(string relative, Dictionary<string, string> files) {
    string path = Path(relative);
    Fs.AddFile(path, new MockFileData(Zip(files)));
    return path;
  }

  public bool Exists(string relative) => Fs.File.Exists(Path(relative));

  /// Every file of the mock file system with its content and attributes, and every directory
  /// and link in the workspace: what an operation that fails must leave as it was. Directories
  /// outside the workspace (lip's data directory) may be created.
  public SortedDictionary<string, string> Snapshot() {
    SortedDictionary<string, string> snapshot = new(StringComparer.Ordinal);
    // Creating .lip and the workspace lock file in it is not a change (protocol/lip-workspace.7.scd,
    // "The .lip directory").
    string lip = Fs.Path.Join(Root, LockStore.LipDirectory);
    foreach (string path in Fs.AllPaths.Where(
        p => p != lip && p != LockStore.GetMutexPath(Root))) {
      if (Fs.File.Exists(path)) {
        snapshot[path] = Convert.ToBase64String(Fs.File.ReadAllBytes(path))
            + $" ({Fs.File.GetAttributes(path)})";
      } else if (path.StartsWith(Root, StringComparison.Ordinal)) {
        snapshot[path] = Fs.DirectoryInfo.New(path).LinkTarget is string target
            ? $"<link to {target}>"
            : "<dir>";
      }
    }

    return snapshot;
  }

  /// The version of the game that AddGame installs.
  public const string GameVersion = "1.21.0";

  /// Records in the state file the game GameVersion of the build windows, installed with no
  /// file, so that mods can be installed (protocol/lip-install.1.scd, "The game and the loader").
  /// Replaces the state file.
  public void AddGame() => AddFile(".lip/state.json", $$"""
      { "format": 4, "side": "server", "platform": "{{Platform}}", "packages": [ {
        "manifest": {
          "format": 4, "id": "{{VirtualGame.LegacyId}}", "version": "{{GameVersion}}",
          "variants": { "": [ { "side": "server", "platform": "{{Platform}}" } ] } },
        "variant": "", "explicit": true, "ref": "{{VirtualGame.LegacyId}}@{{GameVersion}}",
        "files": [] } ] }
      """);

  /// The state file as the engine reads it; throws when there is none, without the game that the host reports by default
  /// (StubGameProvider.DefaultGame), which a test that does not set it does not look at.
  public async Task<LockFile> Lock() {
    LockFile lockFile =
        await LockStore.Load(Root) ?? throw new InvalidOperationException("No state file.");
    return lockFile with { Packages = [.. lockFile.Packages.Where(p => !IsDefaultGame(p.Id, p.Version))] };
  }

  /// Whether a package is the game that the host reports by default (StubGameProvider.DefaultGame).
  public bool IsDefaultGame(string id, string version) =>
      VirtualGame.Is(id) && Games.DefaultGame is { } game && game.ToString() == version;

  /// The installed packages that lip list shows, without the game that the host reports by
  /// default (StubGameProvider.DefaultGame).
  public async Task<IReadOnlyList<InstalledPackage>> List() => [
    .. (await Service.List()).Where(p => !IsDefaultGame(p.Identity, p.Version)),
  ];

  /// Where the lock of the workspace lives, in .lip inside the workspace.
  public string LockPath => Fs.Path.Join(Root, LockStore.LipDirectory, LockStore.FileName);

  /// Adds a tag of a spec repository, whose tree holds the given files. A tag of LeviLamina
  /// with a lip.toml is listed in the file of LeviLamina in the catalogue too (LoaderCatalogue).
  public void AddTag(string spec, string version, Dictionary<string, string> files) {
    Git.AddTag(spec, $"v{version}", files);
    if (GameSetup.IsLoaderRepository(spec) && files.TryGetValue("lip.toml", out string? toml)) {
      using JsonDocument file = TomlJson.Parse(toml);
      _loaderVersions[version] =
          JsonNode.Parse(file.RootElement.GetProperty("variants").GetRawText())!;
    }
  }

  /// A tooth.json (format 3) with one unlabeled variant placing the file "file.dll" at
  /// "&lt;dest&gt;" and the given dependencies.
  public static string Tooth(
      string path,
      string version,
      string dest,
      string dependencies = "{}",
      string label = "") => $$"""
      {
        "format_version": 3,
        "format_uuid": "289f771f-2c9a-4d73-9f3f-8492495a924d",
        "tooth": "{{path}}",
        "version": "{{version}}",
        "variants": [
          {
            "label": "{{label}}",
            "dependencies": {{dependencies}},
            "assets": [
              {
                "type": "self",
                "placements": [ { "type": "file", "src": "file.dll", "dest": "{{dest}}" } ]
              }
            ]
          }
        ]
      }
      """;

  /// The platform of the environment the tests install for.
  public const string Platform = "win-x64";

  /// A lip.toml whose variant "" has one entry for (server, Platform) with the given members
  /// (e.g. "\"assets\": [...]"), comma-separated JSON members without braces.
  public static string LipToml(string id, string version, string entry = "") => Toml($$"""
      {
        "format": 4,
        "id": "{{id}}",
        "version": "{{version}}",
        "variants": {
          "": [ { "side": "server", "platform": "{{Platform}}"{{(entry == "" ? "" : ", " + entry)}} } ]
        }
      }
      """);

  /// The TOML file of the JSON object json.
  public static string Toml(string json) => TomlJson.Serialize(JsonNode.Parse(json));

  /// The member "assets" of an entry with one asset of type "self" placing the file "src" at
  /// "dest".
  public static string SelfAsset(string src, string dest) =>
      $$"""
      "assets": [ { "type": "self", "place": [ { "src": "{{src}}", "dest": "{{dest}}" } ] } ]
      """;

  /// The bytes of the ZIP file of an asset of type "mcmod": a mod manifest named name (with
  /// the given extra members) and the file "&lt;name&gt;.dll".
  public static byte[] Mcmod(string name, string extra = "") => Zip(new() {
    ["manifest.json"] = $$"""{ "name": "{{name}}", "entry": "{{name}}.dll", "type": "native"{{(extra == "" ? "" : ", " + extra)}} }""",
    [$"{name}.dll"] = $"{name} binary",
  });

  /// The bytes of a ZIP file holding the given files.
  public static byte[] Zip(Dictionary<string, string> files) =>
      ZipBytes(files.ToDictionary(f => f.Key, f => Encoding.UTF8.GetBytes(f.Value)));

  /// The bytes of a ZIP file holding the given files, e.g. other ZIP files.
  public static byte[] ZipBytes(Dictionary<string, byte[]> files) {
    using MemoryStream memory = new();
    using (ZipArchive zip = new(memory, ZipArchiveMode.Create, leaveOpen: true)) {
      foreach ((string path, byte[] content) in files) {
        using Stream entry = zip.CreateEntry(path).Open();
        entry.Write(content);
      }
    }

    return memory.ToArray();
  }

  /// A git remote whose tags and branches point to in-memory trees.
  internal sealed class FakeGitRemote : IGitRemoteClient {
    private readonly Dictionary<string, Dictionary<string, string>> _refs = [];
    private readonly Dictionary<string, List<GitTreeEntry>> _trees = [];
    private readonly Dictionary<string, byte[]> _blobs = [];

    public List<string> ListedTrees { get; } = [];

    /// The repository URL and ref prefixes of every ListRefs call, e.g.
    /// "https://example.com/x.git refs/tags/v".
    public List<string> ListedRefs { get; } = [];

    /// Adds (or moves) a tag to a new commit holding the given files; returns the commit.
    public string AddTag(string spec, string tag, Dictionary<string, string> files) =>
        SetRef(spec, $"refs/tags/{tag}", files);

    /// Adds (or moves) a branch to a new commit holding the given files; returns the commit.
    public string AddBranch(string spec, string branch, Dictionary<string, string> files) =>
        SetRef(spec, $"refs/heads/{branch}", files);

    public Task<IReadOnlyList<GitRemoteRef>> ListRefs(Url repoUrl, IEnumerable<string> refPrefixes) {
      List<string> prefixes = [.. refPrefixes];
      string repo = repoUrl.ToString();
      ListedRefs.Add($"{repo} {string.Join(" ", prefixes)}");
      IReadOnlyList<GitRemoteRef> refs = [
        .. _refs.GetValueOrDefault(repo, [])
            .Where(r => prefixes.Any(p => r.Key.StartsWith(p, StringComparison.Ordinal)))
            .Select(r => new GitRemoteRef(r.Key, r.Value, null)),
      ];
      return Task.FromResult(refs);
    }

    private string SetRef(string spec, string refName, Dictionary<string, string> files) {
      string repo = ArchiveProvider.GetRepoUrl(spec);
      List<GitTreeEntry> tree = [];
      foreach ((string path, string content) in files) {
        byte[] bytes = Encoding.UTF8.GetBytes(content);
        string oid = Convert.ToHexStringLower(SHA1.HashData(
            [.. Encoding.ASCII.GetBytes($"blob {bytes.Length}\0"), .. bytes]));
        _blobs[oid] = bytes;
        tree.Add(new GitTreeEntry(path, 100644, oid));
      }

      string commit = Convert.ToHexStringLower(SHA1.HashData(
          Encoding.UTF8.GetBytes($"{repo}@{refName}#{_trees.Count}")));
      _trees[commit] = tree;
      if (!_refs.TryGetValue(repo, out Dictionary<string, string>? refs)) {
        refs = [];
        _refs[repo] = refs;
      }

      refs[refName] = commit;
      return commit;
    }

    public Task<IReadOnlyList<GitTreeEntry>> ListTree(Url repoUrl, string commitish) {
      ListedTrees.Add(commitish);
      return _trees.TryGetValue(commitish, out List<GitTreeEntry>? tree)
          ? Task.FromResult<IReadOnlyList<GitTreeEntry>>(tree)
          : throw new InvalidOperationException($"No commit {commitish}");
    }

    public async Task FetchBlobs(
        Url repoUrl, IReadOnlyCollection<string> blobObjectIds, Func<string, Stream, Task> onBlob) {
      foreach (string id in blobObjectIds) {
        await onBlob(id, new MemoryStream(_blobs[id]));
      }
    }
  }
}

/// Installs or uninstalls one package on its own, as an operation of McmodService applies it:
/// plans it, then applies the plan through a transaction journaled in .lip, and commits it or
/// rolls it back. Leaves no .lip that was not there before.
internal sealed class SoloInstaller(
    System.IO.Abstractions.IFileSystem fs, McmodInstaller installer) {
  /// Returns the files the package owns.
  public async Task<IReadOnlyList<string>> Install(Candidate candidate, InstallContext context) {
    PackagePlan plan = await installer.PlanInstall(candidate, context, View(context));
    return context.DryRun ? plan.OwnedFiles : await Apply(plan, context);
  }

  public async Task Uninstall(LockedPackage package, InstallContext context) {
    PackagePlan plan = await installer.PlanUninstall(package, context, View(context));
    if (!context.DryRun) {
      await Apply(plan, context);
    }
  }

  private WorkspaceView View(InstallContext context) =>
      new(fs, paths: WorkspacePaths.For(context.Environment, context.ProtectedDirs));

  private async Task<IReadOnlyList<string>> Apply(PackagePlan plan, InstallContext context) {
    string root = context.WorkspaceRoot;
    FileOwners owners = installer.Owners(root, context.Lock.Packages, context.Environment);
    string lip = fs.Path.Join(fs.Path.GetFullPath(root), LockStore.LipDirectory);
    bool lipExisted = fs.Directory.Exists(lip);
    try {
      using WorkspaceTransaction transaction = new(
          fs, new LockStore(fs).GetJournalPath(root), plan.WrittenPaths, plan.Paths);
      IReadOnlyList<string> owned;
      try {
        owned = (await installer.Apply(plan, transaction, owners, CancellationToken.None))
            .OwnedFiles;
      }
      catch {
        transaction.Rollback(() => { });
        throw;
      }

      transaction.Commit();
      transaction.Complete();
      return owned;
    }
    finally {
      if (!lipExisted && fs.Directory.Exists(lip)
          && !fs.Directory.EnumerateFileSystemEntries(lip).Any()) {
        fs.Directory.Delete(lip);
      }
    }
  }
}

/// A host that installs the game by recording it (Lip.Sdk.Host.IGameProvider): until it installs
/// one, the game installed in a workspace is the one its state file records.
internal sealed class StubGameProvider : Lip.Sdk.Host.IGameProvider {
  private readonly Dictionary<string, Lip.Sdk.Versions.GameVersion?> _installed = [];

  /// What the provider was asked to do: "install <build> <hint>".
  public List<string> Calls { get; } = [];

  /// How many times the provider was asked which game a workspace has.
  public int Queries { get; private set; }

  /// When set, InstallAsync throws it.
  public Exception? InstallFailure { get; set; }

  /// What installing a version with a build hint in a workspace does besides recording it.
  public Func<string, Semver.SemVersion, string, Task>? OnInstall { get; init; }

  public Task<Lip.Sdk.Versions.GameVersion?> InstalledAsync(
      string workspace, CancellationToken cancellationToken) {
    Queries++;
    if (_installed.TryGetValue(workspace, out Lip.Sdk.Versions.GameVersion? version)) {
      return Task.FromResult(version);
    }

    System.IO.Abstractions.IFileSystem fs = _fileSystem ?? new System.IO.Abstractions.FileSystem();
    LockFile? lockFile = new LockStore(fs).LoadSynchronously(workspace);
    return Task.FromResult(
        lockFile?.Packages.FirstOrDefault(p => VirtualGame.Is(p.Id)) is { } game
            ? lockFile.Game is { } record && VirtualGame.Describe(record.Build, record.BuildHint)
                is { } recorded
                ? recorded
                : VirtualGame.Describe(VirtualGame.BuildOf(
                    Semver.SemVersion.Parse(game.Version, Semver.SemVersionStyles.Strict)), "")
            : DefaultGame is { } fallback
                ? VirtualGame.Describe(VirtualGame.BuildOf(fallback), "")
                : null);
  }

  /// The game that the host reports for a workspace whose state file records none and in which
  /// it installed none, or null.
  public Semver.SemVersion? DefaultGame { get; set; }

  private System.IO.Abstractions.IFileSystem? _fileSystem;

  /// The file system whose state files tell the game before the provider changes it.
  public StubGameProvider On(System.IO.Abstractions.IFileSystem fileSystem) {
    _fileSystem = fileSystem;
    return this;
  }

  public async Task InstallAsync(
      string workspace, Lip.Sdk.Versions.GameVersion game, string buildHint,
      Lip.Sdk.Host.IReporter progress, CancellationToken cancellationToken) {
    Semver.SemVersion version = VirtualGame.VersionOf(game)!;
    Calls.Add($"install {game.Build} {buildHint}".TrimEnd());
    if (InstallFailure is { } failure) {
      throw failure;
    }

    if (OnInstall is { } install) {
      await install(workspace, version, buildHint);
    }

    _installed[workspace] = game;
  }
}

/// A host that answers whether an operation installs or changes the game
/// (Lip.Sdk.Host.IConfirmer.ConfirmGameAsync) with Answer, recording each question as
/// "<build of current, or none> -> <build of wanted>". It is never asked about hook commands.
internal sealed class StubConfirmer(IUserInteraction ui) : Lip.Sdk.Host.IConfirmer {
  public bool Answer { get; set; } = true;

  public List<string> Asked { get; } = [];

  /// What answers about hook commands, when a test gives one.
  public Lip.Sdk.Host.IConfirmer? Hooks { get; set; }

  /// -y, --yes, as the host is told it: the hook commands run without asking.
  public bool AssumeYes { get; set; }

  public async Task<bool> ConfirmHooksAsync(
      IReadOnlyList<Lip.Sdk.Host.HookConfirmation> packages, CancellationToken cancellationToken) {
    if (Hooks is not null) {
      return await Hooks.ConfirmHooksAsync(packages, cancellationToken);
    }

    if (packages.Count == 0 || AssumeYes) {
      return true;
    }

    try {
      string? answer = await ui.Ask("yes to run these hook commands");
      return answer is null || GameSetup.IsYes(answer);
    }
    catch (CannotAskException) {
      return true;
    }
  }

  public Task<bool> ConfirmGameAsync(
      Lip.Sdk.Versions.GameVersion? current, Lip.Sdk.Versions.GameVersion wanted,
      CancellationToken cancellationToken) {
    Asked.Add($"{current?.Build ?? "none"} -> {wanted.Build}");
    return Task.FromResult(Answer);
  }
}

/// Minimal test IAssetHandler handling "mcmod" assets for Core SDK installer/atomicity tests.
internal sealed class TestMcmodAssetHandler : IAssetHandler {
  public bool Handles(string assetType) => assetType == "mcmod";

  public async Task<AssetPlanResult> PlanInstallAsync(
      AssetPlanRequest request, CancellationToken cancellationToken) {
    IReadOnlyList<string> files = request.Archive.Files();
    if (!files.Contains("manifest.json", StringComparer.Ordinal)) {
      throw new McmodInstallException(
          $"Cannot install {request.PackageIdentity} {request.PackageVersion}: its asset of type"
          + " \"mcmod\" has no manifest.json at the root of its archive.");
    }

    byte[] bytes = await request.Archive.OpenAsync("manifest.json", cancellationToken);
    JsonDocument doc;
    try {
      doc = PackageFileParser.ParseJson(bytes, "manifest.json");
    }
    catch (PackageFormatException ex) {
      throw new McmodInstallException(
          $"Cannot install {request.PackageIdentity} {request.PackageVersion}: invalid manifest.json.", ex);
    }

    using (doc) {
      if (doc.RootElement.ValueKind != JsonValueKind.Object
          || !doc.RootElement.TryGetProperty("name", out JsonElement nameEl)
          || nameEl.ValueKind != JsonValueKind.String
          || !PackageNames.IsValid(nameEl.GetString()!)) {
        throw new McmodInstallException(
            $"Cannot install {request.PackageIdentity} {request.PackageVersion}: invalid manifest.json.");
      }

      string modName = nameEl.GetString()!;
      List<PlannedWrite> writes = [
        .. files.Select(f => new PlannedWrite($"mods/{modName}/{f}", SourceKey: f, Owned: true)),
      ];
      return new AssetPlanResult(writes);
    }
  }

  public Task<IReadOnlyList<FileWrite>> FinalizeAssetsAsync(
      AssetFinalizeRequest request, CancellationToken cancellationToken) =>
      Task.FromResult<IReadOnlyList<FileWrite>>([]);

  public Task<IReadOnlyList<AdoptedContent>> ScanUnownedAsync(
      UnownedScanRequest request, CancellationToken cancellationToken) =>
      Task.FromResult<IReadOnlyList<AdoptedContent>>([]);
}
