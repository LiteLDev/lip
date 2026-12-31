using System.Text.Json;
using Lip.Sdk.Versions;

namespace Lip.Sdk.Engine;

/// Environment options for opening an Engine (protocol/lip-sdk.3.scd, "engine"): Side is "server" or
/// "client". Concurrent lets operations on one workspace overlap (protocol/lip-sdk.3.scd,
/// "Concurrent operations").
public sealed record EngineOptions(
    string Side,
    string Platform,
    string? GithubProxy = null,
    bool LegacyRoleVariants = false,
    IReadOnlyList<string>? ProtectedDirs = null,
    bool Concurrent = false) {
  internal static EngineOptions Server { get; } = new("server", "win-x64");
}

/// Options for InstallAsync, UpdateAsync, UninstallAsync and SetupAsync (protocol/lip-sdk.3.scd,
/// "engine").
public sealed record OperationOptions(
    bool DryRun = false,
    bool IgnoreScripts = false,
    bool NoDependencies = false);

/// Internal planned action helper mapped to lip-sdk(3) strings ("install", "uninstall",
/// "replace", "mark").
internal static class PlannedActions {
  public const string Install = "install";
  public const string Uninstall = "uninstall";
  public const string Replace = "replace";
  public const string Mark = "mark";
}

/// One planned package or game change (protocol/lip-sdk.3.scd, "engine", PlannedPackage): Action is
/// "install", "uninstall", "replace" or "mark".
public sealed record PlannedPackage(
    string Identity,
    string Version,
    string Action,
    bool FromToothJson,
    GameVersion? Game = null);

/// Request for Engine.PlanSetupAsync and Engine.SetupAsync (protocol/lip-setup.1.scd;
/// protocol/lip-sdk.3.scd, "Workspace setup"): Build is "", "windows" or "linux".
public sealed record SetupRequest(
    string? Game,
    string Build,
    bool Loader,
    string? LoaderVersion,
    IReadOnlyList<string> ExtraRequests);

/// Plan returned by Engine.PlanSetupAsync (protocol/lip-sdk.3.scd, "Workspace setup"): Packages are
/// the planned changes and LeftOut are identities of incompatible kept packages that would be
/// uninstalled.
public sealed record SetupPlan(
    IReadOnlyList<PlannedPackage> Packages,
    IReadOnlyList<string> LeftOut);

/// Installed packages split into explicit and implicit "&lt;identity&gt;@&lt;version&gt;" lists
/// (protocol/lip-list.1.scd).
public sealed record InstalledList(
    IReadOnlyList<string> Explicit,
    IReadOnlyList<string> Implicit);

/// An installed package from the state file (protocol/lip-sdk.3.scd, "engine").
public sealed record InstalledPackage(
    string Identity,
    string Id,
    string Variant,
    string Version,
    string? Name,
    string? Description,
    string? Logo,
    IReadOnlyList<string> Tags,
    bool Explicit,
    string Ref,
    IReadOnlyList<string> Files,
    IReadOnlyDictionary<string, JsonElement>? AssetData = null);

/// A local content package read by Engine.ReadLocalAsync (protocol/lip-sdk.3.scd, "engine").
public sealed record LocalPackage(
    string Id,
    string Version,
    string Name,
    string Type,
    byte[] Manifest) {
  /// The archive of the content package: its package file and its content file.
  internal byte[]? Archive { get; init; }
}
