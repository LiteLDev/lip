using Lip.Sdk.Internal.Versions;

namespace Lip.Sdk;

/// The hook commands of a package that the user has not let run (protocol/lip-workspace.7.scd,
/// "Confirming hook commands"): Identity and Version of the package, whether it is being
/// uninstalled, and its commands, each "stage: command".
public sealed record HookConfirmation(
    string Identity,
    string Version,
    bool Uninstall,
    IReadOnlyList<string> Commands);

/// Asks the user for what the SDK may not decide alone (protocol/lip-sdk.3.scd, "Host interfaces",
/// Confirmer).
public interface IConfirmer {
  /// Whether the user lets the hook commands of the packages, those that need a confirmation,
  /// run (protocol/lip-workspace.7.scd, "Confirming hook commands"). The SDK asks it whenever the
  /// operation runs hook commands, before it starts to change the workspace: also when no
  /// package needs a confirmation (packages is then empty), and also when the user gave -y, or
  /// confirmed the plan, so that the answer is yes whatever the host answers. What it throws, the
  /// operation throws as it is, having changed nothing.
  Task<bool> ConfirmHooksAsync(
      IReadOnlyList<HookConfirmation> packages, CancellationToken cancellationToken);

  /// Whether the user lets the operation install the game wanted in the workspace
  /// (IGameProvider.InstallAsync): current is the game installed, which it replaces, or null
  /// when none is. When the user declines, the operation fails and changes nothing.
  Task<bool> ConfirmGameAsync(
      GameVersion? current, GameVersion wanted, CancellationToken cancellationToken);
}

/// The ready-made confirmer of a host that can ask nobody and assumes yes (protocol/lip-sdk.3.scd,
/// "Unattended hosts"): it lets the hook commands run, and never lets an operation install or
/// change the game, whose license is never accepted on nobody's behalf. A host that does not
/// assume yes answers ConfirmHooksAsync with false itself.
public sealed class Unattended : IConfirmer {
  /// True.
  public Task<bool> ConfirmHooksAsync(
      IReadOnlyList<HookConfirmation> packages, CancellationToken cancellationToken) =>
      Task.FromResult(true);

  /// False.
  public Task<bool> ConfirmGameAsync(
      GameVersion? current, GameVersion wanted, CancellationToken cancellationToken) =>
      Task.FromResult(false);
}
