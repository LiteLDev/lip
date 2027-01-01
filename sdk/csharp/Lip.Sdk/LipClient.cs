using System.IO.Abstractions;
using Lip.Sdk.Internal.Config;
using Lip.Sdk.Internal.Engine;
using Lip.Sdk.Internal.Git;
using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Mcmod;
using Lip.Sdk.Internal.Services;

namespace Lip.Sdk;

/// The SDK of lip (protocol/lip-sdk.3.scd, "Lip"): workspace operations through a Host, and static
/// functions that need none. It is immutable, holds nothing to release, and may be used for any
/// number of workspaces and from several threads at once.
public sealed partial class LipClient {
  private readonly Host _host;
  private readonly IFileSystem _fs;
  private readonly EngineNetwork _network;

  /// Throws LipException (ERR_PKG_INVALID_ARGUMENT or ERR_PKG_INVALID_GITHUB_PROXY) when host is not
  /// valid (protocol/lip-sdk.3.scd, "Host").
  public LipClient(Host host) {
    Require(host is not null, "There is no host.");
    Require(host!.Environment is not null, "The host has no environment.");
    Require(!string.IsNullOrWhiteSpace(host.Environment!.CacheDir), "The host has no cache directory.");
    Require(host.Environment.Transport is not null, "The host has no HTTP transport.");
    Require(host.Profile is not null, "The host has no profile.");
    _ = McmodService.SideOf(host.Profile!);
    Require(!string.IsNullOrWhiteSpace(host.Profile!.Platform), "The profile of the host has no platform.");
    string proxy = host.Config?.GithubProxy ?? "";
    if (!GithubProxyHelper.IsValid(proxy)) {
      // The value is not shown: it may hold credentials.
      throw new LipException(
          ErrorCodes.PkgInvalidGithubProxy,
          "The GitHub proxy of the host is not valid: it must be a URL prefix like"
          + " https://example.com/, or empty to reach GitHub directly.");
    }

    _host = host;
    _fs = SdkTestHooks.FileSystemFor(host.Environment);
    _network = new EngineNetwork(proxy, host.Environment);
  }

  /// Plans what InstallAsync (or UpdateAsync when update is true) of requests would do without
  /// modifying the workspace.
  public Task<IReadOnlyList<PlannedPackage>> PlanAsync(
      string workspace,
      IReadOnlyList<string> requests,
      bool update,
      CancellationToken cancellationToken = default) =>
      OnWorkspace(workspace).PlanAsync(requests, update, cancellationToken);

  /// Installs requests (protocol/lip-install.1.scd).
  public Task InstallAsync(
      string workspace,
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) =>
      OnWorkspace(workspace).InstallAsync(requests, options, cancellationToken);

  /// Updates requests, or all explicitly installed packages when requests is empty
  /// (protocol/lip-update.1.scd).
  public Task UpdateAsync(
      string workspace,
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) =>
      OnWorkspace(workspace).UpdateAsync(requests, options, cancellationToken);

  /// Uninstalls requests (protocol/lip-uninstall.1.scd).
  public Task UninstallAsync(
      string workspace,
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) =>
      OnWorkspace(workspace).UninstallAsync(requests, options, cancellationToken);

  /// Plans a workspace setup without modifying the workspace and without calling Confirmer
  /// (protocol/lip-setup.1.scd; protocol/lip-sdk.3.scd, "Workspace setup").
  public Task<SetupPlan> PlanSetupAsync(
      string workspace,
      SetupRequest request,
      CancellationToken cancellationToken = default) =>
      OnWorkspace(workspace).PlanSetupAsync(request, cancellationToken);

  /// Carries out a workspace setup (protocol/lip-setup.1.scd; protocol/lip-sdk.3.scd, "Workspace
  /// setup").
  public Task SetupAsync(
      string workspace,
      SetupRequest request,
      OperationOptions options,
      CancellationToken cancellationToken = default) =>
      OnWorkspace(workspace).SetupAsync(request, options, cancellationToken);

  /// Lists installed packages as explicit and implicit "&lt;identity&gt;@&lt;version&gt;"
  /// (protocol/lip-list.1.scd).
  public Task<InstalledList> ListAsync(
      string workspace,
      CancellationToken cancellationToken = default) =>
      OnWorkspace(workspace).ListAsync(cancellationToken);

  /// Lists all installed packages from the state file in installation order.
  public Task<IReadOnlyList<InstalledPackage>> PackagesAsync(
      string workspace,
      CancellationToken cancellationToken = default) =>
      OnWorkspace(workspace).PackagesAsync(cancellationToken);

  /// The game of the workspace, or null when none is installed (protocol/lip-workspace.7.scd, "The
  /// game").
  public Task<GameVersion?> GameAsync(
      string workspace,
      CancellationToken cancellationToken = default) =>
      OnWorkspace(workspace).GameAsync(cancellationToken);

  /// Whether an interrupted operation needs recovery (protocol/lip-workspace.7.scd, "Atomicity", rule
  /// 5).
  public Task<bool> HasJournalAsync(
      string workspace,
      CancellationToken cancellationToken = default) =>
      OnWorkspace(workspace).HasJournalAsync(cancellationToken);

  /// Recovers an interrupted operation (protocol/lip-workspace.7.scd, "Atomicity", rule 5).
  public Task RecoverAsync(
      string workspace,
      CancellationToken cancellationToken = default) =>
      OnWorkspace(workspace).RecoverAsync(cancellationToken);

  /// Records the unowned content that Host.AssetHandler.ScanUnownedAsync finds
  /// (protocol/lip-workspace.7.scd, "Adoption"), and returns the identities adopted.
  public Task<IReadOnlyList<string>> AdoptAsync(
      string workspace,
      CancellationToken cancellationToken = default) =>
      OnWorkspace(workspace).AdoptAsync(cancellationToken);

