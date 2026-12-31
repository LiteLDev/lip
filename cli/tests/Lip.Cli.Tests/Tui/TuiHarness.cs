using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using System.Net;
using System.Text;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Cli.Internal;
using Lip.Cli.Modules.Catalog;
using Lip.Cli.Modules.CurseForge;
using Lip.Cli.Servers;
using Lip.Cli.Tests.Infrastructure;
using Lip.Cli.Tui;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Workspaces;
using Lip.Sdk.Config;
using Lip.Sdk.Engine;
using Lip.Sdk.Host;
using Lip.Sdk.Ids;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;
using Moq;
using Semver;
using CliCurseForge = Lip.Cli.Modules.CurseForge.CurseForge;
using GameSetup = Lip.Cli.Host.GameSetup;
using IUserInteraction = Lip.Cli.Infrastructure.IUserInteraction;
using TuiContext = Lip.Cli.Tui.AppContext;

namespace Lip.Cli.Tests.Tui;

/// What a test replaces of the interface that TuiHarness starts. Everything has a default
/// that touches neither the network nor the disk.
public sealed class TuiHarnessOptions {
  /// The client language (protocol/lip-tui.1.scd, "Language").
  public Language? Language { get; init; } = Lip.Cli.Tui.I18n.Language.En;

  /// The size of the terminal.
  public int Width { get; init; } = 120;

  public int Height { get; init; } = 36;

  /// The version of lip that the interface shows.
  public string Version { get; init; } = "1.2.3";

  /// The file system of the workspaces and of the configuration: an empty one when not given.
  /// Fill it before the interface starts for what the interface reads when it starts.
  public MockFileSystem? FileSystem { get; init; }

  /// The working directory of lip: TuiHarness.DefaultRoot when not given.
  public string? WorkingDirectory { get; init; }

  /// The lip: link that the interface is started for (AppOptions.Link): none when not given.
  public DeepLink? Link { get; init; }

  /// The file that the interface is started for (AppOptions.OpenFile): none when not given.
  public string? OpenFile { get; init; }

  /// Makes the client of a workspace: LipClients.Create on the file system when not given. Wrap
  /// it to fake or record the commands.
  public Func<IUserInteraction, Func<Stream>, string, LipWorkspace>? CreateClient { get; init; }

  /// The text of the file of the catalogue at a URL: an empty catalogue when not given.
  public Func<string, string>? Catalog { get; init; }

  /// The same, for a test that answers a request later, or that looks at whether the request
  /// was abandoned, which cancels the token: used in place of Catalog when given.
  public Func<string, CancellationToken, Task<string>>? CatalogRequest { get; init; }

  /// What the API of CurseForge answers to a URL, null for a failure; CurseForge cannot be read
  /// when not given.
  public Func<string, string?>? CurseForge { get; init; }

  /// The time now, as the interface tells it: Today, at noon, when not given.
  public DateTimeOffset Now { get; init; } = Today;

  /// The day that the tests take to be today, so that a date shown relative to it is always
  /// the same: 7 December 2026, at noon UTC.
  public static readonly DateTimeOffset Today = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

  /// The reachability check of GitHub: not made when not given.
  public Func<string?, CancellationToken, Task<string?>>? ProbeGithub { get; init; }

  /// The server setup, made for the harness so that it can reach the interaction of a client
  /// (TuiHarness.InteractionOf): a FakeServerSetup when not given, so that no test reads the
  /// builds list from the network.
  public Func<TuiHarness, IServerSetup>? ServerSetup { get; init; }

  /// Whether the servers are managed servers, as when the daemon carries out the interface.
  public bool ManagedServers { get; init; }

  /// lip self-update: fails when not given.
  public Func<LipWorkspace, bool, Task<SelfUpdateResult>>? SelfUpdate { get; init; }

  /// What lip daemon status finds: no daemon when not given.
  public Func<CancellationToken, Task<DaemonState?>>? DaemonStatus { get; init; }

  /// The pages of the sidebar: those of lip when not given.
  public IReadOnlyList<PageEntry>? Pages { get; init; }

