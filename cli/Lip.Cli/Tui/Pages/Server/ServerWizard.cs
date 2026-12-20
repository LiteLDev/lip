using Lip.Cli.Host;
using Lip.Cli.Modules.Catalog;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Sdk.Engine;
using Lip.Sdk.Versions;
using Semver;

namespace Lip.Cli.Tui.Pages.Server;

/// The choices of a setup of the selected workspace, one dialog after the other
/// (protocol/lip-tui.1.scd, "Server setup"): the game version, the build and the loader.
internal sealed class ServerWizard(AppContext context, Func<bool> runsLinuxServer) {
  private static readonly TimeSpan _supportWait = TimeSpan.FromSeconds(3);

  private sealed record Installed(string? Game, GameBuild? Build, string? Loader);

  private sealed class Flow {
    public Task<Detail?>? LoaderDetail { get; set; }

    public volatile bool SupportWasSlow;
  }

  private sealed record Target(string Directory, Flow Flow, Installed? Has = null);

  private sealed record Offer(
      bool ServerRuns,
      IReadOnlyList<ServerGameOption> Versions,
      Installed? Has,
      Detail? LoaderDetail);

  private sealed record Choices(
      Target Target,
      LipWorkspace Client,
      IReadOnlyList<ServerGameOption> Versions,
      Detail? LoaderDetail,
      Action? Back);

  public void Start() => ReadGames(new Target(context.Workspace, new Flow()), back: null);

