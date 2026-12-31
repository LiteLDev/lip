// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Host (protocol/lip-sdk.3.scd, "host", "Host interfaces", "Progress").
//
// The files of protocol/sdk/csharp/ are the normative API of the C# SDK: every item of
// protocol/lip-sdk.3.scd is declared here, and no public item outside it is part of the API
// (protocol/lip-protocol.7.scd). What each operation does is defined by the pages of protocol/ named in
// the doc comments.
//
// The SDK has no platform code: what depends on the system it runs on is done by the host and
// passed to operations through HostServices.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task is asynchronous). A class none of whose constructors is part of the API lists an internal
// one, so that it gets no default one.

using Lip.Sdk.Versions;
using System.Net.Http;
using System.Text.Json;

namespace Lip.Sdk.Host;

/// <summary>
/// A stage of a task of the SDK (protocol/lip-sdk.3.scd, "Progress").
/// </summary>
public enum ProgressStage {
  Task,
  Resolve,
  GitFetch,
  Download,
  Extract,
  Place,
  Scripts,
  Remove,
  CacheClean,
}

/// <summary>
/// What Current and Total of a Progress record count (protocol/lip-sdk.3.scd, "Progress").
/// </summary>
public enum ProgressUnit {
  Packages,
  Objects,
  Blobs,
  Bytes,
  Files,
  Commands,
}

/// <summary>
/// One measured progress update reported to IReporter (protocol/lip-sdk.3.scd, "Progress"): Id names
/// the bar, Package the package it belongs to (&lt;identity&gt;@&lt;version&gt;) or null, Total 0
/// means unknown, and Done is true on the final record of the bar.
/// </summary>
public sealed record Progress(
    string Id,
    ProgressStage Stage,
    string? Package,
    ProgressUnit Unit,
    long Current,
    long Total,
    bool Done);

/// <summary>
/// A package whose hook commands need confirmation (protocol/lip-workspace.7.scd, "Confirming hook
/// commands"): Identity, Version, whether it is being uninstalled, and its commands.
/// </summary>
public sealed record HookConfirmation(
    string Identity,
    string Version,
    bool Uninstall,
    IReadOnlyList<string> Commands);

/// <summary>
/// Read-only archive interface exchanged between the SDK and host interfaces
/// (protocol/lip-sdk.3.scd, "host").
/// </summary>
public interface IArchiveReader : IDisposable {
  IReadOnlyList<string> Files();

  Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default);
}

/// <summary>
/// Request passed to IAssetHandler.PlanInstallAsync during early validation
/// (protocol/lip-sdk.3.scd, "Host interfaces").
/// </summary>
public sealed record AssetPlanRequest(
    string Workspace,
    string PackageIdentity,
    string PackageVersion,
    string AssetType,
    string AssetHint,
    IArchiveReader Archive,
    JsonElement? ExistingState = null);

/// <summary>
/// One file write planned by IAssetHandler.PlanInstallAsync (protocol/lip-sdk.3.scd, "Host
/// interfaces").
/// </summary>
public sealed record PlannedWrite(
    string Dest,
    IArchiveReader? SourceArchive = null,
    string? SourceKey = null,
    byte[]? Content = null,
    bool Owned = true,
    bool SkipIfExists = false);

/// <summary>
/// Result returned by IAssetHandler.PlanInstallAsync (protocol/lip-sdk.3.scd, "Host interfaces").
/// </summary>
public sealed record AssetPlanResult(
    IReadOnlyList<PlannedWrite> Writes,
    JsonElement? State = null);

/// <summary>
/// One package's files, asset types and persisted asset_data passed to
/// IAssetHandler.FinalizeAssetsAsync and ScanUnownedAsync.
/// </summary>
public sealed record PackageAssetState(
    string Identity,
    IReadOnlyList<string> Files,
    IReadOnlyList<string> AssetTypes,
    IReadOnlyDictionary<string, JsonElement>? AssetData = null);

/// <summary>
/// Request passed to IAssetHandler.FinalizeAssetsAsync inside the active transaction before
/// commit (protocol/lip-sdk.3.scd, "Host interfaces").
/// </summary>
public sealed record AssetFinalizeRequest(
    string Workspace,
    IReadOnlyList<PackageAssetState> Installed,
    IReadOnlyList<PackageAssetState> Uninstalled);

