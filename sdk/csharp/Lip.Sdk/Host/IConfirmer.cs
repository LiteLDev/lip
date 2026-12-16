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
  /// Whether the user lets the hook commands of the packages run.
  Task<bool> ConfirmHooksAsync(
      IReadOnlyList<HookConfirmation> packages, CancellationToken cancellationToken);

  /// Whether the user lets the operation install the game of version wanted in the workspace
  /// (IGameProvider.InstallAsync): current is the version installed, which it replaces, or null
  /// when none is. When the user declines, the operation fails and changes nothing.
  Task<bool> ConfirmGameAsync(
      SemVersion? current, SemVersion wanted, CancellationToken cancellationToken);
}
