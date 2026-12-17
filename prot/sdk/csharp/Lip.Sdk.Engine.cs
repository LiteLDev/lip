// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Engine, the workspace operations of either side (prot/lip-sdk.3.scd, "engine").
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: the public types and
// members that carry out what the clients of the SDK need (the lip command-line program, and the
// capabilities that the launchers LeviLauncher and LeviLauncher-Android need of all SDKs of lip),
// with every public type that their signatures reach. A public type or member of Lip.Sdk that
// these files do not declare is not part of the API (prot/lip-protocol.7.scd). What the SDK does
// is defined by the other pages of prot/; the doc comments name them.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task or ValueTask is asynchronous). Of the attributes, only those that change how the API is
// called (nullability, [Flags], [Obsolete]) are kept. A type lists its public properties and
// fields, but of its methods and constructors only those that are part of the API; a class
// none of whose constructors is part of the API lists an internal one, so that it gets no
// default one.

using Lip.Sdk.Host;
using Lip.Sdk.Versions;

namespace Lip.Sdk.Engine;

/// <summary>
/// The operations of the module engine (prot/lip-sdk.3.scd, "engine"): opening an engine, and
/// reading the content package of a local path.
/// </summary>
public static class EngineFactory {
  /// <summary>
  /// An engine of the workspace whose root is workspace, in the environment of options, with
  /// the host interfaces of host; a host without a confirmer is given Host.Unattended
  /// (prot/lip-sdk.3.scd, "Unattended hosts"). Reads nothing: the operations of the engine read
  /// the workspace. Throws LipException (ERR_PKG_INVALID_ARGUMENT) when the side of options is
  /// neither "server" nor "client", and (ERR_PKG_INVALID_GITHUB_PROXY) when its GitHub proxy is
  /// neither null, "" nor a URL.
  /// </summary>
  public static Engine Open(string workspace, EngineOptions options, HostServices host) =>
      throw null!;

  /// <summary>
  /// The content package of the content that a local path names (prot/lip-package.7.scd,
  /// "Content packages", "Local paths"): a mod, a pack, an addon or a world, a directory or a
  /// ZIP file, as its name and its files say; its package file has one entry for side and
  /// platform. Throws LipException when side is neither "server" nor "client", and
  /// Mcmod.ArchiveUnavailableException when path names nothing or cannot be read, or names no
  /// content (a local package file, a modpack file or a LeviMC package, which are installed by
  /// their paths, or files that are no content), or not content of the type that the
  /// extension of its name gives.
  /// </summary>
  public static Task<LocalPackage> ReadLocalAsync(
      string path,
      string side,
      string platform,
      CancellationToken cancellationToken = default) => throw null!;
}

/// <summary>
/// The workspace operations of either side on one workspace (prot/lip-sdk.3.scd, "engine";
/// prot/lip-workspace.7.scd), in the environment of its options, with the host interfaces of its
/// host: the hook commands run through its command runner, the game is installed by its game
/// provider once its confirmer agrees, and what the engine tells the user goes to its reporter;
/// it asks nothing else. An operation runs in the environment of the host
/// (HostServices.Environment) when it has one, otherwise in Host.HostEnvironment.Current. The
/// engine reads no configuration (prot/config.toml.5.scd). Every operation can be cancelled;
/// one cancelled while it changes the workspace is undone (prot/lip-workspace.7.scd,
/// "Atomicity").
/// </summary>
public sealed class Engine {
  // No public constructor.
  internal Engine() => throw null!;

  /// <summary>The absolute path of the workspace root.</summary>
  public string Workspace { get => throw null!; }

  /// <summary>The environment of the operations.</summary>
  public EngineOptions Options { get => throw null!; }