  /// The servers of the process: the harness's own when not given.
  public ServerSessions? Servers { get; init; }

  /// Describes a failure: when not given, its message, the hint "a hint" and the report
  /// .lip/logs/report.log, writing nothing.
  public Func<Exception, string[], bool, string, Failure>? DescribeFailure { get; init; }
}

/// Runs the interface on a fake terminal, in this process, for a test: the test presses keys
/// and reads the screen as text. Dispose ends the interface.
public sealed class TuiHarness : IDisposable {
  /// The working directory of lip unless a test gives another.
  public static readonly string DefaultRoot = OperatingSystem.IsWindows() ? @"C:\ws" : "/ws";

  /// A lock file with a game, for workspaces that have a server.
  public const string StateWithGame = """
      { "format": 4, "side": "server", "platform": "win-x64", "packages": [ {
        "manifest": { "format": 4, "id": "github.com/LiteLDev/bds", "version": "1.21.0",
          "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } },
        "variant": "", "explicit": true, "ref": "github.com/LiteLDev/bds@1.21.0",
        "files": [] } ] }
      """;

  private readonly Dictionary<LipWorkspace, IUserInteraction> _interactions = [];
  private readonly Dictionary<LipWorkspace, string> _clientWorkspaces = [];
  // The workspaces whose server another lip runs (SetServerRunning).
  private readonly HashSet<string> _runningElsewhere = new(WorkspaceList.PathComparer);
  private readonly TuiHarnessOptions _options;
  private static readonly string NewLine = Environment.NewLine;

  private TuiHarness(TuiHarnessOptions options) {
    _options = options;
    Fs = options.FileSystem ?? new MockFileSystem(new Dictionary<string, MockFileData>(), DefaultRoot);
    Root = options.WorkingDirectory ?? DefaultRoot;
    Fs.AddDirectory(Root);
    Terminal = new FakeTerminal(options.Width, options.Height);
    Servers = options.Servers ?? new ServerSessions();
    WorkspaceListPath = Path.Join(
        OperatingSystem.IsWindows() ? @"C:\state" : "/state", WorkspaceList.FileName);
    Workspaces = new WorkspaceList(Fs, WorkspaceListPath);
    Func<IUserInteraction, Func<Stream>, string, LipWorkspace> create = options.CreateClient
        ?? ((interaction, hookOutput, workspace) =>
            CreateWorkspace(Fs, interaction, hookOutput, workspace));
    CatalogClient catalogClient = CreateCatalog(
        Fs,
        options.CatalogRequest ?? ((url, _) => Task.FromResult(
            options.Catalog?.Invoke(url) ?? "{\"mods\": []}")));
    CurseForgeClient curseForgeClient = CreateCurseForge(Fs, options.CurseForge);
    App = new App(new AppOptions {
      Terminal = Terminal,
      CreateClient = (interaction, hookOutput, workspace) => {
        LipWorkspace client = create(interaction, hookOutput, workspace);
        lock (_interactions) {
          _interactions[client] = interaction;
          _clientWorkspaces[client] = workspace;
        }

        return client;
      },
      Catalog = catalogClient,
      CurseForge = curseForgeClient,
      Version = options.Version,
      WorkingDirectory = Root,
      Link = options.Link,
      OpenFile = options.OpenFile,
      DescribeFailure = options.DescribeFailure ?? ((exception, _, cancelled, _) => new Failure(
          exception.Message, ["a hint"], Path.Join(".lip", "logs", "report.log"), null, "",
          cancelled)),
      Workspaces = Workspaces,
      Servers = Servers,
      ServerLockHeld = workspace => {
        lock (_runningElsewhere) {
          return _runningElsewhere.Contains(workspace);
        }
      },
      ProbeGithub = options.ProbeGithub,
      ServerSetup = options.ServerSetup?.Invoke(this) ?? new FakeServerSetup(this),
      ManagedServers = options.ManagedServers,
      ClientLanguage = options.Language,
      SelfUpdate = options.SelfUpdate ?? ((_, _) => Task.FromException<SelfUpdateResult>(
          new InvalidOperationException("The test gave no self-update."))),
      DaemonStatus = options.DaemonStatus,
      OpenUrl = url => {
        lock (OpenedUrls) {
          OpenedUrls.Add(url);
        }
      },
      Pages = options.Pages,
      Now = () => options.Now,
      Farewell = message => {
        lock (Farewells) {
          Farewells.Add(message);
        }
      },
    });
    using (SdkTestHooks.Use(Fs))
    using (CliFileSystem.Use(Fs)) {
      Run = Task.Run(App.Run);
    }
  }