  private void ReadGames(Target target, Action? back) {
    LipWorkspace client = context.ClientFor(target.Directory);
    IServerSetup setup = context.ServerSetup;
    AppContext shell = context;
    Flow flow = target.Flow;
    Task<Detail?> loaderDetail = flow.LoaderDetail ??= ReadLoaderDetail(context.Catalog);
    Read(
        SetupText.ReadingGames,
        async token => {
          if (await Task.Run(() => shell.ServerRunsNow(target.Directory), token)) {
            return new Offer(ServerRuns: true, [], null, null);
          }

          IReadOnlyList<ServerGameOption> versions =
              await setup.GameVersions(client, token);
          Installed has = await ReadInstalled(client, token);
          Detail? known = null;
          try {
            known = await loaderDetail.WaitAsync(
                flow.SupportWasSlow ? TimeSpan.Zero : _supportWait, token);
          }
          catch (TimeoutException) {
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

          List<ServerGameOption> versions = [.. read.Versions.Where(v => Builds(v).Count > 0)];
          if (versions.Count == 0) {
            back?.Invoke();
            context.Message(SetupText.SetUpTitle, SetupText.NoGames, Theme.Bad);
            return;
          }

          int game = versions.FindIndex(v => v.Version.ToString() == read.Has?.Game);
          ChooseGame(
              new Choices(target with { Has = read.Has }, client, versions, read.LoaderDetail, back),
              Math.Max(0, game));
        },
        back);
  }

  private static async Task<Detail?> ReadLoaderDetail(CatalogClient catalog) {
    try {
      return await Task.Run(() => catalog.DetailAsync(GameSetup.LoaderRepository));
    }
    catch (Exception) {
      return null;
    }
  }

  private static bool SupportsGame(Detail? loaderDetail, SemVersion game) {
    if (loaderDetail is null) {
      return false;
    }

    GameVersion gv = Versions.ParseGame(game.ToString())
        ?? new GameVersion(
            game.ToString(),
            $"{game.Major}.{game.Minor}.{game.Patch}",
            game.IsPrerelease ? game.ToString() : null,
            "windows");
    return loaderDetail.Versions.Any(v =>
        v.Variants.TryGetValue("", out IReadOnlyList<Entry>? entries)
        && entries.Any(e => e.Side == "server"
            && (e.Platform.Length == 0 || e.Platform == GameSetup.ServerPlatform)
            && e.Deps.Any(d => GameSetup.IsGameId(d.Key) && Versions.GameSatisfies(gv, d.Value))));
  }

  private static async Task<Installed> ReadInstalled(LipWorkspace client, CancellationToken ct) {
    try {
      Engine engine = await client.OpenEngineAsync(ct);
      GameVersion? game = await engine.GameAsync(ct);
      IReadOnlyList<InstalledPackage> packages = await engine.PackagesAsync(ct);
      InstalledPackage? loader = packages.FirstOrDefault(
          p => GameSetup.IsLoaderRepository(p.Id));
      GameBuild? build = game is null ? null
          : string.Equals(game.BuildHint, "linux", StringComparison.OrdinalIgnoreCase)
              ? GameBuild.Linux
              : GameBuild.Windows;
      return new Installed(game?.Patch ?? game?.Release, build, loader?.Version);
    }
    catch (Exception) {
      return new Installed(null, null, null);
    }
  }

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

  private void ChooseGame(Choices choices, int selected) {
    IReadOnlyList<ServerGameOption> versions = choices.Versions;
    Detail? support = choices.LoaderDetail;
    string installed = choices.Target.Has?.Game ?? "";
    int widest = versions.Max(v => v.Version.ToString().Length);
    int column = Math.Max(
        TextWidth.Of(SetupText.HasLoader), TextWidth.Of(SetupText.HasNoLoader));
    bool builds = versions.Any(v => Builds(v).Count > 1);
    context.Show(new ChoiceDialog(
        SetupText.GameVersion,
        [
          .. versions.Select((v, i) => {
            bool? loader = support is null ? null : SupportsGame(support, v.Version);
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
        choices.Target.Has?.Build == GameBuild.Linux && !runsLinuxServer()
            ? SetupText.LinuxNotHere
            : null));
  }

  private void ChooseBuild(Choices choices, int game, int? selected) {
    ServerGameOption version = choices.Versions[game];
    List<GameBuild> builds = Builds(version);
    void ToGame() => ChooseGame(choices, game);
    if (builds.Count == 1) {
      Chosen(choices, version.Version, builds[0], ToGame);
      return;
    }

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

  private void Chosen(Choices choices, SemVersion game, GameBuild build, Action back) {
    if (build == GameBuild.Linux) {
      Finish(
          choices.Target,
          new SetupRequest(game.ToString(), "linux", Loader: false, null, []));
    } else {
      ReadLoaders(choices.Target, choices.Client, game, back);
    }
  }

  private void ReadLoaders(Target target, LipWorkspace client, SemVersion game, Action back) {
    IServerSetup setup = context.ServerSetup;
    Read(
        SetupText.ReadingLoaders,
        token => setup.LoaderVersions(client, game, token),
        loaders => ChooseLoader(target, game, loaders, back),
        back);
  }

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
                target,
                new SetupRequest(game.ToString(), "windows", Loader: true, loaders[chosen].ToString(), []));
          } else if (chosen == loaders.Count) {
            Finish(
                target,
                new SetupRequest(game.ToString(), "windows", Loader: false, null, []));
          } else {
            back();
          }
        },
        back,
        LoaderOf(target, loaders),
        none ? SetupText.NoLoaderFits : null));
  }

  private static int LoaderOf(Target target, IReadOnlyList<SemVersion> loaders) {
    int has = target.Has?.Loader is { } loader
        ? loaders.ToList().FindIndex(v => v.ToString() == loader)
        : -1;
    return has < 0 ? loaders.Count : has;
  }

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
    LipWorkspace client = context.Client;
    IServerSetup setup = context.ServerSetup;
    GameBuild reqBuild = request.Build == "linux" ? GameBuild.Linux : GameBuild.Windows;
    context.PlanAndRun(
        target.Has?.Build is { } has && has != reqBuild
            ? SetupText.SetUpBuildTitle(GameSetup.Name(reqBuild))
            : SetupText.SetUpTitle,
        run => setup.Setup(client, request, run),
        targetWorkspace: client);
  }

  private List<GameBuild> Builds(ServerGameOption version) => [
    .. ((GameBuild[])[GameBuild.Windows, GameBuild.Linux]).Where(
        build => version.Has(build) && (build != GameBuild.Linux || runsLinuxServer())),
  ];
}
