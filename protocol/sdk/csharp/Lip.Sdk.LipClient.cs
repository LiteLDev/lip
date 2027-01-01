// The declarations of the lip SDK for C#. What they do is defined by protocol/lip-sdk.3.scd.

namespace Lip.Sdk;

/// <summary>
/// The SDK of lip: workspace operations through a Host, and static functions that need none. It is
/// immutable, holds nothing to release, and may be used for any number of workspaces and from
/// several threads at once.
/// </summary>
public sealed class LipClient {
  /// <summary>
  /// Creates a client of host. Throws LipException (ERR_PKG_INVALID_ARGUMENT or
  /// ERR_PKG_INVALID_GITHUB_PROXY) when host is not valid.
  /// </summary>
  public LipClient(Host host) => throw null!;

  /// <summary>
  /// Plans what InstallAsync (or UpdateAsync when update is true) of requests would do without
  /// modifying the workspace.
  /// </summary>
  public Task<IReadOnlyList<PlannedPackage>> PlanAsync(
      string workspace,
      IReadOnlyList<string> requests,
      bool update,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>Installs requests.</summary>
  public Task InstallAsync(
      string workspace,
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Updates requests, or all explicitly installed packages when requests is empty.
  /// </summary>
  public Task UpdateAsync(
      string workspace,
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>Uninstalls requests.</summary>
  public Task UninstallAsync(
      string workspace,
      IReadOnlyList<string> requests,
      OperationOptions options,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Plans a workspace setup without modifying the workspace and without calling Confirmer.
  /// </summary>
  public Task<SetupPlan> PlanSetupAsync(
      string workspace,
      SetupRequest request,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Carries out a workspace setup. Host confirms SetupPlan.LeftOut from PlanSetupAsync before
  /// calling; Confirmer.ConfirmGameAsync is called before installing or changing the game.
  /// </summary>
  public Task SetupAsync(
      string workspace,
      SetupRequest request,
      OperationOptions options,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Lists installed packages as explicit and implicit "&lt;identity&gt;@&lt;version&gt;".
  /// </summary>
  public Task<InstalledList> ListAsync(
      string workspace,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>Lists all installed packages from the state file in installation order.</summary>
  public Task<IReadOnlyList<InstalledPackage>> PackagesAsync(
      string workspace,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>Returns the game of the workspace, or null when none is installed.</summary>
  public Task<GameVersion?> GameAsync(
      string workspace,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>Whether an interrupted operation needs recovery.</summary>
  public Task<bool> HasJournalAsync(
      string workspace,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>Recovers an interrupted operation.</summary>
  public Task RecoverAsync(
      string workspace,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Delegates unowned content discovery to Host.AssetHandler.ScanUnownedAsync and records adopted
  /// packages in state.json.
  /// </summary>
  public Task<IReadOnlyList<string>> AdoptAsync(
      string workspace,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Reads a local path as a content package through Host.SourceProvider.ReadLocalAsync.
  /// </summary>
  public Task<LocalPackage> ReadLocalAsync(
      string path,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Stores a content package archive at &lt;workspace&gt;/.lip/local/&lt;sha256&gt; and returns
  /// its absolute path.
  /// </summary>
  public Task<string> StoreAsync(
      string workspace,
      LocalPackage package,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Drops the state record of a droppable locally-sourced package owning files under pathPrefix
  /// without touching workspace files.
  /// </summary>
  public Task<bool> ReleaseLocalOwnerAsync(
      string workspace,
      string pathPrefix,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>Deletes the cache directory.</summary>
  public Task CacheCleanAsync(CancellationToken cancellationToken = default) => throw null!;

  /// <summary>Returns the size in bytes of the files in the cache directory.</summary>
  public Task<long> CacheSizeAsync(CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// The refs of the git repository at url that start with one of prefixes, with the commit that
  /// each names.
  /// </summary>
  public Task<IReadOnlyDictionary<string, string>> ListRefsAsync(
      Uri url,
      IReadOnlyList<string> prefixes,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>Whether id is a valid package id.</summary>
  public static bool IsValidId(string id) => throw null!;

  /// <summary>Whether variant is a valid variant name.</summary>
  public static bool IsValidVariant(string variant) => throw null!;

  /// <summary>
  /// The key that compares ids ASCII case-insensitively: id with A–Z replaced by a–z.
  /// </summary>
  public static string PackageKey(string id) => throw null!;

  /// <summary>The identity of a package of id in variant.</summary>
  public static string Identity(string id, string variant) => throw null!;

  /// <summary>The id without a leading levimc.internal/.</summary>
  public static string DisplayId(string id) => throw null!;

  /// <summary>
  /// Parses a remote repository source &lt;id&gt;[#&lt;variant&gt;][@&lt;version&gt;], expanding a
  /// short id; null when spec is not valid.
  /// </summary>
  public static PackageSpec? ParseSpec(string spec) => throw null!;

  /// <summary>
  /// Classifies a key of deps with its value. Throws LipException (ERR_PKG_INVALID_ARGUMENT) when
  /// the key or value is not valid.
  /// </summary>
  public static DependencyKey ClassifyDependency(string key, string value) => throw null!;

  /// <summary>
  /// Parses a levimc: link. Throws LipException (ERR_PKG_INVALID_ARGUMENT) when the link is not
  /// valid.
  /// </summary>
  public static DeepLink ParseLink(string link) => throw null!;

  /// <summary>Whether argument is a link of the scheme levimc (ASCII case-insensitively).</summary>
  public static bool IsLink(string argument) => throw null!;

  /// <summary>
  /// Extracts the link from an argument list (--uri &lt;link&gt;, --uri=&lt;link&gt;, or
  /// &lt;link&gt;); null when none is present.
  /// </summary>
  public static string? LinkFromArgs(IReadOnlyList<string> arguments) => throw null!;

  /// <summary>
  /// Parses a strict SemVer 2.0.0 version without a leading "v"; null when version is not valid.
  /// </summary>
  public static SemVer? ParseVersion(string version) => throw null!;

  /// <summary>SemVer precedence: negative, 0 or positive.</summary>
  public static int CompareVersions(string a, string b) => throw null!;

  /// <summary>Whether version is a prerelease.</summary>
  public static bool IsPrerelease(string version) => throw null!;

  /// <summary>
  /// Whether version is stable (not a prerelease).
  /// </summary>
  public static bool IsStable(string version) => throw null!;

  /// <summary>
  /// Whether version satisfies range. An invalid range is satisfied by no version.
  /// </summary>
  public static bool Satisfies(string version, string range) => throw null!;

  /// <summary>
  /// Parses a build of the game, one rule for the server and the client; null when build is not a
  /// build of the game.
  /// </summary>
  public static GameVersion? ParseGameVersion(string build) => throw null!;

  /// <summary>Whether two game build strings name the same build.</summary>
  public static bool GamesEqual(string a, string b) => throw null!;

  /// <summary>The state file path relative to a workspace: .lip/state.json.</summary>
  public const string StateFileName = ".lip/state.json";

  /// <summary>The journal file path relative to a workspace: .lip/journal.</summary>
  public const string JournalFileName = ".lip/journal";

  /// <summary>The workspace lock file path relative to a workspace: .lip/lock.</summary>
  public const string LockFileName = ".lip/lock";

  /// <summary>Parses a lip.toml document with its templates rendered.</summary>
  public static PackageFile ParsePackageFile(byte[] text) => throw null!;

  /// <summary>Reads the state file of workspace; null when none exists.</summary>
  public static StateFile? ReadState(string workspace) => throw null!;

  /// <summary>Initializes lip.toml in directory.</summary>
  public static Task<PackageFile> InitPackageAsync(
      string directory,
      InitOptions options,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>Migrates tooth.json in directory to lip.toml.</summary>
  public static Task<PackageFile> MigratePackageAsync(
      string directory,
      IAsker answer,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>Opens a directory archive at path.</summary>
  public static IStreamArchiveReader OpenDirectory(string path) => throw null!;

  /// <summary>Opens a ZIP archive at path.</summary>
  public static IStreamArchiveReader OpenZip(string path) => throw null!;

  /// <summary>
  /// Validates and normalizes a github_proxy value; throws LipException
  /// (ERR_PKG_INVALID_GITHUB_PROXY) when invalid.
  /// </summary>
  public static string NormalizeGithubProxy(string value) => throw null!;

  /// <summary>Whether value is a valid github_proxy value.</summary>
  public static bool IsValidGithubProxy(string value) => throw null!;

  /// <summary>Rewrites a GitHub request URL through proxy, or null when no proxy applies.</summary>
  public static Uri? RewriteGithubUrl(string proxy, Uri url) => throw null!;

  /// <summary>Whether timeZone and locales indicate mainland China.</summary>
  public static bool IsMainlandChina(string timeZone, IReadOnlyList<string> locales) =>
      throw null!;
}