  /// Creates an in-memory CatalogClient backed by a custom HTTP handler and MockFileSystem.
  public static CatalogClient CreateCatalog(
      IFileSystem fs, Func<string, CancellationToken, Task<string>> read) {
    TestEnvironment env = new(transport: new FakeHttpHandler(async (req, ct) => {
      string body = await read(req.RequestUri!.ToString(), ct);
      return new HttpResponseMessage(HttpStatusCode.OK) {
        Content = new StringContent(body, Encoding.UTF8, "application/json"),
      };
    }));
    SdkTestHooks.Bind(env, fs);
    CliFileSystem.Bind(env, fs);
    return Catalog.Open(new CatalogOptions("server", GameSetup.ServerPlatform), new HostServices(env));
  }

  /// Creates an in-memory CurseForgeClient backed by a custom HTTP handler (or disabled when null).
  public static CurseForgeClient CreateCurseForge(
      IFileSystem fs, Func<string, string?>? read) {
    if (read is null) {
      TestEnvironment disabled = new();
      SdkTestHooks.Bind(disabled, fs);
      CliFileSystem.Bind(disabled, fs);
      return CliCurseForge.Open("", new HostServices(disabled));
    }

    TestEnvironment env = new(transport: new FakeHttpHandler((req, _) => {
      string? body = read(req.RequestUri!.ToString());
      return Task.FromResult(body is not null
          ? new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
          }
          : new HttpResponseMessage(HttpStatusCode.NotFound));
    }));
    SdkTestHooks.Bind(env, fs);
    CliFileSystem.Bind(env, fs);
    return CliCurseForge.Open("test-api-key", new HostServices(env));
  }

  /// Creates a LipWorkspace bound to fs and optional fake archive provider / config dir /
  /// game provider / confirmer.
  internal static LipWorkspace CreateWorkspace(
      IFileSystem fs,
      IUserInteraction interaction,
      Func<Stream>? hookOutput,
      string workspace,
      IArchiveProvider? archives = null,
      string? configDir = null,
      IGameProvider? gameProvider = null,
      IConfirmer? confirmer = null,
      HttpMessageHandler? transport = null) {
    TestEnvironment env = new(transport: transport);
    SdkTestHooks.Bind(env, fs, archives);
    CliFileSystem.Bind(env, fs);
    TomlConfigProvider configuration =
        new(fs, interaction, configDir ?? LipDirectories.Config);
    HostServices host = new(
        env,
        GameProvider: gameProvider ?? new FakeGameProvider(fs),
        CommandRunner: new CommandRunner(hookOutput),
        Reporter: new UserInteractionReporter(interaction),
        Confirmer: confirmer ?? new UserInteractionConfirmer(interaction, workspaceRoot: () => workspace) {
          Game = GameConsent.Always,
        },
        AssetHandler: new CliAssetHandler(fs),
        SourceProvider: new CliSourceProvider(fs, env, CurseForgeApiKey.Value),
        ConfigProvider: configuration);
    return new LipWorkspace(fs, interaction, host, workspace, hookOutput);
  }

  /// Starts the interface. Not async, so that the test reads text in the language of the
  /// interface afterwards (L.T follows the interface that the caller started).
  public static TuiHarness Start(TuiHarnessOptions? options = null) {
    TuiHarness harness = new(options ?? new TuiHarnessOptions());
    L.Bind(harness.App.Context.LanguageScope);
    return harness;
  }

  public MockFileSystem Fs { get; }

  /// The working directory of lip, which is the selected workspace when the interface starts.
  public string Root { get; }

  public FakeTerminal Terminal { get; }

  public App App { get; }

  public TuiContext Context => App.Context;

  public ServerSessions Servers { get; }

  /// The workspace list of the interface, as another process would read it.
  public WorkspaceList Workspaces { get; }

  public string WorkspaceListPath { get; }

  /// The URLs that the interface opened in the browser.
  public List<string> OpenedUrls { get; } = [];

  /// What the interface had reach the terminal once it has ended (AppOptions.Farewell).
  public List<string> Farewells { get; } = [];

  /// Completes with the exit code of lip once the interface has ended.
  public Task<int> Run { get; }

  /// What the screen shows, as plain text, one row per line.
  public string Screen => App.ScreenText;

  /// The workspaces that clients were made for, in order.
  public IReadOnlyList<string> ClientWorkspaces {
    get {
      lock (_interactions) {
        return [.. _clientWorkspaces.Values];
      }
    }
  }

  /// The user interaction of a client that the interface made: what a fake command of the
  /// client tells the user goes through it.
  public IUserInteraction InteractionOf(LipWorkspace client) {
    lock (_interactions) {
      return _interactions[client];
    }
  }

  /// The workspace of a client that the interface made.
  public string WorkspaceOf(LipWorkspace client) {
    lock (_interactions) {
      return _clientWorkspaces[client];
    }
  }

  /// Makes the server of a workspace, the selected one when not given, run as one that
  /// another lip runs, which holds its server lock; or not run any more. Returns once the
  /// interface has seen it, which looks about once a second: Context.ServerRunning and
  /// Context.IsServerRunning say so from then on.
  public async Task SetServerRunning(bool running, string? workspace = null) {
    string path = workspace ?? await Invoke(() => Context.Workspace);
    SetServerLockHeld(running, path);
    await WaitUntil(
        () => Context.IsServerRunning(path) == running,
        running ? "a running server" : "a stopped server");
  }

  /// As SetServerRunning, without waiting for the interface to see it: for a server that
  /// starts or stops between two looks of the interface.
  public void SetServerLockHeld(bool held, string workspace) {
    lock (_runningElsewhere) {
      if (held) {
        _runningElsewhere.Add(workspace);
      } else {
        _runningElsewhere.Remove(workspace);
      }
    }
  }

  /// The user configuration of the file system, as lip config reads it.
  public ConfigStore Config => OpenConfig(Fs, Root);

  internal static ConfigStore OpenConfig(IFileSystem fs, string workspace) =>
      Lip.Sdk.Config.Config.Open(
          new HostServices(
              new TestEnvironment(),
              ConfigProvider: new TomlConfigProvider(
                  fs, Mock.Of<IUserInteraction>(), LipDirectories.Config)),
          workspace);

  /// What get returns in the language of the interface: Text(() => ModsText.Title).
  public string Text(Func<string> get) => L.In(Context.Language, get);

  /// Presses a key, times times.
  public void Press(ConsoleKey key, int times = 1, ConsoleModifiers modifiers = 0) {
    for (int i = 0; i < times; i++) {
      Terminal.Press(key, modifiers);
    }
  }

  /// Presses the keys of the characters of a text.
  public void Type(string text) => Terminal.Type(text);

  /// Presses Ctrl+C.
  public void Interrupt() =>
      Terminal.Press(ConsoleKey.C, ConsoleModifiers.Control, '\x03');

  /// The terminal has another size.
  public void Resize(int width, int height) {
    Terminal.Width = width;
    Terminal.Height = height;
  }

  /// Waits until the interface has handled every key pressed so far and drawn the screen. What
  /// runs in the background, such as an operation, may still go on: wait for its text.
  public async Task Settle() {
    await Poll(() => App.KeysHandled >= Terminal.Pressed, () => "The keys were never handled.");
    long frames = await Invoke(() => App.Frames);
    await Poll(() => App.Frames > frames, () => "The screen was never drawn.");
  }

  /// Waits until the screen shows the text.
  public Task WaitFor(string text) =>
      WaitFor(screen => screen.Contains(text, StringComparison.Ordinal), $"'{text}'");

  /// Waits until the screen does not show the text.
  public Task WaitUntilGone(string text) =>
      WaitFor(
          screen => !screen.Contains(text, StringComparison.Ordinal), $"no more '{text}'");

  /// Waits until shown holds for the text of the screen.
  public Task WaitFor(Func<string, bool> shown, string what = "what was waited for") =>
      Poll(() => shown(Screen), () => $"The screen never showed {what}:{NewLine}{Screen}");

  /// Waits until holds, which is asked on the thread of the interface, as what reads the
  /// context of the interface must be: WaitUntil(() => !Context.ContentFocused, "the sidebar").
  public async Task WaitUntil(Func<bool> holds, string what = "what was waited for") {
    for (int i = 0; i < 600; i++) {
      if (await Invoke(holds)) {
        return;
      }

      await Task.Delay(25, TestContext.Current.CancellationToken);
    }

    Assert.Fail($"The interface never reached {what}:{NewLine}{Screen}");
  }

  /// The style of the first cell of the first place where the screen shows the text, once
  /// every key pressed so far is handled and drawn.
  public async Task<Style> StyleOf(string text) {
    await Settle();
    IReadOnlyList<string> rows = await Invoke(() => App.ScreenAnsi);
    Screenshots.Frame frame = Screenshots.Frame.Parse(rows);
    Screenshots.CellRect at = frame.Find(text)
        ?? throw new InvalidOperationException($"The screen does not show '{text}':\n{Screen}");
    return frame[at.X, at.Y].Style;
  }

  /// Runs get on the thread of the interface and returns what it returns.
  public Task<T> Invoke<T>(Func<T> get) {
    TaskCompletionSource<T> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    App.Post(() => {
      try {
        result.SetResult(get());
      }
      catch (Exception ex) {
        result.SetException(ex);
      }
    });
    return result.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
  }

  /// Runs the action on the thread of the interface.
  public Task Invoke(Action action) =>
      Invoke(() => {
        action();
        return true;
      });

  /// Goes to the Config page and down its list, once the files are read, from its first row
  /// to a row of the mods, below the three sections of the game: the first of them, or the
  /// one file rows further down.
  public async Task GoToConfigMods(int file = 0) {
    await GoTo(PageId.Config);
    await WaitUntilGone(Text(() => CommonText.Loading));
    Press(ConsoleKey.Home);
    Press(ConsoleKey.DownArrow, 3 + file);
    await Settle();
  }

  /// Goes to a page with the keys of the user: Esc back to the sidebar when the content area
  /// has the focus, once for each level that the page is deep, ↑ or ↓ to the entry of the
  /// page, then Enter; waits until its content area has the focus.
  public async Task GoTo(PageId page) {
    await Settle();
    for (int level = 0; await Invoke(() => Context.ContentFocused); level++) {
      if (level == 8) {
        Assert.Fail($"Esc never left the page:{NewLine}{Screen}");
      }

      Press(ConsoleKey.Escape);
      await Settle();
    }

    IReadOnlyList<PageEntry> entries = _options.Pages ?? PageRegistry.All;
    int target = entries.ToList().FindIndex(e => e.Id == page);
    int current = entries.ToList().FindIndex(e => e.Id == Context.CurrentPage);
    Press(target > current ? ConsoleKey.DownArrow : ConsoleKey.UpArrow, Math.Abs(target - current));
    Press(ConsoleKey.Enter);
    await Poll(
        () => Context.CurrentPage == page && Context.ContentFocused,
        () => $"The page {page} was never shown:{NewLine}{Screen}");
    await Settle();
  }

  /// Opens the workspace picker as a flow does, with AppContext.ChooseWorkspace: from another
  /// page than the Workspace page, whose list the picker shows too, so that what is on the
  /// screen is the picker's.
  public async Task OpenWorkspaces() {
    await Settle();
    IReadOnlyList<PageEntry> entries = _options.Pages ?? PageRegistry.All;
    if (await Invoke(() => Context.CurrentPage) == PageId.Workspace
        && entries.LastOrDefault(e => e.Id != PageId.Workspace) is { } other) {
      await GoTo(other.Id);
    }

    await Invoke(() => Context.ChooseWorkspace());
    await WaitFor($"─ {Text(() => Lip.Cli.Tui.Pages.Workspaces.WorkspacesText.Title)} ─");
    await Settle();
  }

  /// Quits the interface as the user does, with Ctrl+C and Enter in the dialog that asks, and
  /// returns the exit code of lip. For when nothing else is open.
  public async Task<int> Quit() {
    Interrupt();
    await WaitFor(Text(() => CommonText.QuitQuestion));
    Press(ConsoleKey.Enter);
    return await Run.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
  }

  /// Writes the frame that the screen shows, as text below a line that names it, its language
  /// and its size.
  public void Dump(TextWriter writer, string name = "frame") {
    writer.WriteLine(
        $"=== {name} · {Languages.Code(Context.Language)} · {Terminal.Width}×{Terminal.Height} ===");
    writer.WriteLine(Screen);
    writer.WriteLine();
  }

  /// Writes the frame that the screen shows to a file.
  public void Dump(string path, string name = "frame") {
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
    using StreamWriter writer = new(path, append: false, new System.Text.UTF8Encoding(false));
    Dump(writer, name);
  }

  /// When the environment variable LIP_TUI_DUMP names a directory, writes the frame that the
  /// screen shows to the file name-language-WIDTHxHEIGHT.txt in it, for visual review;
  /// otherwise does nothing. Call it at the frames of a test that are worth looking at.
  public void Snapshot(string name) {
    if (Environment.GetEnvironmentVariable("LIP_TUI_DUMP") is { Length: > 0 } directory) {
      Dump(
          Path.Join(
              directory,
              $"{name}-{Languages.Code(Context.Language)}-{Terminal.Width}x{Terminal.Height}.txt"),
          name);
    }
  }

  public void Dispose() {
    Terminal.Dispose();
    // An interface that is not managed ends only once its servers have exited, and the
    // servers that the harness made are of no one else: a test that failed before it ended
    // its server would keep the harness waiting, and the files of the server locked. The
    // server of a test is cmd.exe, which exits when it reads "exit".
    if (!_options.ManagedServers || _options.Servers is null) {
      TestClients.EndServers(Servers);
    }

    try {
      Run.Wait(TimeSpan.FromSeconds(30));
    }
    catch (AggregateException) {
      // The test that awaited the interface saw why it failed.
    }

    L.Bind(null);
  }

  private async Task Poll(Func<bool> condition, Func<string> failure) {
    for (int i = 0; i < 600; i++) {
      if (condition()) {
        return;
      }

      // An interface that failed shows nothing more: the test fails with its failure.
      if (Run.IsFaulted) {
        await Run;
      }

      await Task.Delay(25, TestContext.Current.CancellationToken);
    }

    Assert.Fail(failure());
  }
}

