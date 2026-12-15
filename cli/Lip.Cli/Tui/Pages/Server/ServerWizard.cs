using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Core.Catalog;
using Lip.Core.Mcmod;
using Lip.Core.PublicApi;
using Semver;

namespace Lip.Cli.Tui.Pages.Server;

/// The choices of a setup of the selected workspace, one dialog after the other
/// (protocol/lip-tui.md, "Server setup"): the game version, the build and the loader; then lip
/// sets the workspace up as lip setup does. Each step starts on what the workspace has. Esc in
/// a step goes back to the step before it, and in the first step ends the wizard, which then
/// changed nothing; what a step offers that cannot be read is said, and the wizard is back at
/// the step before.
///
/// The build linux is offered only where lip runs the Linux server, which runsLinuxServer
/// tells. A game version without a build that can be chosen here is not listed, and the build
/// is not asked for when the game version has one such build only. Nothing is set up in a
/// directory whose server runs. Everything that a wizard reads and carries out is in one
/// session, so that nothing is read twice.
///
/// A workspace of the build linux on a system where lip does not run the Linux server: the
/// build linux is not offered there (protocol/lip-tui.md, "Server setup", step 2), and a setup
/// of the build windows is what lip setup defines for any workspace
/// (protocol/lip-setup.md, "Setting up": the game of the other build is uninstalled). So the
/// wizard goes on with the build windows, and says so before the user chooses: in the game
/// version step, and in the title of the plan, which names the build whenever the setup
/// changes it.
///
/// Whether a game version has a LeviLamina, for the list of the game versions, and which
/// versions of LeviLamina fit it, for the loader step, are both read from the file of
/// LeviLamina in the catalogue (protocol/lip-tui.md, "Server setup"); the list does not wait
/// for it long, and goes without it when it is slow or cannot be read. The loader step is the
/// one that counts: when no version fits, it says so, and offers to go on without a loader or
/// to go back; when the file cannot be read, it says why, and is back at the game version.
internal sealed class ServerWizard(AppContext context, Func<bool> runsLinuxServer) {
  // How long the game versions wait for what the catalogue tells of LeviLamina, once they are
  // read: the list is shown without it after that. A wizard waits so once.
  private static readonly TimeSpan _supportWait = TimeSpan.FromSeconds(3);

  /// What a workspace has of what a setup chooses, each null when it has none: the version of
  /// its game, its build, and the version of its loader.
  private sealed record Installed(string? Game, GameBuild? Build, string? Loader);

  /// One run of the wizard, from its first step to its end: the session of everything that
  /// it reads and carries out, and which game versions have a LeviLamina, which is read from
  /// the catalogue once, and is null when the catalogue cannot be read.
  private sealed class Flow {
    public OperationSession Session { get; } = new();

    public Task<LoaderSupport?>? Support { get; set; }

    /// Whether the game versions were once shown without what the catalogue tells, which
    /// was slow: they do not wait for it again.
    public volatile bool SupportWasSlow;
  }

  /// The workspace to set up, and what it has now, which is what each step starts on.
  private sealed record Target(string Directory, Flow Flow, Installed? Has = null);

  /// What was read for the game versions: whether the server of the workspace runs, so that
  /// it cannot be set up, or the versions of the builds list, what the workspace has, and which
  /// versions have a LeviLamina, null when the catalogue did not tell.
  private sealed record Offer(
      bool ServerRuns,
      IReadOnlyList<GameVersion> Versions,
      Installed? Has,
      LoaderSupport? Support);

  /// What the steps after the directory choose from: the game versions that have a build for
  /// this system, which of them have a LeviLamina when the catalogue told, and the step
  /// before the game version.
  private sealed record Choices(
      Target Target,
      LipClient Client,
      IReadOnlyList<GameVersion> Versions,
      LoaderSupport? Support,
      Action? Back);

  /// Sets up the selected workspace: a game for one that has none, or another game or loader.
  public void Start() => ReadGames(new Target(context.Workspace, new Flow()), back: null);

