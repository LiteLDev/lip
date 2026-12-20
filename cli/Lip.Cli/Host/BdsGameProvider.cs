using System.IO.Abstractions;
using System.IO.Compression;
using Lip.Cli.Infrastructure;
using Lip.Cli.Modules.Catalog;
using Lip.Sdk.Host;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Versions;

namespace Lip.Cli.Host;

/// The game of lip, the server of Minecraft (IGameProvider; protocol/lip-package.7.scd, "The server"):
/// its builds come from Lip.Sdk.Catalog.CatalogClient.GameVersionsAsync, and each build from its
/// zip on www.minecraft.net. Installing it prepares the system for the Windows server
/// (protocol/lip-workspace.7.scd, "System dependencies").
public sealed class BdsGameProvider(
    IFileSystem fileSystem,
    IUserInteraction userInteraction,
    IFileDownloader downloader,
    ISystemPreparer? systemPreparer = null,
    Func<string, CancellationToken, Task<IReadOnlyList<GameVersion>>>? listBuilds = null,
    CatalogClient? catalog = null) : IGameProvider {
  /// The files that a new build does not replace (protocol/lip-package.7.scd, "The server").
  private static readonly string[] _preserve =
      ["server.properties", "allowlist.json", "permissions.json"];

  /// What installing a build deletes first; the first only for the Windows server.
  private static readonly string[] _purge = [
    "bedrock_server.exe.bak",
    "packet-statistics.txt",
    "valid_known_packs.json",
    "behavior_packs/",
    "config/",
    "definitions/",
    "development_behavior_packs/",
    "development_resource_packs/",
    "development_skin_packs/",
    "resource_packs/",
    "world_templates/",
  ];

  private readonly IFileSystem _fs = fileSystem;
  private readonly IUserInteraction _ui = userInteraction;
  private readonly IFileDownloader _downloader = downloader;
  private readonly ISystemPreparer? _systemPreparer = systemPreparer;
  private readonly Func<string, CancellationToken, Task<IReadOnlyList<GameVersion>>> _listBuilds =
      listBuilds ?? ((platform, token) =>
          (catalog ?? Catalog.Open(
              new CatalogOptions("server", GameSetup.ServerPlatform),
              new HostServices(Invocation.Current.Environment)))
              .GameVersionsAsync("server", platform, token));

  /// The user accepts the license of Rosetta 2 (--accept-rosetta-license).
  public bool AcceptRosettaLicense { get; set; }

  /// The game that the state file of the workspace records.
  public Task<GameVersion?> InstalledAsync(string workspace, CancellationToken cancellationToken) {
    cancellationToken.ThrowIfCancellationRequested();
    if (!_fs.File.Exists(_fs.Path.Join(workspace, PackageFile.StateFileName))) {
      return Task.FromResult<GameVersion?>(null);
    }

    StateFile? state = PackageFile.ReadState(workspace);
    if (state?.Game is not { } record) {
      return Task.FromResult<GameVersion?>(null);
    }

    GameVersion? parsed = Versions.ParseGame(record.Build);
    return Task.FromResult(parsed is null ? null : parsed with { BuildHint = record.BuildHint });
  }

  public async Task InstallAsync(
      string workspace,
      GameVersion version,
      string build,
      IReporter progress,
      CancellationToken cancellationToken) {
    GameBuild gameBuild = BuildOf(build);
    string platform = gameBuild == GameBuild.Linux ? "linux-x64" : "win-x64";
    IReadOnlyList<GameVersion> builds = await _listBuilds(platform, cancellationToken);
    GameVersion? matched = builds.FirstOrDefault(b =>
        Versions.GamesEqual(b.Build, version.Build)
        || (version.Patch is not null && string.Equals(b.Patch, version.Patch, StringComparison.Ordinal))
        || (version.Patch is null && string.Equals(b.Release, version.Release, StringComparison.Ordinal)));
    if (matched is null) {
      throw new InvalidOperationException(
          $"The server builds list has no {GameSetup.Name(gameBuild)} build for the game"
          + $" {version.Patch ?? version.Release}.");
    }

    string directory = gameBuild == GameBuild.Linux ? "bin-linux" : "bin-win";
    string archiveUrl =
        $"https://www.minecraft.net/bedrockdedicatedserver/{directory}/bedrock-server-"
        + $"{matched.Build.TrimStart('v', 'V')}.zip";

    if (gameBuild == GameBuild.Windows && _systemPreparer is not null) {
      await _systemPreparer.Prepare(
          GameSetup.ServerPlatform, workspace, AcceptRosettaLicense, cancellationToken);
    }

    Report(progress, ProgressStage.Download, done: false);
    byte[] zip = await _downloader.Download(archiveUrl);
    cancellationToken.ThrowIfCancellationRequested();
    Report(progress, ProgressStage.Extract, done: false);
    foreach (string purged in _purge.Skip(gameBuild == GameBuild.Windows ? 0 : 1)) {
      string path = _fs.Path.Join(workspace, purged.TrimEnd('/'));
      if (purged.EndsWith('/') && _fs.Directory.Exists(path)) {
        _fs.Directory.Delete(path, recursive: true);
      } else if (_fs.File.Exists(path)) {
        _fs.File.Delete(path);
      }
    }

    using ZipArchive entries = new(new MemoryStream(zip), ZipArchiveMode.Read);
    foreach (ZipArchiveEntry entry in entries.Entries) {
      if (Target(workspace, entry) is not string target) {
        continue;
      }

      if (entry.FullName.EndsWith('/')) {
        _fs.Directory.CreateDirectory(target);
        continue;
      }

      if (_preserve.Contains(entry.FullName, StringComparer.Ordinal) && _fs.File.Exists(target)) {
        continue;
      }

      _fs.Directory.CreateDirectory(_fs.Path.GetDirectoryName(target)!);
      using (Stream source = entry.Open())
      using (Stream destination = _fs.File.Create(target)) {
        await source.CopyToAsync(destination, cancellationToken);
      }

      if (gameBuild == GameBuild.Linux && entry.FullName == WorkspaceProgram.LinuxServerFileName
          && !OperatingSystem.IsWindows()) {
        _fs.File.SetUnixFileMode(target, _fs.File.GetUnixFileMode(target)
            | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
      }
    }

    RunTrace.Write("game", $"Installed the {GameSetup.Name(gameBuild)} server {matched.Build} in {workspace}");
    Report(progress, ProgressStage.Extract, done: true);
    _ = _ui;
  }

  private static GameBuild BuildOf(string buildHint) => buildHint switch {
    "linux" => GameBuild.Linux,
    "" or "windows" => GameBuild.Windows,
    _ => throw new ArgumentException(
        $"'{buildHint}' is not a build of the server: it is windows or linux.", nameof(buildHint)),
  };

  private string? Target(string workspace, ZipArchiveEntry entry) {
    string name = entry.FullName.Replace('\\', '/');
    if (name.Length == 0 || name.StartsWith('/') || name.Contains(':')
        || name.Split('/').Any(s => s is "." or "..")) {
      return null;
    }

    return _fs.Path.Join(workspace, name);
  }

  private static void Report(IReporter progress, ProgressStage stage, bool done) =>
      progress.Progress(new Progress("game", stage, Package: null, ProgressUnit.Bytes, 0, 0, done));
}