  /// <summary>
  /// What lip install of requests (or, with update, lip update) would do, as their dry run
  /// computes it (step 3 of prot/lip-workspace.7.scd, "Carrying out an operation"): the game it
  /// installs, first, then the packages it uninstalls, installs or replaces in installation
  /// order, and those of which only whether they are explicitly installed changes. Fails as the
  /// operation would.
  /// </summary>
  public Task<IReadOnlyList<PlannedPackage>> PlanAsync(
      IReadOnlyList<string> requests,
      bool update,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// lip install of requests (prot/lip-install.1.scd), as prot/lip-workspace.7.scd defines it
  /// for the environment of the engine.
  /// </summary>
  public Task InstallAsync(
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// lip update of requests (prot/lip-update.1.scd); without requests, every explicitly
  /// installed package. Throws LipException (ERR_PKG_INVALID_ARGUMENT), changing nothing, with
  /// OperationOptions.NoDependencies.
  /// </summary>
  public Task UpdateAsync(
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>lip uninstall of requests (prot/lip-uninstall.1.scd).</summary>
  public Task UninstallAsync(
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>lip list (prot/lip-list.1.scd).</summary>
  public Task<InstalledList> ListAsync(CancellationToken cancellationToken = default) =>
      throw null!;

  /// <summary>The installed packages, from the state file, in installation order.</summary>
  public Task<IReadOnlyList<InstalledPackage>> PackagesAsync(
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// The game of the workspace (prot/lip-workspace.7.scd, "The game"): the one that the game
  /// provider of the host reports, as it reports it; without a game provider, the one that the
  /// state file records; null when it has none.
  /// </summary>
  public Task<GameVersion?> GameAsync(CancellationToken cancellationToken = default) =>
      throw null!;

  /// <summary>
  /// Whether an interrupted operation left its journal in the workspace (prot/journal.5.scd,
  /// "Recovery"), which the next operation finishes or undoes first.
  /// </summary>
  public Task<bool> HasJournalAsync(CancellationToken cancellationToken = default) =>
      throw null!;

  /// <summary>
  /// Takes the workspace lock and finishes or undoes what an interrupted operation left in the
  /// journal (prot/journal.5.scd, "Recovery"), as every operation does first.
  /// </summary>
  public Task RecoverAsync(CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Adopts the content of the workspace that no package owns (prot/lip-workspace.7.scd,
  /// "Adoption"), as every operation does first; returns the identities adopted.
  /// </summary>
  public Task<IReadOnlyList<string>> AdoptAsync(CancellationToken cancellationToken = default) =>
      throw null!;

  /// <summary>
  /// Keeps the archive of a content package at .lip/local/&lt;sha256&gt; of the workspace
  /// (prot/lip-sdk.3.scd, "Local content"), unless it is there, and returns its absolute path,
  /// the package argument that installs it (prot/lip-workspace.7.scd, "Content packages").
  /// Throws LipException when it cannot be written.
  /// </summary>
  public Task<string> StoreAsync(
      LocalPackage package,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Installs the content package of a local mod, a directory or a ZIP file whose root has a
  /// mod manifest, by the package argument of its archive in .lip/local
  /// (prot/lip-workspace.7.scd, "Content packages"), its package file having its entry for the
  /// environment of the workspace, and returns its identity; an installed content package of
  /// the same mod is replaced when it differs in version. A relative path is relative to the
  /// workspace root. Throws Mcmod.ArchiveUnavailableException, changing nothing, when path is no
  /// local mod, and fails as InstallAsync fails.
  /// </summary>
  public Task<string> ImportLocalModAsync(
      string path,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Uninstalls the content package of a local mod by its identity, as UninstallAsync does.
  /// Throws LipException (ERR_PKG_INVALID_ARGUMENT), changing nothing, when identity is not that
  /// of the content package of a mod (levimc.internal/mcmod/&lt;mod name&gt;).
  /// </summary>
  public Task ReleaseLocalModAsync(
      string identity,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>lip cache clean (prot/lip-cache.1.scd).</summary>
  public Task CacheCleanAsync(CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// How many bytes the regular files of the cache directory (prot/lip-userspace.7.scd,
  /// "Cache") hold; 0 when it does not exist.
  /// </summary>
  public Task<long> CacheSizeAsync(CancellationToken cancellationToken = default) => throw null!;
}

/// <summary>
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
/// </summary>
public sealed record EngineOptions(string Side, string Platform) {
  public string? GithubProxy { get; init; }

  public bool LegacyRoleVariants { get; init; }

  public BedrockLayout? BedrockLayout { get; init; }

  /// <summary>
  /// The environment of lip (prot/lip.1.scd, "Environment"): the side server and the platform
  /// win-x64, reaching GitHub directly.
  /// </summary>
  public static EngineOptions Server { get; }
}

/// <summary>
/// Options of an installation, an update or an uninstallation of an engine (prot/lip-sdk.3.scd,
/// "engine", OperationOptions). DryRun: a dry run (prot/lip.1.scd, "Dry run"), which changes
/// nothing. IgnoreScripts: the operation runs no hook command (prot/lip-workspace.7.scd,
/// "Confirming hook commands"), as run_hooks = false and --no-hooks make lip do; otherwise the
/// confirmer of the host is asked about the hook commands that need a confirmation
/// (Host.IConfirmer.ConfirmHooksAsync). NoDependencies: the operation installs or uninstalls
/// the requested packages without their dependencies; an update has no such form, and fails
/// with it. Whether an installation or an update may install or change the game is the answer
/// of the host to Host.IConfirmer.ConfirmGameAsync (prot/lip-workspace.7.scd, "The game").
/// </summary>
public sealed record OperationOptions(
    bool DryRun = false,
    bool IgnoreScripts = false,
    bool NoDependencies = false) {
}

/// <summary>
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
/// </summary>
public sealed record BedrockLayout(string BehaviorPacks, string ResourcePacks, string Worlds) {
  public bool ActivatesLevel { get; init; }

  public string? UnavailableReason { get; init; }

  /// <summary>
  /// The layout of the server, and of lip (prot/lip-workspace.7.scd, "Bedrock content"):
  /// behavior_packs, resource_packs and worlds, activating packs in the level of
  /// server.properties.
  /// </summary>
  public static BedrockLayout Server { get; }

  /// <summary>
  /// The layout of the game data directory of a client, directory relative to the workspace
  /// root (such as "games/com.mojang"): its behavior_packs, resource_packs and minecraftWorlds,
  /// activating packs in the worlds that an operation installs only.
  /// </summary>
  public static BedrockLayout GameData(string directory) => throw null!;

  /// <summary>
  /// A workspace without a place for Bedrock content, for reason.
  /// </summary>
  public static BedrockLayout Unavailable(string reason) => throw null!;
}

/// <summary>
/// What an operation does to one package (prot/lip-sdk.3.scd, "engine", PlannedPackage).
/// </summary>
public enum PlannedAction {
  /// <summary>
  /// The package is installed; it was not before.
  /// </summary>
  Install,

  /// <summary>
  /// The package is uninstalled.
  /// </summary>
  Uninstall,

  /// <summary>
  /// The installed package is installed again: another version, commit or source of the same
  /// identity, or its content restored.
  /// </summary>
  Replace,

  /// <summary>
  /// Only whether the package is explicitly installed changes.
  /// </summary>
  Mark,
}

/// <summary>
/// One change of an operation (prot/lip-sdk.3.scd, "engine", PlannedPackage): the identity of
/// the package, or of the game (github.com/LiteLDev/minecraft); the version it is installed at,
/// or that is uninstalled; what is done to it; whether its package file is read from a
/// tooth.json (prot/lip-compatibility.7.scd, "tooth.json"); and for the game, the game
/// installed, of which the lists that an operation reads offer releases only.
/// </summary>
public sealed record PlannedPackage(
    string Identity,
    string Version,
    PlannedAction Action,
    bool FromToothJson,
    GameVersion? Game = null) {
}

/// <summary>
/// The installed packages (prot/lip-sdk.3.scd, "engine", InstalledList; prot/lip-list.1.scd):
/// "identity@version" of the explicitly installed packages and of the dependency packages, in
/// installation order.
/// </summary>
public sealed record InstalledList(IReadOnlyList<string> Explicit, IReadOnlyList<string> Implicit) {
}

/// <summary>
/// An installed package, from the state file (prot/lip-sdk.3.scd, "engine", InstalledPackage;
/// prot/state.json.5.scd): its identity, package id, variant and version; the name,
/// description and logo of the "info" of its package file, null without them, and its tags;
/// whether it is explicitly installed; its source; and the files it owns, relative to the
/// workspace root.
/// </summary>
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
    IReadOnlyList<string> Files) {
}

/// <summary>
/// The content package of content read from a local path (prot/lip-sdk.3.scd, "engine",
/// LocalPackage; prot/lip-package.7.scd, "Content packages", "Local paths"): its package id,
/// version, the name of the content, its type ("mcmod", "mcpack", "mcaddon" or "mcworld"), and
/// the bytes of its package file, lip.toml. Engine.StoreAsync keeps its archive in a workspace.
/// </summary>
public sealed class LocalPackage {
  // No public constructor.
  internal LocalPackage() => throw null!;

  public string Id { get => throw null!; }

  public string Version { get => throw null!; }

  public string Name { get => throw null!; }

  public string Type { get => throw null!; }

  public byte[] Manifest { get => throw null!; }
}
