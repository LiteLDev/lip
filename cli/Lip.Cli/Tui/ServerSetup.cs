using Lip.Cli.Host;
using Lip.Sdk.Mcmod;
using Lip.Sdk.PublicApi;
using Semver;
using GameVersion = Lip.Sdk.Mcmod.GameVersion;

namespace Lip.Cli.Tui;

/// What the interface needs of lip to set up a server (prot/lip-tui.1.scd, "Server setup"): the
/// versions of the game, the versions of LeviLamina that fit one, which the file of LeviLamina
/// in the catalogue tells, and lip setup, each with the client of the directory of the server.
/// Give the three the same session, and the setup reads of the network only what reading the
/// versions did not.
public interface IServerSetup {
  Task<IReadOnlyList<GameVersion>> GameVersions(
      LipClient client, OperationSession? session = null);

  Task<IReadOnlyList<SemVersion>> LoaderVersions(
      LipClient client,
      SemVersion game,
      CancellationToken cancellationToken,
      OperationSession? session = null);

  /// lip setup, as AppContext.PlanAndRun carries it out: its plan is confirmed by the user
  /// when it is not a dry run. Returns what it changed, or would change.
  Task<OperationResult> Setup(LipClient client, SetupRequest request, OperationRun run);
}

/// The server setup of LipClient.
public sealed class ClientServerSetup : IServerSetup {
  public static readonly ClientServerSetup Instance = new();

  private ClientServerSetup() {
  }

  public Task<IReadOnlyList<GameVersion>> GameVersions(
      LipClient client, OperationSession? session = null) =>
      client.GameVersions(session);

  public Task<IReadOnlyList<SemVersion>> LoaderVersions(
      LipClient client,
      SemVersion game,
      CancellationToken cancellationToken,
      OperationSession? session = null) =>
      client.LoaderVersions(game, cancellationToken, session);

  /// As lip setup does (SetupCommand): lip agrees to change the game when the user accepts its
  /// license.
  public async Task<OperationResult> Setup(
      LipClient client, SetupRequest request, OperationRun run) {
    LipClients.UseOptions(
        client, acceptRosettaLicense: false, assumeYes: false, GameConsent.License,
        run.AcceptEula);
    try {
      return await client.Setup(
          request, run.DryRun, run.Token, run.AcceptEula, confirmed: true, run.Session);
    }
    finally {
      // The other operations of the client are not setups.
      LipClients.UseOptions(client, acceptRosettaLicense: false, assumeYes: false);
    }
  }
}