  private void ReadGames(Target target, Action? back) {
    LipClient client = context.ClientFor(target.Directory);
    IServerSetup setup = context.ServerSetup;
    AppContext shell = context;
    Flow flow = target.Flow;
    OperationSession session = flow.Session;
    // The catalogue is read while the game versions are, once for the wizard.
    Task<LoaderSupport?> support = flow.Support ??= ReadSupport(context.Catalog);
    Read(
        SetupText.ReadingGames,
        async token => {
          if (await Task.Run(() => shell.ServerRunsNow(target.Directory), token)) {
            return new Offer(ServerRuns: true, [], null, null);
          }

          IReadOnlyList<GameVersion> versions =
              await setup.GameVersions(client, session).WaitAsync(token);
          // The steps start on what the workspace has.
          Installed has = await ReadInstalled(client).WaitAsync(token);
          LoaderSupport? known = null;
          try {
            known = await support.WaitAsync(
                flow.SupportWasSlow ? TimeSpan.Zero : _supportWait, token);
          }
          catch (TimeoutException) {
            // The list goes without what the catalogue is slow to tell.
            flow.SupportWasSlow = true;
          }

          return new Offer(ServerRuns: false, versions, has, known);
        },
        read => {
          if (read.ServerRuns) {
            back?.Invoke();
            context.Message(SetupText.SetUpTitle, CommonText.StopServerFirst, Theme.Warning);
            return;
          }

          // A game version that has no build for this system cannot be set up here.
          List<GameVersion> versions = [.. read.Versions.Where(v => Builds(v).Count > 0)];
          if (versions.Count == 0) {
            back?.Invoke();
            context.Message(SetupText.SetUpTitle, SetupText.NoGames, Theme.Bad);
            return;
          }

          int game = versions.FindIndex(v => v.Version.ToString() == read.Has?.Game);
          ChooseGame(
              new Choices(target with { Has = read.Has }, client, versions, read.Support, back),
              Math.Max(0, game));
        },
        back);
  }

  /// Which game versions have a LeviLamina, as the catalogue tells in one request; null when
  /// the catalogue cannot be read, which is not a failure of the wizard.
  private static async Task<LoaderSupport?> ReadSupport(ModCatalogClient catalog) {
    try {
      return await Task.Run(() => catalog.GetLoaderSupport());
    }
    catch (Exception) {
      return null;
    }
  }

  /// The game and the loader that a workspace has. A workspace that cannot be read has none
  /// that the wizard knows of, and says why when it is set up.
  private static async Task<Installed> ReadInstalled(LipClient client) {
    try {
      IReadOnlyList<InstalledPackage> packages = await client.ListPackages();
      InstalledPackage? game = packages.FirstOrDefault(
          p => BedrockServer.IsRepository(p.Identity.Split('#')[0]));
      InstalledPackage? loader = packages.FirstOrDefault(
          p => GameSetup.IsLoaderRepository(p.Identity.Split('#')[0]));
      GameBuild? build = game is null ? null
          : game.Identity.EndsWith('#' + BedrockServer.LinuxVariant, StringComparison.Ordinal)
              ? GameBuild.Linux
              : GameBuild.Windows;
      return new Installed(game?.Version, build, loader?.Version);
    }
    catch (Exception) {
      return new Installed(null, null, null);
    }
  }

  /// Reads what a step offers, with its progress shown. When the user cancels the reading, or
  /// it fails, which is then shown, the wizard is back at the step before.
  private void Read<T>(
      string title, Func<CancellationToken, Task<T>> read, Action<T> done, Action? back) =>
      context.RunOperation<(T? Value, Exception? Failure)>(
          title,
          async token => {
            try {
              return (await read(token), null);
            }
            catch (Exception ex) {
              return (default, ex);
            }
          },
          result => {
            if (result.Failure is null) {
              done(result.Value!);
              return;
            }

            back?.Invoke();
            if (result.Failure is not OperationCanceledException) {
              context.ShowFailure(title, result.Failure);
            }
          },
          cancellable: true);

