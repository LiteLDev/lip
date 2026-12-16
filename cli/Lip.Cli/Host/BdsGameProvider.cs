using System.Globalization;
using System.IO.Abstractions;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using Flurl.Http;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Lock;
using Lip.Sdk.PackageFile;
using Semver;

using GameVersion = Lip.Sdk.Versions.GameVersion;

namespace Lip.Cli.Host;

/// The game of lip, the server of Minecraft (IGameProvider; prot/lip-package.7.scd, "The server"):
/// its builds come from the builds list, https://levimc.org/api/v5/mc/bds/versions/index.json,
/// and each build from its zip on www.minecraft.net. The SDK installs it once the host agreed
/// (UserInteractionConfirmer.ConfirmGameAsync, which asks for the license of the game). Installing
/// it prepares the system for the Windows server (prot/lip-workspace.7.scd, "System
/// dependencies"). It never reads the repositories github.com/LiteLDev/minecraft or
/// github.com/LiteLDev/bds, and never uninstalls the game.
public sealed partial class BdsGameProvider(
    IFileSystem fileSystem,
    IUserInteraction userInteraction,
    IFileDownloader downloader,
    ISystemPreparer? systemPreparer = null,
    Func<CancellationToken, Task<string>>? readBuilds = null) : IGameProvider {
  /// Where the builds list is.
  public const string BuildsUrl = "https://levimc.org/api/v5/mc/bds/versions/index.json";

  /// The files that a new build does not replace (prot/lip-package.7.scd, "The server").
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
  private readonly Func<CancellationToken, Task<string>> _readBuilds = readBuilds ?? ReadBuilds;

  /// The user accepts the license of Rosetta 2 (--accept-rosetta-license).
  public bool AcceptRosettaLicense { get; set; }

  /// The game that the state file of the workspace records: its build and build hint, or,
  /// without a build, the release of its package of the game.
  public async Task<GameVersion?> InstalledAsync(
      string workspace, CancellationToken cancellationToken) {
    cancellationToken.ThrowIfCancellationRequested();
    LockFile? lockFile = await new LockStore(_fs).Load(workspace);
    if (GameSetup.Game(lockFile) is not { } game) {
      return null;
    }

    string hint = lockFile!.Game?.BuildHint ?? "";
    return lockFile.Game is { } record && VirtualGame.Describe(record.Build, hint) is { } recorded
        ? recorded
        : SemVersion.TryParse(game.Version, SemVersionStyles.Strict, out SemVersion? version)
            ? VirtualGame.Describe(VirtualGame.BuildOf(version), hint)
            : null;
  }

  public async Task InstallAsync(
      string workspace,
      GameVersion version,
      string build,
      IProgress<Progress>? progress,
      CancellationToken cancellationToken) {
    SemVersion release = VirtualGame.VersionOf(version)
        ?? throw new ArgumentException(
            $"'{version.Build}' is not a build of the server.", nameof(version));
    await InstallAsync(workspace, release, BuildOf(build), progress, cancellationToken);
  }

  private async Task InstallAsync(
      string workspace,
      SemVersion version,
      GameBuild build,
      IProgress<Progress>? progress,
      CancellationToken cancellationToken) {
    string archive = await ArchiveUrl(build, version, cancellationToken)
        ?? throw new InvalidOperationException(
            $"The builds list ({BuildsUrl}) has no {GameSetup.Name(build)} build of the game"
            + $" {version}.");
    if (build == GameBuild.Windows && _systemPreparer is not null) {
      await _systemPreparer.Prepare(
          McmodService.Platform, workspace, AcceptRosettaLicense, cancellationToken);
    }

    Report(progress, ProgressStage.Download, done: false);
    byte[] zip = await _downloader.Download(archive);
    cancellationToken.ThrowIfCancellationRequested();
    Report(progress, ProgressStage.Extract, done: false);
    foreach (string purged in _purge.Skip(build == GameBuild.Windows ? 0 : 1)) {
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

      if (build == GameBuild.Linux && entry.FullName == WorkspaceProgram.LinuxServerFileName
          && !OperatingSystem.IsWindows()) {
        _fs.File.SetUnixFileMode(target, _fs.File.GetUnixFileMode(target)
            | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
      }
    }

    RunTrace.Write("game", $"Installed the {GameSetup.Name(build)} server {version} in {workspace}");
    Report(progress, ProgressStage.Extract, done: true);
  }

  /// The versions of a build in the builds list (prot/lip-package.7.scd, "Game versions"): the
  /// release a.b.c of a build of 3 or 4 numbers, optionally after v or V, and the patch
  /// a.b.c-patch.d of one with a d; a c of 1000 or more is split into c/100 and the d c%100.
  public static IEnumerable<SemVersion> VersionsOf(string build) {
    Match match = BuildRegex().Match(build);
    if (!match.Success) {
      yield break;
    }

    int major = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
    int minor = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
    int patch = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
    int? number = match.Groups[4].Success
        ? int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture)
        : null;
    if (number is null && patch >= 1000) {
      number = patch % 100;
      patch /= 100;
    }

    SemVersion release = new(major, minor, patch);
    yield return release;
    if (number is int d) {
      yield return release.WithPrerelease("patch", d.ToString(CultureInfo.InvariantCulture));
    }
  }

  /// The build of the server that a build hint names, the variant of the dependency on the game
  /// (prot/lip-package.7.scd, "Dependency kinds"): linux, of minecraft#linux or bds#linux, for the
  /// Linux server; windows or "", of minecraft#windows, minecraft and their bds aliases, for the
  /// Windows server.
  private static GameBuild BuildOf(string buildHint) => buildHint switch {
    "linux" => GameBuild.Linux,
    "" or "windows" => GameBuild.Windows,
    _ => throw new ArgumentException(
        $"'{buildHint}' is not a build of the server: it is windows or linux.", nameof(buildHint)),
  };

  /// The URL of the zip of the build of a version, the first in the builds list that it names,
  /// or null when there is none.
  private async Task<string?> ArchiveUrl(
      GameBuild build, SemVersion version, CancellationToken cancellationToken) {
    string json = await _readBuilds(cancellationToken);
    string platform = build == GameBuild.Linux ? "linux-x64" : "win-x64";
    string? found = null;
    try {
      using JsonDocument document = JsonDocument.Parse(json);
      if (document.RootElement.ValueKind == JsonValueKind.Object
          && document.RootElement.TryGetProperty($"server/{platform}", out JsonElement builds)
          && builds.ValueKind == JsonValueKind.Array) {
        found = builds.EnumerateArray()
            .Where(b => b.ValueKind == JsonValueKind.String)
            .Select(b => b.GetString()!)
            .FirstOrDefault(b => VersionsOf(b).Contains(version));
      }
    }
    catch (JsonException ex) {
      throw new InvalidOperationException(
          $"The list of the builds of the server at {BuildsUrl} is not a JSON object.", ex);
    }

    string directory = build == GameBuild.Linux ? "bin-linux" : "bin-win";
    return found is null
        ? null
        : $"https://www.minecraft.net/bedrockdedicatedserver/{directory}/bedrock-server-"
            + $"{found.TrimStart('v', 'V')}.zip";
  }

  private static async Task<string> ReadBuilds(CancellationToken cancellationToken) {
    RunTrace.Write("download", $"Downloading the builds of the server from {BuildsUrl}");
    try {
      return await BuildsUrl.WithTimeout(TimeSpan.FromSeconds(30))
          .GetStringAsync(cancellationToken: cancellationToken);
    }
    catch (FlurlHttpException ex) {
      throw new InvalidOperationException(
          $"Could not download the list of the builds of the server from {BuildsUrl}.", ex);
    }
  }

  /// The game that the state file of the workspace records, if any.
  /// Where an entry of the zip goes in the workspace, or null when its path leaves it.
  private string? Target(string workspace, ZipArchiveEntry entry) {
    string name = entry.FullName.Replace('\\', '/');
    if (name.Length == 0 || name.StartsWith('/') || name.Contains(':')
        || name.Split('/').Any(s => s is "." or "..")) {
      return null;
    }

    return _fs.Path.Join(workspace, name);
  }

  private static void Report(IProgress<Progress>? progress, ProgressStage stage, bool done) =>
      progress?.Report(new Progress("game", stage, Package: null, ProgressUnit.Bytes, 0, 0, done));

  [GeneratedRegex(@"^[vV]?([0-9]+)\.([0-9]+)\.([0-9]+)(?:\.([0-9]+))?\z")]
  private static partial Regex BuildRegex();
}
