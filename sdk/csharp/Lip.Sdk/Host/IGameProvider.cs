using Semver;

namespace Lip.Sdk.Host;

/// Installs the game of a workspace for the SDK (prot/lip-sdk.3.scd, "Host interfaces",
/// GameProvider; prot/lip-package.7.scd, "Dependency kinds"): what satisfies the virtual
/// dependency github.com/LiteLDev/minecraft, and its legacy alias github.com/LiteLDev/bds. lip
/// installs the server; a launcher, the client.
public interface IGameProvider {
  /// The version of the game installed in the workspace whose root is workspace, or null when
  /// none is.
  SemVersion? Installed(string workspace);

  /// Installs the game of a version (prot/lip-package.7.scd, "Game versions") in the workspace,
  /// replacing the one installed. buildHint names the build: windows, linux or "" for that of the
  /// host. progress, when given, receives the progress.
  Task InstallAsync(
      string workspace,
      SemVersion version,
      string buildHint,
      IProgress<Progress>? progress,
      CancellationToken cancellationToken);

  /// Uninstalls the game installed in the workspace; does nothing when none is.
  Task UninstallAsync(
      string workspace, IProgress<Progress>? progress, CancellationToken cancellationToken);
}
