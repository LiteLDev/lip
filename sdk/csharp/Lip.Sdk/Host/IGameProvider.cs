using Lip.Sdk.Versions;

namespace Lip.Sdk.Host;

/// Installs the game of a workspace for the SDK (prot/lip-sdk.3.scd, "Host interfaces",
/// GameProvider; prot/lip-package.7.scd, "Dependency kinds"): what satisfies the virtual
/// dependency github.com/LiteLDev/minecraft, and its legacy alias github.com/LiteLDev/bds. lip
/// installs the server; a launcher, the client. The SDK never uninstalls the game.
public interface IGameProvider {
  /// The game installed in the workspace whose root is workspace, or null when none is.
  Task<GameVersion?> InstalledAsync(string workspace, CancellationToken cancellationToken);

  /// Installs the game version (prot/lip-package.7.scd, "Game versions") in the workspace,
  /// replacing the one installed. build is the build hint, as the variant of the dependency
  /// names it (minecraft#v, bds#v): windows, linux, or "" for the one the host chooses.
  /// progress, when given, receives the progress.
  Task InstallAsync(
      string workspace,
      GameVersion version,
      string build,
      IProgress<Progress>? progress,
      CancellationToken cancellationToken);
}
