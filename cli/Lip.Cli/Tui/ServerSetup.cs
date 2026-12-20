using Lip.Cli.Host;
using Lip.Cli.Modules.Catalog;
using Lip.Sdk.Engine;
using Lip.Sdk.Versions;
using Semver;

namespace Lip.Cli.Tui;

/// A version of the game offered for server setup (protocol/lip-tui.1.scd, "Server setup"): whether it
/// has Windows and/or Linux server builds.
public sealed record ServerGameOption(SemVersion Version, bool Windows, bool Linux) {
  public bool Has(GameBuild build) => build == GameBuild.Linux ? Linux : Windows;
}

/// What the interface needs of lip to set up a server (protocol/lip-tui.1.scd, "Server setup").
public interface IServerSetup {
  Task<IReadOnlyList<ServerGameOption>> GameVersions(
      LipWorkspace workspace, CancellationToken cancellationToken = default);

  Task<IReadOnlyList<SemVersion>> LoaderVersions(
      LipWorkspace workspace,
      SemVersion game,
      CancellationToken cancellationToken);

  Task<PlanOutcome> Setup(LipWorkspace workspace, SetupRequest request, OperationRun run);
}

/// Default server setup using Lip.Sdk.Catalog.CatalogClient and Lip.Sdk.Engine.Engine.
public sealed class ClientServerSetup : IServerSetup {
  public static readonly ClientServerSetup Instance = new();

  private ClientServerSetup() {
  }

  public async Task<IReadOnlyList<ServerGameOption>> GameVersions(
      LipWorkspace workspace, CancellationToken cancellationToken = default) {
    IReadOnlyList<GameVersion> win = await workspace.Catalog.GameVersionsAsync(
        "server", "win-x64", cancellationToken);
    IReadOnlyList<GameVersion> linux = await workspace.Catalog.GameVersionsAsync(
        "server", "linux-x64", cancellationToken);

    Dictionary<string, (bool Win, bool Lin)> byVersion = new(StringComparer.Ordinal);
    void Add(IEnumerable<GameVersion> list, bool isLinux) {
      foreach (GameVersion g in list) {
        foreach (string name in g.Patch is { } p ? (string[])[g.Release, p] : [g.Release]) {
          (bool w, bool l) = byVersion.GetValueOrDefault(name);
          byVersion[name] = isLinux ? (w, true) : (true, l);
        }
      }
    }

    Add(win, isLinux: false);
    Add(linux, isLinux: true);

    List<ServerGameOption> parsed = [];
    foreach ((string key, (bool w, bool l)) in byVersion) {
      if (SemVersion.TryParse(key, SemVersionStyles.Strict, out SemVersion? v)) {
        parsed.Add(new ServerGameOption(v, w, l));
      }
    }

    return [
      .. parsed.Where(o => !o.Version.IsPrerelease)
          .OrderByDescending(o => o.Version, SemVersion.PrecedenceComparer)
          .Concat(parsed.Where(o => o.Version.IsPrerelease)
              .OrderByDescending(o => o.Version, SemVersion.PrecedenceComparer)),
    ];
  }

  public async Task<IReadOnlyList<SemVersion>> LoaderVersions(
      LipWorkspace workspace,
      SemVersion game,
      CancellationToken cancellationToken) {
    Detail loader = await workspace.Catalog.DetailAsync(
        GameSetup.LoaderRepository, cancellationToken);
    GameVersion gameVer = Versions.ParseGame(game.ToString())
        ?? new GameVersion(game.ToString(), $"{game.Major}.{game.Minor}.{game.Patch}",
            game.IsPrerelease ? game.ToString() : null, "windows");
    List<(SemVersion Version, bool Prerelease)> matching = [];
    foreach (DetailVersion v in loader.Versions) {
      if (!SemVersion.TryParse(v.Version, SemVersionStyles.Strict, out SemVersion? semver)) {
        continue;
      }

      if (v.Variants.TryGetValue("", out IReadOnlyList<Entry>? entries)
          && entries.Any(e => e.Side == "server"
              && (e.Platform.Length == 0 || e.Platform == GameSetup.ServerPlatform)
              && e.Deps.Any(d => GameSetup.IsGameId(d.Key)
                  && Versions.GameSatisfies(gameVer, d.Value)))) {
        matching.Add((semver, Versions.IsPrerelease(v.Version)));
      }
    }

    return [.. matching.OrderBy(m => m.Prerelease ? 1 : 0).Select(m => m.Version)];
  }

  public async Task<PlanOutcome> Setup(
      LipWorkspace workspace, SetupRequest request, OperationRun run) {
    if (run.DryRun) {
      return PlanOutcome.Of(await run.Engine.PlanSetupAsync(request, run.Token));
    }

    LipClients.UseOptions(
        workspace, acceptRosettaLicense: false, assumeYes: false, GameConsent.License,
        run.AcceptEula);
    try {
      bool ignoreScripts = await workspace.IgnoreScriptsAsync(false, run.Token);
      await run.Engine.SetupAsync(
          request, new OperationOptions(DryRun: false, IgnoreScripts: ignoreScripts), run.Token);
      return PlanOutcome.Empty;
    }
    finally {
      LipClients.UseOptions(workspace, acceptRosettaLicense: false, assumeYes: false);
    }
  }
}
