using Lip.Sdk.Internal.Storage;
using Semver;

namespace Lip.Sdk.Internal.Mcmod.Compat;

/// The state files of earlier versions of lip that record the platform linux-x64
/// (protocol/lip-compatibility.7.scd, "Workspaces of linux-x64"). lip installs packages for win-x64
/// only, so such a state file is read as one of win-x64 whose game has the build hint "linux".
/// Any other package cannot be read so.
internal static class LinuxWorkspace {
  /// The platform of the state files read here.
  public const string Platform = "linux-x64";

  /// The state file of win-x64 that a state file of linux-x64 is read as. Throws a LipException
  /// of the code ERR_PKG_INVALID_STATE, naming the package, when it records a package other than the
  /// game.
  public static LockFile Read(LockFile lockFile, string path) {
    LipEnvironment environment = new(McmodSide.Server, McmodService.Platform);
    return lockFile with {
      Platform = McmodService.Platform,
      Packages = [
        .. lockFile.Packages.Select(p => VirtualGame.Is(p.Id)
            ? VirtualGame.Locked(
                SemVersion.Parse(p.Version, SemVersionStyles.Strict), VirtualGame.LinuxBuild,
                environment)
            : throw Unsupported(p, path)),
      ],
      Game = lockFile.Game is null ? null : lockFile.Game with { BuildHint = VirtualGame.LinuxBuild },
    };
  }

  private static LipException Unsupported(LockedPackage package, string path) =>
      new(ErrorCodes.PkgInvalidState, $"The state file '{path}' records the platform {Platform}, for which an earlier"
          + $" version of lip installed '{package.Identity}'. lip installs packages for"
          + $" {McmodService.Platform} only, and reads only the game of such a workspace, as"
          + $" {VirtualGame.Id}#{VirtualGame.LinuxBuild}. Install the packages"
          + $" again in a new workspace, for {McmodService.Platform}.");
}