/// The clients and the workspaces of the tests that run a real program as the server.
public static class TestClients {
  private const string Prefix = "lip-tui-test-";

  // The workspaces that CmdWorkspace made and Remove has not deleted: the only directories
  // that Remove deletes.
  private static readonly HashSet<string> _roots = new(StringComparer.OrdinalIgnoreCase);

  /// Ends the servers of the tests that still run: cmd.exe exits when it reads "exit". Waits
  /// a few seconds for them, and never fails.
  public static void EndServers(ServerSessions servers) {
    IReadOnlyList<WorkspaceServer> running = servers.Running();
    foreach (WorkspaceServer server in running) {
      server.Send("exit");
    }

    for (int i = 0; i < 100 && running.Any(server => server.Running); i++) {
      Thread.Sleep(50);
    }
  }

  /// Deletes a workspace that CmdWorkspace made, whatever the test left of it: it ends the
  /// servers given, kills the server of the workspace when it still runs, which is the copy
  /// of cmd.exe in it and no other process, and deletes the directory, trying again while a
  /// file of it is locked. It deletes nothing that CmdWorkspace did not make, and takes no
  /// cancellation token: it is for the finally block of a test, which runs after a timeout too.
  public static void Remove(string root, ServerSessions? servers = null) {
    lock (_roots) {
      if (!_roots.Contains(root)) {
        throw new ArgumentException(
            $"{root} is not a workspace that CmdWorkspace made: nothing was deleted.",
            nameof(root));
      }
    }

    if (servers is not null) {
      EndServers(servers);
    }

    for (int attempt = 0; attempt < 50; attempt++) {
      KillServer(root);
      try {
        if (Directory.Exists(root)) {
          Directory.Delete(root, recursive: true);
        }

        lock (_roots) {
          _roots.Remove(root);
        }

        SdkTestHooks.UnbindPath(root);
        CliFileSystem.UnbindPath(root);
        return;
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
        // A file is still locked: the process that was killed is on its way out, or lip
        // run is about to let go of the server lock.
        Thread.Sleep(100);
      }
    }
  }

