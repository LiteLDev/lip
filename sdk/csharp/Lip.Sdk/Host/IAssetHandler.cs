using System.Text.Json;

namespace Lip.Sdk;

/// Request passed to IAssetHandler.PlanInstallAsync during early validation
/// (protocol/lip-sdk.3.scd, "Host interfaces").
public sealed record AssetPlanRequest(
    string Workspace,
    string PackageIdentity,
    string PackageVersion,
    string AssetType,
    string AssetHint,
    IArchiveReader Archive,
    JsonElement? ExistingState = null);

/// One file write planned by IAssetHandler.PlanInstallAsync (protocol/lip-sdk.3.scd, "Host
/// interfaces").
public sealed record PlannedWrite(
    string Dest,
    IArchiveReader? SourceArchive = null,
    string? SourceKey = null,
    byte[]? Content = null,
    bool Owned = true,
    bool SkipIfExists = false);

/// Result returned by IAssetHandler.PlanInstallAsync (protocol/lip-sdk.3.scd, "Host interfaces").
public sealed record AssetPlanResult(
    IReadOnlyList<PlannedWrite> Writes,
    JsonElement? State = null);

/// One package's files, asset types and persisted asset_data passed to
/// IAssetHandler.FinalizeAssetsAsync and ScanUnownedAsync.
public sealed record PackageAssetState(
    string Identity,
    IReadOnlyList<string> Files,
    IReadOnlyList<string> AssetTypes,
    IReadOnlyDictionary<string, JsonElement>? AssetData = null);

/// Request passed to IAssetHandler.FinalizeAssetsAsync inside the active transaction before
/// commit (protocol/lip-sdk.3.scd, "Host interfaces").
public sealed record AssetFinalizeRequest(
    string Workspace,
    IReadOnlyList<PackageAssetState> Installed,
    IReadOnlyList<PackageAssetState> Uninstalled);

/// One journaled file write returned by IAssetHandler.FinalizeAssetsAsync (protocol/lip-sdk.3.scd,
/// "Host interfaces").
public sealed record FileWrite(string Path, byte[] Content);

/// Request passed to IAssetHandler.ScanUnownedAsync during LipClient.AdoptAsync
/// (protocol/lip-sdk.3.scd, "Host interfaces").
public sealed record UnownedScanRequest(
    string Workspace,
    string Side,
    string Platform,
    IReadOnlyList<PackageAssetState> Installed);

/// One unowned content item returned by IAssetHandler.ScanUnownedAsync (protocol/lip-sdk.3.scd,
/// "Host interfaces").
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

/// Handles non-built-in asset types (any asset type other than "self" and "zip") in two
/// transactional phases and discovers unowned content during LipClient.AdoptAsync
/// (protocol/lip-sdk.3.scd, "Host interfaces").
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
