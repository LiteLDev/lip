using Lip.Sdk.Internal.Versions;

namespace Lip.Sdk;

/// The game of a workspace (protocol/lip-sdk.3.scd, "Host interfaces"; protocol/lip-package.7.scd, "The
/// game"). The SDK never uninstalls the game.
public interface IGameProvider {
  /// The game installed in workspace, or null when none is.
  Task<GameVersion?> InstalledAsync(string workspace, CancellationToken cancellationToken);

  /// Installs or upgrades the game in workspace to version with build hint build ("", "windows"
  /// or "linux"), reporting progress to progress.
  Task InstallAsync(
      string workspace,
      GameVersion version,
      string build,
      IReporter progress,
      CancellationToken cancellationToken);
}