/// <summary>
/// One journaled file write returned by IAssetHandler.FinalizeAssetsAsync (protocol/lip-sdk.3.scd,
/// "Host interfaces").
/// </summary>
public sealed record FileWrite(string Path, byte[] Content);

/// <summary>
/// Request passed to IAssetHandler.ScanUnownedAsync during Engine.AdoptAsync
/// (protocol/lip-sdk.3.scd, "Host interfaces").
/// </summary>
public sealed record UnownedScanRequest(
    string Workspace,
    string Side,
    string Platform,
    IReadOnlyList<PackageAssetState> Installed);

/// <summary>
/// One unowned content item returned by IAssetHandler.ScanUnownedAsync (protocol/lip-sdk.3.scd,
/// "Host interfaces").
/// </summary>
public sealed record AdoptedContent(
    string Id,
    string Version,
    string Name,
    string AssetType,
    string Label,
    byte[] Manifest,
    string ContentPath,
    string ContentFileName,
    IReadOnlyList<string> Files,
    IReadOnlyDictionary<string, JsonElement>? AssetData = null);

/// <summary>
/// Handles non-built-in asset types (any asset type other than "self" and "zip") in two
/// transactional phases and discovers unowned content during Engine.AdoptAsync
/// (protocol/lip-sdk.3.scd, "Host interfaces").
/// </summary>
public interface IAssetHandler {
  bool Handles(string assetType);

  Task<AssetPlanResult> PlanInstallAsync(
      AssetPlanRequest request,
      CancellationToken cancellationToken);

  Task<IReadOnlyList<FileWrite>> FinalizeAssetsAsync(
      AssetFinalizeRequest request,
      CancellationToken cancellationToken);

  Task<IReadOnlyList<AdoptedContent>> ScanUnownedAsync(
      UnownedScanRequest request,
      CancellationToken cancellationToken);
}

/// <summary>
/// Remote source location and workspace environment passed to ISourceProvider
/// (protocol/lip-sdk.3.scd, "Host interfaces").
/// </summary>
public sealed record SourceQuery(
    string Location,
    string Variant,
    string Side,
    string Platform,
    GameVersion? GameVersion = null);

/// <summary>
/// One candidate version returned by ISourceProvider.ListVersionsAsync (protocol/lip-sdk.3.scd,
/// "Host interfaces").
/// </summary>
public sealed record ProvidedVersion(string Version);

/// <summary>
/// Synthetic package returned by ISourceProvider.ReadPackageAsync or ReadLocalAsync
/// (protocol/lip-sdk.3.scd, "Host interfaces").
/// </summary>
public sealed record ProvidedPackage(
    byte[] Manifest,
    IArchiveReader? Archive = null,
    bool LocalStore = false,
    string? ContentType = null,
    string? Name = null);

/// <summary>
/// Resolves third-party remote sources (such as CurseForge) and local content packages not
/// natively recognized by the core SDK (protocol/lip-sdk.3.scd, "Host interfaces").
/// </summary>
public interface ISourceProvider {
  bool HandlesLocation(string location);

  Task<IReadOnlyList<ProvidedVersion>> ListVersionsAsync(
      SourceQuery query,
      CancellationToken cancellationToken);

  Task<ProvidedPackage> ReadPackageAsync(
      SourceQuery query,
      string version,
      CancellationToken cancellationToken);

  Task<ProvidedPackage?> ReadLocalAsync(
      string path,
      string side,
      string platform,
      CancellationToken cancellationToken);
}

/// <summary>
/// The game of a workspace (protocol/lip-sdk.3.scd, "Host interfaces"; protocol/lip-package.7.scd, "The
/// game"). The SDK never uninstalls the game.
/// </summary>
public interface IGameProvider {
  /// <summary>
  /// The game installed in workspace, or null when none is.
  /// </summary>
  Task<GameVersion?> InstalledAsync(string workspace, CancellationToken cancellationToken);

  /// <summary>
  /// Installs or upgrades the game in workspace to version with build hint build ("", "windows"
  /// or "linux"), reporting progress to progress.
  /// </summary>
  Task InstallAsync(
      string workspace,
      GameVersion version,
      string build,
      IReporter progress,
      CancellationToken cancellationToken);
}

