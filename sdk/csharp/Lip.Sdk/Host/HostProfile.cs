namespace Lip.Sdk;

/// The environment of the workspaces of the host (protocol/lip-sdk.3.scd, "Host"): Side is "server"
/// or "client", ProtectedDirs names workspace-relative root directories that are never deleted, and
/// Concurrent lets operations on one workspace overlap.
public sealed record HostProfile(
    string Side,
    string Platform,
    bool LegacyRoleVariants = false,
    IReadOnlyList<string>? ProtectedDirs = null,
    bool Concurrent = false) {
  internal static HostProfile Server { get; } = new("server", "win-x64");
}
