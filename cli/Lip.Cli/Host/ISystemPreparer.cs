namespace Lip.Cli.Host;

/// Prepares the system to run the programs of a workspace (protocol/lip-workspace.7.scd, "System
/// dependencies"): lip installs its Wine, the Visual C++ runtime and Rosetta 2. lip does so as the
/// host of the SDK, not the SDK: before the first hook command of an operation (CommandRunner),
/// before a setup of the Windows server, before it installs that server (BdsGameProvider), and
/// before lip run starts it (ServerRun).
public interface ISystemPreparer {
  /// Prepares the system for the workspace whose root is workspaceRoot and whose environment has
  /// the platform; does nothing for a platform that is not a Windows platform.
  /// acceptRosettaLicense: the user accepts the license of Rosetta 2 (--accept-rosetta-license),
  /// so that it is installed without asking. Throws when a system dependency cannot be installed.
  Task Prepare(
      string platform,
      string workspaceRoot,
      bool acceptRosettaLicense,
      CancellationToken cancellationToken);
}