  /// The game versions, each with whether it has a LeviLamina, in a column of its own, when
  /// the catalogue told; with its build, when it has one only and others have more that can
  /// be chosen on this system; and with what it is: the newest, a preview, the one that the
  /// workspace has.
  private void ChooseGame(Choices choices, int selected) {
    IReadOnlyList<GameVersion> versions = choices.Versions;
    LoaderSupport? support = choices.Support;
    string installed = choices.Target.Has?.Game ?? "";
    int widest = versions.Max(v => v.Version.ToString().Length);
    int column = Math.Max(
        TextWidth.Of(SetupText.HasLoader), TextWidth.Of(SetupText.HasNoLoader));
    bool builds = versions.Any(v => Builds(v).Count > 1);
    context.Show(new ChoiceDialog(
        SetupText.GameVersion,
        [
          .. versions.Select((v, i) => {
            bool? loader = support?.Supports(v.Version);
            // What follows the version, each two columns after what is before it.
            List<(string Text, Style Style)> marks = [];
            if (loader is { } has) {
              marks.Add((
                  Cells.Pad(has ? SetupText.HasLoader : SetupText.HasNoLoader, column),
                  has ? Theme.Good : Theme.Muted));
            }

            if (builds && Builds(v) is [GameBuild only]) {
              marks.Add((SetupText.OnlyBuild(GameSetup.Name(only)), Theme.Muted));
            }

            if (i == 0) {
              marks.Add((SetupText.Newest, Theme.Good));
            }

            if (v.Version.IsPrerelease) {
              marks.Add((SetupText.Prerelease, Theme.Warning));
            }

            if (v.Version.ToString() == installed) {
              marks.Add((SetupText.Installed, Theme.Accent));
            }

            StyledLine line = new(v.Version.ToString().PadRight(widest), Theme.Strong);
            foreach ((string text, Style style) in marks) {
              line.Add("  ").Add(text, style);
            }

            return new ChoiceItem(
                line,
                loader is null ? null
                    : loader.Value ? SetupText.HasLoaderDetail
                    : SetupText.HasNoLoaderDetail);
          }),
        ],
        chosen => ChooseBuild(choices, chosen, null),
        choices.Back,
        selected,
        // The build linux of the workspace is not offered here: said before anything is chosen.
        choices.Target.Has?.Build == GameBuild.Linux && !runsLinuxServer()
            ? SetupText.LinuxNotHere
            : null));
  }

  /// Asks for the build of the game version at an index, unless one only can be chosen on
  /// this system, which is then the build.
  private void ChooseBuild(Choices choices, int game, int? selected) {
    GameVersion version = choices.Versions[game];
    List<GameBuild> builds = Builds(version);
    void ToGame() => ChooseGame(choices, game);
    if (builds.Count == 1) {
      Chosen(choices, version.Version, builds[0], ToGame);
      return;
    }

    // Unless the user comes back to the build that they chose, the one that the workspace
    // has is selected when the game version has it.
    int start = selected
        ?? (choices.Target.Has?.Build is { } has ? Math.Max(0, builds.IndexOf(has)) : 0);
    context.Show(new ChoiceDialog(
        SetupText.Build,
        [
          .. builds.Select(b => new ChoiceItem(
              GameSetup.Name(b),
              b == GameBuild.Linux ? SetupText.LinuxDetail : SetupText.WindowsDetail)),
        ],
        chosen => Chosen(
            choices, version.Version, builds[chosen], () => ChooseBuild(choices, game, chosen)),
        ToGame,
        start));
  }

  /// The game version and its build are chosen: the loader is next for the build windows.
  private void Chosen(Choices choices, SemVersion game, GameBuild build, Action back) {
    if (build == GameBuild.Linux) {
      // LeviLamina has no Linux build (protocol/lip-setup.md, "Setting up").
      Finish(choices.Target, new SetupRequest(game, GameBuild.Linux, Loader: false));
    } else {
      ReadLoaders(choices.Target, choices.Client, game, back);
    }
  }

