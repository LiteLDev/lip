using Semver;

namespace Lip.Sdk.Host;

/// The hook commands of a package that the user has not let run (prot/lip-workspace.7.scd,
/// "Confirming hook commands"): Identity and Version of the package, whether it is being
/// uninstalled, and its commands, each "stage: command".
public sealed record HookConfirmation(
    string Identity,
    string Version,
    bool Uninstall,
    IReadOnlyList<string> Commands);

/// Asks the user for what the SDK may not decide alone (prot/lip-sdk.3.scd, "Host interfaces",
/// Confirmer).
public interface IConfirmer {
  /// Whether the user lets the hook commands of the packages, those that need a confirmation,
  /// run (prot/lip-workspace.7.scd, "Confirming hook commands"). The SDK asks it whenever the
  /// operation runs hook commands, before it starts to change the workspace: also when no
  /// package needs a confirmation (packages is then empty), and also when the user gave -y, or
  /// confirmed the plan, so that the answer is yes whatever the host answers. What it throws, the
  /// operation throws as it is, having changed nothing.
  Task<bool> ConfirmHooksAsync(
      IReadOnlyList<HookConfirmation> packages, CancellationToken cancellationToken);

  /// Whether the user lets the operation install the game of version wanted in the workspace
  /// (IGameProvider.InstallAsync): current is the version installed, which it replaces, or null
  /// when none is. When the user declines, the operation fails and changes nothing.
  Task<bool> ConfirmGameAsync(
      SemVersion? current, SemVersion wanted, CancellationToken cancellationToken);
}