  /// Deletes every workspace that CmdWorkspace made and that is still there.
  private static void RemoveAll() {
    string[] roots;
    lock (_roots) {
      roots = [.. _roots];
    }

    foreach (string root in roots) {
      try {
        Remove(root);
      }
      catch (Exception) {
        // The process ends: there is no one to tell.
      }
    }
  }

  /// Kills the processes whose program is the server of the workspace at root, and waits for
  /// them to exit.
  private static void KillServer(string root) {
    string program = Path.Join(root, WorkspaceProgram.WindowsServerFileName);
    foreach (System.Diagnostics.Process process in System.Diagnostics.Process.GetProcessesByName(
        Path.GetFileNameWithoutExtension(program))) {
      using (process) {
        try {
          if (string.Equals(
              process.MainModule?.FileName, program, StringComparison.OrdinalIgnoreCase)) {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
          }
        }
        catch (Exception ex) when (ex is InvalidOperationException
            or System.ComponentModel.Win32Exception or NotSupportedException) {
          // It exited meanwhile, or it is a process of someone else that cannot be looked at.
        }
      }
    }
  }

  /// A workspace on the disk whose server, a game of the build windows without a loader, is
  /// cmd.exe, which runs the lines it reads and exits when it reads "exit". Windows only.
  public static string CmdWorkspace() {
    string root = Directory.CreateTempSubdirectory(Prefix).FullName;
    lock (_roots) {
      if (_roots.Count == 0) {
        // What a test left behind, because it was aborted, goes when the tests end.
        AppDomain.CurrentDomain.ProcessExit += (_, _) => RemoveAll();
      }

      _roots.Add(root);
    }

    File.Copy(
        Path.Join(Environment.SystemDirectory, "cmd.exe"),
        Path.Join(root, WorkspaceProgram.WindowsServerFileName));
    Directory.CreateDirectory(Path.Join(root, ".lip"));
    File.WriteAllText(Path.Join(root, ".lip", "state.json"), TuiHarness.StateWithGame);
    return root;
  }