  private void ReadLoaders(Target target, LipClient client, SemVersion game, Action back) {
    IServerSetup setup = context.ServerSetup;
    OperationSession session = target.Flow.Session;
    Read(
        SetupText.ReadingLoaders,
        token => setup.LoaderVersions(client, game, token, session),
        loaders => ChooseLoader(target, game, loaders, back),
        back);
  }

  /// The versions of LeviLamina that fit the game version, then "No loader". When none fits,
  /// whatever the list of the game versions said, the step says so and offers "No loader" or
  /// to go back, which Esc does too.
  private void ChooseLoader(
      Target target, SemVersion game, IReadOnlyList<SemVersion> loaders, Action back) {
    bool none = loaders.Count == 0;
    List<ChoiceItem> items = [
      .. loaders.Select((v, i) => new ChoiceItem(
          new StyledLine()
              .Add($"LeviLamina {v}", Theme.Strong)
              .Add(i == 0 ? "  " + SetupText.Newest : "", Theme.Good),
          SetupText.LoaderDetail)),
      new ChoiceItem(SetupText.NoLoader, SetupText.NoLoaderDetail),
    ];
    if (none) {
      items.Add(new ChoiceItem(SetupText.Back, SetupText.BackDetail));
    }

    context.Show(new ChoiceDialog(
        SetupText.Loader,
        items,
        chosen => {
          if (chosen < loaders.Count) {
            Finish(
                target, new SetupRequest(game, GameBuild.Windows, Loader: true, loaders[chosen]));
          } else if (chosen == loaders.Count) {
            Finish(target, new SetupRequest(game, GameBuild.Windows, Loader: false));
          } else {
            back();
          }
        },
        back,
        LoaderOf(target, loaders),
        none ? SetupText.NoLoaderFits : null));
  }

  /// The row of the loaders that the dialog starts on: the loader that the workspace has, when
  /// it is listed, and otherwise "No loader", as lip setup has none unless it is asked for one
  /// (protocol/lip-tui.md, "Server setup").
  private static int LoaderOf(Target target, IReadOnlyList<SemVersion> loaders) {
    int has = target.Has?.Loader is { } loader
        ? loaders.ToList().FindIndex(v => v.ToString() == loader)
        : -1;
    return has < 0 ? loaders.Count : has;
  }

  /// Sets the workspace up, in the session of the wizard, unless its server runs by now, which
  /// is looked for once more. The workspace is selected again first, should another one be.
  private void Finish(Target target, SetupRequest request) {
    AppContext shell = context;
    context.RunOperation(
        SetupText.SetUpTitle,
        _ => Task.Run(() => shell.ServerRunsNow(target.Directory)),
        runs => {
          if (runs) {
            context.Message(SetupText.SetUpTitle, CommonText.StopServerFirst, Theme.Warning);
          } else {
            context.SwitchWorkspace(target.Directory, () => SetUp(target, request));
          }
        });
  }

  private void SetUp(Target target, SetupRequest request) {
    LipClient client = context.Client;
    IServerSetup setup = context.ServerSetup;
    // A server that started meanwhile is seen there, and the setup is refused.
    context.PlanAndRun(
        // A setup that changes the build of the workspace names the build it sets up.
        target.Has?.Build is { } has && has != request.Build
            ? SetupText.SetUpBuildTitle(GameSetup.Name(request.Build))
            : SetupText.SetUpTitle,
        run => setup.Setup(client, request, run),
        session: target.Flow.Session);
  }

  /// The builds of a game version that can be chosen on this system: those that the builds
  /// list has, linux only where lip runs the Linux server (protocol/lip-tui.md, "Server setup").
  private List<GameBuild> Builds(GameVersion version) => [
    .. ((GameBuild[])[GameBuild.Windows, GameBuild.Linux]).Where(
        build => version.Has(build) && (build != GameBuild.Linux || runsLinuxServer())),
  ];
}
