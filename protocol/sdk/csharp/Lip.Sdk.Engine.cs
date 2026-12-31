// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Engine (protocol/lip-sdk.3.scd, "engine").
//
// The files of protocol/sdk/csharp/ are the normative API of the C# SDK: every item of
// protocol/lip-sdk.3.scd is declared here, and no public item outside it is part of the API
// (protocol/lip-protocol.7.scd). What each operation does is defined by the pages of protocol/ named in
// the doc comments.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task is asynchronous). A class none of whose constructors is part of the API lists an internal
// one, so that it gets no default one.

using Lip.Sdk.Host;
using Lip.Sdk.Versions;
using System.Text.Json;

namespace Lip.Sdk.Engine;

/// <summary>
/// Operations of the module engine (protocol/lip-sdk.3.scd, "engine"): opening an Engine.
/// </summary>
public static class EngineFactory {
  /// <summary>
  /// Opens an Engine for workspace in the environment of options with host interfaces host.
  /// </summary>
  public static Engine Open(string workspace, EngineOptions options, HostServices host) =>
      throw null!;
}

/// <summary>
/// Workspace operations of either side on one workspace (protocol/lip-sdk.3.scd, "engine";
/// protocol/lip-workspace.7.scd).
/// </summary>
public sealed class Engine {
  internal Engine() => throw null!;

