using Lip.Sdk.Versions;

namespace Lip.Sdk.Engine;

/// Environment options for opening an Engine (prot/lip-sdk.3.scd, "engine"): Side is "server" or
/// "client".
public sealed record EngineOptions(
    string Side,
    string Platform,
    string? GithubProxy = null,
    bool LegacyRoleVariants = false,
    BedrockLayout? BedrockLayout = null,
    string? CurseForgeApiKey = null) {
  internal static EngineOptions Server { get; } = new("server", "win-x64");
}

/// Directories of Bedrock content in a workspace (prot/lip-workspace.7.scd, "Bedrock content").
public sealed record BedrockLayout(
    string BehaviorPacks,
    string ResourcePacks,
    string Worlds,
    bool ActivatesLevel = false,
    string? UnavailableReason = null,
    string SkinPacks = "",
    string? WorldsUnavailableReason = null,
    IReadOnlyList<string>? TargetWorlds = null) {
  internal static BedrockLayout Server { get; } =
      new("behavior_packs", "resource_packs", "worlds", ActivatesLevel: true);

  internal static BedrockLayout GameData(string directory) {
    string prefix = directory.Trim('/') is { Length: > 0 } trimmed ? trimmed + "/" : "";
    return new($"{prefix}behavior_packs", $"{prefix}resource_packs", $"{prefix}minecraftWorlds");
  }

  internal static BedrockLayout Unavailable(string reason) =>
      new("behavior_packs", "resource_packs", "worlds", UnavailableReason: reason);
}

/// Options for InstallAsync, UpdateAsync, UninstallAsync and SetupAsync (prot/lip-sdk.3.scd,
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

/// One planned package or game change (prot/lip-sdk.3.scd, "engine", PlannedPackage): Action is
/// "install", "uninstall", "replace" or "mark".
public sealed record PlannedPackage(
    string Identity,
    string Version,
    string Action,
    bool FromToothJson,
    GameVersion? Game = null);

/// Request for Engine.PlanSetupAsync and Engine.SetupAsync (prot/lip-setup.1.scd;
/// prot/lip-sdk.3.scd, "Workspace setup"): Build is "", "windows" or "linux".
public sealed record SetupRequest(
    string? Game,
    string Build,
    bool Loader,
    string? LoaderVersion,
    IReadOnlyList<string> ExtraRequests);

/// Plan returned by Engine.PlanSetupAsync (prot/lip-sdk.3.scd, "Workspace setup"): Packages are
/// the planned changes and LeftOut are identities of incompatible kept packages that would be
/// uninstalled.
public sealed record SetupPlan(
    IReadOnlyList<PlannedPackage> Packages,
    IReadOnlyList<string> LeftOut);

/// Installed packages split into explicit and implicit "&lt;identity&gt;@&lt;version&gt;" lists
/// (prot/lip-list.1.scd).
public sealed record InstalledList(
    IReadOnlyList<string> Explicit,
    IReadOnlyList<string> Implicit);

/// An installed package from the state file (prot/lip-sdk.3.scd, "engine").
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
    IReadOnlyList<string>? Worlds = null);

/// A local content package read by EngineFactory.ReadLocalAsync (prot/lip-sdk.3.scd, "engine").
public sealed record LocalPackage(
    string Id,
    string Version,
    string Name,
    string Type,
    byte[] Manifest) {
  /// The archive of the content package: its package file and its content file.
  internal byte[]? Archive { get; init; }
}
