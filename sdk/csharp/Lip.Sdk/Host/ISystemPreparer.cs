namespace Lip.Sdk.Host;

/// Prepares the system to run the programs of a workspace (prot/lip-workspace.7.scd, "System
/// dependencies"): the SDK calls it before an operation that runs hook commands starts to change
/// the workspace, so that a failure is an early one (prot/lip-workspace.7.scd, "Carrying out an
/// operation"). lip installs its Wine, the Visual C++ runtime and Rosetta 2.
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