  /// The client of the workspace at root, which prepares no system unless a preparer is
  /// given. Its user configuration is a directory of the test, not that of the user who runs
  /// the tests.
  public static LipWorkspace CmdClient(
      FileSystem fs, IUserInteraction interaction, Func<Stream> hookOutput, string root,
      ISystemPreparer? systemPreparer = null) {
    SdkTestHooks.BindPath(root, fs);
    CliFileSystem.BindPath(root, fs);
    return TuiHarness.CreateWorkspace(
        fs,
        interaction,
        hookOutput,
        root,
        configDir: Path.Join(root, ".lip", "test-user-config"),
        gameProvider: new FakeGameProvider(fs),
        confirmer: new UserInteractionConfirmer(interaction, systemPreparer, () => root));
  }
}

/// An in-memory IEnvironment for tests with an optional custom HTTP transport.
internal sealed class TestEnvironment(HttpMessageHandler? transport = null) : IEnvironment {
  private static readonly HttpMessageHandler s_defaultTransport = new HttpClientHandler();
  public string AppName => "lip";
  public string UserAgent => "lip-test";
  public string Platform => GameSetup.ServerPlatform;
  public string CacheDir => LipDirectories.Cache;
  public string DataDir => LipDirectories.Data;
  public string StateDir => LipDirectories.State;
  public string TimeZone => "UTC";
  public IReadOnlyList<string> Locales => ["en-US"];
  public Uri? ProxyFor(Uri destination) => null;
  public string? GetEnv(string name) => null;
  public HttpMessageHandler Transport => transport ?? s_defaultTransport;
}