/// <summary>
/// Runs hook commands in a workspace for the SDK (protocol/lip-sdk.3.scd, "Host interfaces";
/// protocol/lip-workspace.7.scd, "Running programs").
/// </summary>
public interface ICommandRunner {
  /// <summary>
  /// Runs command in directory with env overlaid on the host environment, sending output to
  /// output, and returns its exit code.
  /// </summary>
  Task<int> RunAsync(
      string directory,
      string command,
      IReadOnlyDictionary<string, string> env,
      IReporter output,
      CancellationToken cancellationToken);
}

/// <summary>
/// Receives user-facing messages and progress records from the SDK (protocol/lip-sdk.3.scd, "Host
/// interfaces"). Must be safe to call from several threads.
/// </summary>
public interface IReporter {
  void Info(string message);

  void Success(string message);

  void Warning(string message);

  void Error(string message);

  void Progress(Progress record);
}

/// <summary>
/// Asks the user for confirmation before running hooks or installing/changing the game
/// (protocol/lip-sdk.3.scd, "Host interfaces").
/// </summary>
public interface IConfirmer {
  /// <summary>
  /// Whether the user lets the hook commands of packages run (protocol/lip-workspace.7.scd,
  /// "Confirming hook commands").
  /// </summary>
  Task<bool> ConfirmHooksAsync(
      IReadOnlyList<HookConfirmation> packages,
      CancellationToken cancellationToken);

  /// <summary>
  /// Whether the game current of the workspace (null when none) may be replaced by wanted
  /// (protocol/lip-workspace.7.scd, "The game").
  /// </summary>
  Task<bool> ConfirmGameAsync(
      GameVersion? current,
      GameVersion wanted,
      CancellationToken cancellationToken);
}

/// <summary>
/// The ready-made confirmer of a host that can ask nobody and assumes yes (protocol/lip-sdk.3.scd,
/// "Unattended hosts"): ConfirmHooksAsync returns true and ConfirmGameAsync returns false.
/// </summary>
public sealed class Unattended : IConfirmer {
  public Task<bool> ConfirmHooksAsync(
      IReadOnlyList<HookConfirmation> packages,
      CancellationToken cancellationToken) => throw null!;

  public Task<bool> ConfirmGameAsync(
      GameVersion? current,
      GameVersion wanted,
      CancellationToken cancellationToken) => throw null!;
}

/// <summary>
/// Stores the configuration for the SDK (protocol/lip-sdk.3.scd, "Host interfaces"): of the user
/// when workspace is null, otherwise of the workspace at that absolute path. Must be safe to call
/// from several threads.
/// </summary>
public interface IConfigProvider {
  /// <summary>
  /// The stored value of key, or null when it has none.
  /// </summary>
  Task<string?> GetAsync(string? workspace, string key, CancellationToken cancellationToken);

  /// <summary>
  /// The stored values by key.
  /// </summary>
  Task<IReadOnlyDictionary<string, string>> ListAsync(
      string? workspace,
      CancellationToken cancellationToken);

  Task SetAsync(string? workspace, string key, string value, CancellationToken cancellationToken);

  /// <summary>
  /// Removes the value of key, and succeeds when it has none.
  /// </summary>
  Task DeleteAsync(string? workspace, string key, CancellationToken cancellationToken);
}

/// <summary>
/// What the SDK knows of the system through its host (protocol/lip-sdk.3.scd, "Host interfaces").
/// The SDK reads no system directory, environment variable, registry or setting on its own.
/// </summary>
public interface IEnvironment {
  string AppName { get; }

  string UserAgent { get; }

  string Platform { get; }

  string CacheDir { get; }

  string DataDir { get; }

  string StateDir { get; }

  string TimeZone { get; }

  IReadOnlyList<string> Locales { get; }

  Uri? ProxyFor(Uri url);

  string? GetEnv(string name);

  HttpMessageHandler Transport { get; }
}

/// <summary>
/// The bundle of host interfaces passed to SDK operations (protocol/lip-sdk.3.scd, "host", Host;
/// spelled HostServices in C# so it does not collide with namespace Lip.Sdk.Host).
/// </summary>
public sealed record HostServices(
    IEnvironment Environment,
    IGameProvider? GameProvider = null,
    ICommandRunner? CommandRunner = null,
    IReporter? Reporter = null,
    IConfirmer? Confirmer = null,
    IAssetHandler? AssetHandler = null,
    ISourceProvider? SourceProvider = null,
    IConfigProvider? ConfigProvider = null);