  /// <summary>
  /// Plans what InstallAsync (or UpdateAsync when update is true) of requests would do without
  /// modifying the workspace.
  /// </summary>
  public Task<IReadOnlyList<PlannedPackage>> PlanAsync(
      IReadOnlyList<string> requests,
      bool update,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Installs requests (protocol/lip-install.1.scd).
  /// </summary>
  public Task InstallAsync(
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Updates requests, or all explicitly installed packages when requests is empty
  /// (protocol/lip-update.1.scd).
  /// </summary>
  public Task UpdateAsync(
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Uninstalls requests (protocol/lip-uninstall.1.scd).
  /// </summary>
  public Task UninstallAsync(
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Plans a single-transaction atomic workspace setup without modifying the workspace and
  /// without calling Confirmer (protocol/lip-setup.1.scd; protocol/lip-sdk.3.scd, "Workspace setup").
  /// </summary>
  public Task<SetupPlan> PlanSetupAsync(
      SetupRequest request,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Carries out a single-transaction atomic workspace setup (protocol/lip-setup.1.scd;
  /// protocol/lip-sdk.3.scd, "Workspace setup"). Host confirms SetupPlan.LeftOut from PlanSetupAsync
  /// before calling; Confirmer.ConfirmGameAsync is called before installing or changing the game.
  /// </summary>
  public Task SetupAsync(
      SetupRequest request,
      OperationOptions options,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Lists installed packages as explicit and implicit "&lt;identity&gt;@&lt;version&gt;"
  /// (protocol/lip-list.1.scd).
  /// </summary>
  public Task<InstalledList> ListAsync(CancellationToken cancellationToken = default) =>
      throw null!;

  /// <summary>
  /// Lists all installed packages from the state file in installation order.
  /// </summary>
  public Task<IReadOnlyList<InstalledPackage>> PackagesAsync(
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Returns the game of the workspace, or null when none is installed (protocol/lip-workspace.7.scd,
  /// "The game").
  /// </summary>
  public Task<GameVersion?> GameAsync(CancellationToken cancellationToken = default) =>
      throw null!;

  /// <summary>
  /// Whether an interrupted operation left .lip/journal in the workspace (protocol/journal.5.scd).
  /// </summary>
  public Task<bool> HasJournalAsync(CancellationToken cancellationToken = default) =>
      throw null!;

  /// <summary>
  /// Acquires the workspace lock and recovers an interrupted operation (protocol/journal.5.scd,
  /// "Recovery").
  /// </summary>
  public Task RecoverAsync(CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Delegates unowned content discovery to Host.AssetHandler.ScanUnownedAsync and records
  /// adopted packages in state.json (protocol/lip-workspace.7.scd, "Adoption").
  /// </summary>
  public Task<IReadOnlyList<string>> AdoptAsync(CancellationToken cancellationToken = default) =>
      throw null!;

  /// <summary>
  /// Reads a local path as a content package through Host.SourceProvider.ReadLocalAsync
  /// (protocol/lip-sdk.3.scd, "engine").
  /// </summary>
  public Task<LocalPackage> ReadLocalAsync(
      string path,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Stores a content package archive at &lt;workspace&gt;/.lip/local/&lt;sha256&gt; and returns
  /// its absolute path (protocol/lip-sdk.3.scd, "Local content").
  /// </summary>
  public Task<string> StoreAsync(
      LocalPackage package,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Drops the state record of a droppable locally-sourced package owning files under pathPrefix
  /// without touching workspace files (protocol/lip-sdk.3.scd, "Local package ownership").
  /// </summary>
  public Task<bool> ReleaseLocalOwnerAsync(
      string pathPrefix,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Deletes the cache directory (protocol/lip-cache.1.scd).
  /// </summary>
  public Task CacheCleanAsync(CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Returns the size in bytes of the files in the cache directory (protocol/lip-cache.1.scd).
  /// </summary>
  public Task<long> CacheSizeAsync(CancellationToken cancellationToken = default) => throw null!;
}

/// <summary>
/// Environment options for opening an Engine (protocol/lip-sdk.3.scd, "engine"): Side is "server" or
/// "client". Concurrent lets operations on one workspace overlap (protocol/lip-sdk.3.scd,
/// "Concurrent operations").
/// </summary>
public sealed record EngineOptions(
    string Side,
    string Platform,
    string? GithubProxy = null,
    bool LegacyRoleVariants = false,
    IReadOnlyList<string>? ProtectedDirs = null,
    bool Concurrent = false) {
  /// <summary>The options without Concurrent, which is false.</summary>
  public EngineOptions(
      string Side,
      string Platform,
      string? GithubProxy,
      bool LegacyRoleVariants,
      IReadOnlyList<string>? ProtectedDirs)
      : this(Side, Platform, GithubProxy, LegacyRoleVariants, ProtectedDirs, false) => throw null!;

  /// <summary>Every member but Concurrent.</summary>
  public void Deconstruct(
      out string Side,
      out string Platform,
      out string? GithubProxy,
      out bool LegacyRoleVariants,
      out IReadOnlyList<string>? ProtectedDirs) => throw null!;
}

/// <summary>
/// Options for InstallAsync, UpdateAsync, UninstallAsync and SetupAsync (protocol/lip-sdk.3.scd,
/// "engine").
/// </summary>
public sealed record OperationOptions(
    bool DryRun = false,
    bool IgnoreScripts = false,
    bool NoDependencies = false);

/// <summary>
/// One planned package or game change (protocol/lip-sdk.3.scd, "engine", PlannedPackage): Action is
/// "install", "uninstall", "replace" or "mark".
/// </summary>
public sealed record PlannedPackage(
    string Identity,
    string Version,
    string Action,
    bool FromToothJson,
    GameVersion? Game = null);

/// <summary>
/// Request for Engine.PlanSetupAsync and Engine.SetupAsync (protocol/lip-setup.1.scd;
/// protocol/lip-sdk.3.scd, "Workspace setup"): Build is "", "windows" or "linux".
/// </summary>
public sealed record SetupRequest(
    string? Game,
    string Build,
    bool Loader,
    string? LoaderVersion,
    IReadOnlyList<string> ExtraRequests);

/// <summary>
/// Plan returned by Engine.PlanSetupAsync (protocol/lip-sdk.3.scd, "Workspace setup"): Packages are
/// the planned changes and LeftOut are identities of incompatible kept packages that would be
/// uninstalled.
/// </summary>
public sealed record SetupPlan(
    IReadOnlyList<PlannedPackage> Packages,
    IReadOnlyList<string> LeftOut);

/// <summary>
/// Installed packages split into explicit and implicit "&lt;identity&gt;@&lt;version&gt;" lists
/// (protocol/lip-list.1.scd).
/// </summary>
public sealed record InstalledList(
    IReadOnlyList<string> Explicit,
    IReadOnlyList<string> Implicit);

/// <summary>
/// An installed package from the state file (protocol/lip-sdk.3.scd, "engine").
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
    IReadOnlyList<string> Files,
    IReadOnlyDictionary<string, JsonElement>? AssetData = null);

/// <summary>
/// A local content package read by Engine.ReadLocalAsync (protocol/lip-sdk.3.scd, "engine").
/// </summary>
public sealed record LocalPackage(
    string Id,
    string Version,
    string Name,
    string Type,
    byte[] Manifest);