/// Minimal delegating HttpMessageHandler backed by a callback.
internal sealed class FakeHttpHandler(
    Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
    : HttpMessageHandler {
  protected override Task<HttpResponseMessage> SendAsync(
      HttpRequestMessage request, CancellationToken cancellationToken) =>
      send(request, cancellationToken);
}

/// Common PlanOutcome instances for TUI tests.
public static class TestOutcomes {
  public static PlanOutcome Changed { get; } = PlanOutcome.Of([
    new PlannedPackage("example.com/pkg", "1.0.0", "install", false, null),
  ]);

  public static PlanOutcome GameInstall { get; } = PlanOutcome.Of([
    new PlannedPackage(
        GameSetup.MinecraftId, "1.21.50", "install", false,
        new Lip.Sdk.Versions.GameVersion("1.21.50", "1.21.50", null, "")),
  ]);

  public static PlanOutcome StateOnly { get; } = PlanOutcome.Of([
    new PlannedPackage("example.com/pkg", "1.0.0", "mark", false, null),
  ]);
}

/// The server setup of the tests: two games, the newest of them for Linux too, and two
/// LeviLamina versions for it; Setup records its calls, and its dry run says that it would ask
/// for the license, as lip setup does, and that the setup would change the workspace.
public sealed class FakeServerSetup(TuiHarness harness) : IServerSetup {
  /// The calls of Setup, as "game build loader loaderVersion dryRun=… acceptEula=…". Lock it
  /// to read it.
  public List<string> Calls { get; } = [];

  /// How many times the versions of the loader were asked for.
  public int LoaderLists { get; private set; }

  /// What Setup returns: what the setup changed, or would change.
  public PlanOutcome Result { get; set; } = TestOutcomes.GameInstall;

  public Task<IReadOnlyList<ServerGameOption>> GameVersions(
      LipWorkspace workspace, CancellationToken cancellationToken = default) =>
      Task.FromResult<IReadOnlyList<ServerGameOption>>([
        new ServerGameOption(SemVersion.Parse("1.21.50"), Windows: true, Linux: true),
        new ServerGameOption(SemVersion.Parse("1.21.40"), Windows: true, Linux: false),
      ]);

  public Task<IReadOnlyList<SemVersion>> LoaderVersions(
      LipWorkspace workspace,
      SemVersion game,
      CancellationToken cancellationToken) {
    LoaderLists++;
    return Task.FromResult<IReadOnlyList<SemVersion>>(
        [SemVersion.Parse("1.1.0"), SemVersion.Parse("1.0.0")]);
  }

  public async Task<PlanOutcome> Setup(
      LipWorkspace workspace, Lip.Sdk.Engine.SetupRequest request, OperationRun run) {
    string build = request.Build == GameSetup.LinuxBuild ? "Linux" : "Windows";
    lock (Calls) {
      Calls.Add($"{request.Game} {build} {request.Loader} {request.LoaderVersion}"
          + $" dryRun={run.DryRun} acceptEula={run.AcceptEula}");
    }

    if (run.DryRun) {
      await harness.InteractionOf(workspace).PrintInfo(GameSetup.EulaDryRunMessage + ".");
    }

    return Result;
  }
}
