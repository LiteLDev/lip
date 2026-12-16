using Lip.Sdk.Versions;

namespace Lip.Sdk.Engine;

/// The environment of the operations of an engine (prot/lip-sdk.3.scd, "engine",
/// EngineOptions; prot/lip-workspace.7.scd, "Environment and layout"): its side, "server" or
/// "client", and its platform, such as "win-x64". On the side client, the platform that the
/// state file records is the platform of the workspace, and Platform is that of a workspace
/// without a state file. GithubProxy: the GitHub proxy that the engine sends the requests to
/// GitHub through (prot/config.toml.5.scd, "github_proxy"): a URL prefix, or null or "" to
/// reach GitHub directly; the engine reads no configuration, so a host that follows
/// github_proxy gives its value. LegacyRoleVariants: the engine reads role variants as an
/// instance does (prot/lip-workspace.7.scd, "Role variants"), which apply on the side client
/// only. BedrockLayout: the directories of Bedrock content (BedrockLayout), those of the server
/// without it.
public sealed record EngineOptions(string Side, string Platform) {
  public string? GithubProxy { get; init; }

  public bool LegacyRoleVariants { get; init; }

  public BedrockLayout? BedrockLayout { get; init; }

  /// The environment of lip (prot/lip.1.scd, "Environment"): the side server and the platform
  /// win-x64, reaching GitHub directly.
  public static EngineOptions Server { get; } = new("server", "win-x64");
}

/// Options of an installation, an update or an uninstallation of an engine (prot/lip-sdk.3.scd,
/// "engine", OperationOptions). DryRun: a dry run (prot/lip.1.scd, "Dry run"), which changes
/// nothing. IgnoreScripts: the operation runs no hook command (prot/lip-workspace.7.scd,
/// "Confirming hook commands"), as run_hooks = false and --no-hooks make lip do; otherwise the
/// confirmer of the host is asked about the hook commands that need a confirmation
/// (Host.IConfirmer.ConfirmHooksAsync). NoDependencies: the operation installs or uninstalls
/// the requested packages without their dependencies; an update has no such form, and fails
/// with it. Whether an installation or an update may install or change the game is the answer
/// of the host to Host.IConfirmer.ConfirmGameAsync (prot/lip-workspace.7.scd, "The game").
public sealed record OperationOptions(
    bool DryRun = false, bool IgnoreScripts = false, bool NoDependencies = false);

/// The directories of Bedrock content of a workspace (prot/lip-sdk.3.scd, "engine",
/// EngineOptions; prot/lip-workspace.7.scd, "Bedrock content"): where the packs of "mcpack" and
/// "mcaddon" assets are written, BehaviorPacks for their behavior packs and ResourcePacks for
/// their resource packs, and where the worlds of "mcworld" assets are, Worlds; each a directory
/// relative to the workspace root, its segments separated by '/'. Adoption reads the packs and
/// the worlds of the same directories (prot/lip-workspace.7.scd, "Adoption"). Packs are
/// activated in the worlds that the operation installs, and, with ActivatesLevel, in the world
/// of Worlds that the level-name of server.properties names, as on the server. With
/// UnavailableReason, the workspace has no place for Bedrock content: an operation that would
/// write an asset of the types "mcpack", "mcaddon" or "mcworld" fails before anything changes,
/// telling the reason, and nothing is adopted from those directories.
public sealed record BedrockLayout(string BehaviorPacks, string ResourcePacks, string Worlds) {
  public bool ActivatesLevel { get; init; }

  public string? UnavailableReason { get; init; }

  /// The layout of the server, and of lip (prot/lip-workspace.7.scd, "Bedrock content"):
  /// behavior_packs, resource_packs and worlds, activating packs in the level of
  /// server.properties.
  public static BedrockLayout Server { get; } =
      new("behavior_packs", "resource_packs", "worlds") { ActivatesLevel = true };

  /// The layout of the game data directory of a client, directory relative to the workspace
  /// root (such as "games/com.mojang"): its behavior_packs, resource_packs and minecraftWorlds,
  /// activating packs in the worlds that an operation installs only.
  public static BedrockLayout GameData(string directory) {
    string prefix = directory.Trim('/') is { Length: > 0 } trimmed ? trimmed + "/" : "";
    return new($"{prefix}behavior_packs", $"{prefix}resource_packs", $"{prefix}minecraftWorlds");
  }

  /// A workspace without a place for Bedrock content, for reason.
  public static BedrockLayout Unavailable(string reason) =>
      new("behavior_packs", "resource_packs", "worlds") { UnavailableReason = reason };
}

/// What an operation does to one package (prot/lip-sdk.3.scd, "engine", PlannedPackage).
public enum PlannedAction {
  /// The package is installed; it was not before.
  Install,

  /// The package is uninstalled.
  Uninstall,

  /// The installed package is installed again: another version, commit or source of the same
  /// identity, or its content restored.
  Replace,

  /// Only whether the package is explicitly installed changes.
  Mark,
}

/// One change of an operation (prot/lip-sdk.3.scd, "engine", PlannedPackage): the identity of
/// the package, or of the game (github.com/LiteLDev/minecraft); the version it is installed at,
/// or that is uninstalled; what is done to it; whether its package file is read from a
/// tooth.json (prot/lip-compatibility.7.scd, "tooth.json"); and for the game, the game
/// installed, of which the lists that an operation reads offer releases only.
public sealed record PlannedPackage(
    string Identity,
    string Version,
    PlannedAction Action,
    bool FromToothJson,
    GameVersion? Game = null);

/// The installed packages (prot/lip-sdk.3.scd, "engine", InstalledList; prot/lip-list.1.scd):
/// "identity@version" of the explicitly installed packages and of the dependency packages, in
/// installation order.
public sealed record InstalledList(IReadOnlyList<string> Explicit, IReadOnlyList<string> Implicit);

/// An installed package, from the state file (prot/lip-sdk.3.scd, "engine", InstalledPackage;
/// prot/state.json.5.scd): its identity, package id, variant and version; the name,
/// description and logo of the "info" of its package file, null without them, and its tags;
/// whether it is explicitly installed; its source; and the files it owns, relative to the
/// workspace root.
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
    IReadOnlyList<string> Files);

/// The content package of content read from a local path (prot/lip-sdk.3.scd, "engine",
/// LocalPackage; prot/lip-package.7.scd, "Content packages", "Local paths"): its package id,
/// version, the name of the content, its type ("mcmod", "mcpack", "mcaddon" or "mcworld"), and
/// the bytes of its package file, lip.toml. Engine.StoreAsync keeps its archive in a workspace.
public sealed class LocalPackage {
  internal LocalPackage(
      string id, string version, string name, string type, byte[] manifest, byte[] archive) {
    Id = id;
    Version = version;
    Name = name;
    Type = type;
    Manifest = manifest;
    Archive = archive;
  }

  public string Id { get; }

  public string Version { get; }

  public string Name { get; }

  public string Type { get; }

  public byte[] Manifest { get; }

  /// The archive of the content package: its package file and its content file.
  internal byte[] Archive { get; }
}