  /// Reads a local path as a content package through Host.SourceProvider.ReadLocalAsync
  /// (protocol/lip-sdk.3.scd, "Lip").
  public async Task<LocalPackage> ReadLocalAsync(
      string path,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(path);
    if (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Reading local package was cancelled.");
    }

    HostContext.Use(_host.Environment);
    string fullPath = _fs.Path.GetFullPath(path);
    if (!_fs.File.Exists(fullPath) && !_fs.Directory.Exists(fullPath)) {
      throw new LipException(
          ErrorCodes.PkgLocalNotFound,
          $"There is no file or directory '{path}'.");
    }

    if (_host.SourceProvider is null) {
      throw new LipException(
          ErrorCodes.PkgLocalNotAPackage,
          $"'{path}' cannot be read as a content package because the host provides no SourceProvider.");
    }

    ProvidedPackage? provided;
    try {
      provided = await _host.SourceProvider.ReadLocalAsync(
          fullPath, _host.Profile.Side, _host.Profile.Platform, cancellationToken);
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Reading local package was cancelled.", ex);
    }

    if (provided is null) {
      throw new LipException(
          ErrorCodes.PkgLocalNotAPackage,
          $"'{path}' does not name a recognized content package.");
    }

    try {
      PackageFileDocument parsed = PackageFileParser.Parse(provided.Manifest);
      byte[] archive = await LocalArchiveBuilder.BuildAsync(
          provided.Manifest, provided.Archive, cancellationToken);
      string fallbackName = _fs.Directory.Exists(fullPath)
          ? _fs.Path.GetFileName(_fs.Path.TrimEndingDirectorySeparator(fullPath))
          : _fs.Path.GetFileNameWithoutExtension(fullPath);
      string type = provided.ContentType
          ?? parsed.SelectEntry("", new LipEnvironment(McmodService.SideOf(_host.Profile), _host.Profile.Platform))
              ?.Assets.FirstOrDefault()?.Type.ToToml()
          ?? "";
      return new LocalPackage(
          parsed.Id,
          parsed.Version.ToString(),
          provided.Name ?? fallbackName,
          type,
          provided.Manifest) {
        Archive = archive,
      };
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Reading local package was cancelled.", ex);
    }
    finally {
      provided.Archive?.Dispose();
    }
  }

  /// Stores the archive of a content package at &lt;workspace&gt;/.lip/local/&lt;sha256&gt; and
  /// returns its absolute path (protocol/lip-sdk.3.scd, "Local content").
  public Task<string> StoreAsync(
      string workspace,
      LocalPackage package,
      CancellationToken cancellationToken = default) =>
      OnWorkspace(workspace).StoreAsync(package, cancellationToken);

  /// Drops the state record of a droppable locally-sourced package owning files under pathPrefix
  /// without touching workspace files (protocol/lip-sdk.3.scd, "Local package ownership").
  public Task<bool> ReleaseLocalOwnerAsync(
      string workspace,
      string pathPrefix,
      CancellationToken cancellationToken = default) =>
      OnWorkspace(workspace).ReleaseLocalOwnerAsync(pathPrefix, cancellationToken);

  /// Deletes the cache directory (protocol/lip-cache.1.scd).
  public Task CacheCleanAsync(CancellationToken cancellationToken = default) =>
      OperationScope.Run(_fs, _host, async () => {
        cancellationToken.ThrowIfCancellationRequested();
        await new CacheService(
            _fs, new ReporterUserInteraction(_host.Reporter), _host.Environment.CacheDir).Clean();
        return true;
      }, cancellationToken);

  /// The size in bytes of the files in the cache directory (protocol/lip-cache.1.scd).
  public Task<long> CacheSizeAsync(CancellationToken cancellationToken = default) =>
      OperationScope.Run(_fs, _host, () => {
        cancellationToken.ThrowIfCancellationRequested();
        IDirectoryInfo cache = _fs.DirectoryInfo.New(_host.Environment.CacheDir);
        return Task.FromResult(cache.Exists
            ? cache.EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length)
            : 0L);
      }, cancellationToken);

  /// The refs of the git repository at url that start with one of prefixes, with the commit that
  /// each names (protocol/lip-package.7.scd, "Remote repositories").
  public async Task<IReadOnlyDictionary<string, string>> ListRefsAsync(
      Uri url,
      IReadOnlyList<string> prefixes,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(url);
    ArgumentNullException.ThrowIfNull(prefixes);
    HostContext.Use(_host.Environment);
    OperationScope.UseToken(cancellationToken);
    try {
      cancellationToken.ThrowIfCancellationRequested();
      IReadOnlyList<GitRemoteRef> refs = await _network.Git.ListRefs(
          Flurl.Url.Parse(url.AbsoluteUri), prefixes);
      cancellationToken.ThrowIfCancellationRequested();
      Dictionary<string, string> result = new(StringComparer.Ordinal);
      foreach (GitRemoteRef r in refs) {
        if (prefixes.Any(prefix => r.Name.StartsWith(prefix, StringComparison.Ordinal))) {
          result[r.Name] = r.PeeledObjectId ?? r.ObjectId;
        }
      }

      return result;
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Listing git refs was cancelled.", ex);
    }
    catch (Exception ex) when (ex is not LipException) {
      throw new LipException(ErrorCodes.PkgDownloadFailed, ex.Message, ex);
    }
  }

  private WorkspaceEngine OnWorkspace(string workspace) {
    ArgumentNullException.ThrowIfNull(workspace);
    return new WorkspaceEngine(_fs, workspace, _host, _network);
  }

  private static void Require(bool valid, string message) {
    if (!valid) {
      throw new LipException(ErrorCodes.PkgInvalidArgument, message);
    }
  }
}
