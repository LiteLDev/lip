namespace Lip.Sdk.Tests;

/// A LipClient for one workspace, which the tests of workspace operations use.
internal sealed class WorkspaceLip(LipClient lip, string workspace) {
  public LipClient Lip { get; } = lip;

  public string Workspace { get; } = workspace;

  public static WorkspaceLip Open(string workspace, HostProfile profile, Host host) =>
      new(new LipClient(host with { Profile = profile }), workspace);

  public Task<IReadOnlyList<PlannedPackage>> PlanAsync(
      IReadOnlyList<string> requests, bool update, CancellationToken token = default) =>
      Lip.PlanAsync(Workspace, requests, update, token);

  public Task InstallAsync(
      IReadOnlyList<string> requests, OperationOptions options, CancellationToken token = default) =>
      Lip.InstallAsync(Workspace, requests, options, token);

  public Task UpdateAsync(
      IReadOnlyList<string> requests, OperationOptions options, CancellationToken token = default) =>
      Lip.UpdateAsync(Workspace, requests, options, token);

  public Task UninstallAsync(
      IReadOnlyList<string> requests, OperationOptions options, CancellationToken token = default) =>
      Lip.UninstallAsync(Workspace, requests, options, token);

  public Task<SetupPlan> PlanSetupAsync(SetupRequest request, CancellationToken token = default) =>
      Lip.PlanSetupAsync(Workspace, request, token);

  public Task SetupAsync(
      SetupRequest request, OperationOptions options, CancellationToken token = default) =>
      Lip.SetupAsync(Workspace, request, options, token);

  public Task<InstalledList> ListAsync(CancellationToken token = default) =>
      Lip.ListAsync(Workspace, token);

  public Task<IReadOnlyList<InstalledPackage>> PackagesAsync(CancellationToken token = default) =>
      Lip.PackagesAsync(Workspace, token);

  public Task<GameVersion?> GameAsync(CancellationToken token = default) =>
      Lip.GameAsync(Workspace, token);

  public Task<bool> HasJournalAsync(CancellationToken token = default) =>
      Lip.HasJournalAsync(Workspace, token);

  public Task RecoverAsync(CancellationToken token = default) => Lip.RecoverAsync(Workspace, token);

  public Task<IReadOnlyList<string>> AdoptAsync(CancellationToken token = default) =>
      Lip.AdoptAsync(Workspace, token);

  public Task<LocalPackage> ReadLocalAsync(string path, CancellationToken token = default) =>
      Lip.ReadLocalAsync(Path.GetFullPath(path, Workspace), token);

  public Task<string> StoreAsync(LocalPackage package, CancellationToken token = default) =>
      Lip.StoreAsync(Workspace, package, token);

  public Task<bool> ReleaseLocalOwnerAsync(string pathPrefix, CancellationToken token = default) =>
      Lip.ReleaseLocalOwnerAsync(Workspace, pathPrefix, token);

  public Task CacheCleanAsync(CancellationToken token = default) => Lip.CacheCleanAsync(token);

  public Task<long> CacheSizeAsync(CancellationToken token = default) => Lip.CacheSizeAsync(token);
}
