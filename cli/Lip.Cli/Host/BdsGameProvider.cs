using System.IO.Abstractions;
using System.IO.Compression;
using Lip.Cli.Infrastructure;
using Lip.Cli.Internal;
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

    return Task.FromResult(GameOf(PackageFile.ReadState(workspace)));
  }

  /// The game that a state file records.
  internal static GameVersion? GameOf(StateFile? state) {
    if (state?.Game is not { } record) {
      return null;
    }

    GameVersion? parsed = Versions.ParseGame(record.Build);
    return parsed is null ? null : parsed with { BuildHint = record.BuildHint };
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

    string archiveUrl = ServerFileRecord.ArchiveUrl(gameBuild, matched.Build);

    if (gameBuild == GameBuild.Windows && _systemPreparer is not null) {
      await _systemPreparer.Prepare(
          GameSetup.ServerPlatform, workspace, AcceptRosettaLicense, cancellationToken);
    }

    Report(progress, ProgressStage.Download, done: false);
    await using Stream zip = await OpenArchive(archiveUrl, cancellationToken);
    cancellationToken.ThrowIfCancellationRequested();
    using ZipArchive entries = new(zip, ZipArchiveMode.Read, leaveOpen: true);
    Report(progress, ProgressStage.Extract, done: false);
    foreach (string purged in _purge.Skip(gameBuild == GameBuild.Windows ? 0 : 1)) {
      string path = _fs.Path.Join(workspace, purged.TrimEnd('/'));
      if (purged.EndsWith('/') && _fs.Directory.Exists(path)) {
        _fs.Directory.Delete(path, recursive: true);
      } else if (_fs.File.Exists(path)) {
        _fs.File.Delete(path);
      }
    }

    List<string> written = [];
    foreach (ZipArchiveEntry entry in entries.Entries) {
      cancellationToken.ThrowIfCancellationRequested();
      if (ServerFileRecord.EntryPath(entry.FullName) is not string name) {
        continue;
      }

      string target = _fs.Path.Join(workspace, name);

      if (entry.FullName.EndsWith('/')) {
        _fs.Directory.CreateDirectory(target);
        continue;
      }

      if (_preserve.Contains(entry.FullName, StringComparer.Ordinal) && _fs.File.Exists(target)) {
        continue;
      }

      _fs.Directory.CreateDirectory(_fs.Path.GetDirectoryName(target)!);
      try {
        using Stream source = entry.Open();
        using Stream destination = _fs.File.Create(target);
        await source.CopyToAsync(destination, cancellationToken);
      }
      catch (InvalidDataException) {
        // The next install downloads it again.
        (_downloader as ICachedFileDownloader)?.Forget(archiveUrl, _fs);
        throw;
      }

      written.Add(name);

      if (gameBuild == GameBuild.Linux && entry.FullName == WorkspaceProgram.LinuxServerFileName
          && !OperatingSystem.IsWindows()) {
        _fs.File.SetUnixFileMode(target, _fs.File.GetUnixFileMode(target)
            | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
      }
    }

    await ServerFileRecord.WriteAsync(_fs, workspace, written);
    RunTrace.Write("game", $"Installed the {GameSetup.Name(gameBuild)} server {matched.Build} in {workspace}");
    Report(progress, ProgressStage.Extract, done: true);
    _ = _ui;
  }

  /// The archive of the server, read from its file in the cache once it is checked, so that
  /// what is no archive changes nothing in the workspace.
  private async Task<Stream> OpenArchive(string url, CancellationToken cancellationToken) {
    if (_downloader is ICachedFileDownloader cached) {
      return await cached.OpenCachedAsync(
          url, _fs, (content, unsure, ct) => CheckArchive(url, content, unsure, ct),
          cancellationToken);
    }

    MemoryStream bytes = new(await _downloader.Download(url), writable: false);
    await CheckArchive(url, bytes, everyFile: false, cancellationToken);
    bytes.Position = 0;
    return bytes;
  }

  /// Checks that content is a ZIP archive and, with everyFile, that each of its files is whole.
  private static async Task CheckArchive(
      string url, Stream content, bool everyFile, CancellationToken ct) {
    try {
      using ZipArchive zip = new(content, ZipArchiveMode.Read, leaveOpen: true);
      IReadOnlyList<ZipArchiveEntry> entries = zip.Entries;
      if (!everyFile) {
        return;
      }

      byte[] buffer = new byte[81920];
      foreach (ZipArchiveEntry entry in entries) {
        ct.ThrowIfCancellationRequested();
        if (entry.FullName.EndsWith('/') || ServerFileRecord.EntryPath(entry.FullName) is null) {
          continue;
        }

        await using Stream stream = entry.Open();
        Crc32 crc = new();
        long length = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, ct)) > 0) {
          crc.Append(buffer.AsSpan(0, read));
          length += read;
        }

        if (length != entry.Length || crc.Value != entry.Crc32) {
          throw new InvalidDataException($"The file '{entry.FullName}' in it is damaged.");
        }
      }
    }
    catch (InvalidDataException ex) {
      throw new InvalidDataException(
          $"The archive of the server from {url} is not a valid ZIP archive: {ex.Message}", ex);
    }
  }

  private static GameBuild BuildOf(string buildHint) => buildHint switch {
    "linux" => GameBuild.Linux,
    "" or "windows" => GameBuild.Windows,
    _ => throw new ArgumentException(
        $"'{buildHint}' is not a build of the server: it is windows or linux.", nameof(buildHint)),
  };

  private static void Report(IReporter progress, ProgressStage stage, bool done) =>
      progress.Progress(new Progress("game", stage, Package: null, ProgressUnit.Bytes, 0, 0, done));
}
