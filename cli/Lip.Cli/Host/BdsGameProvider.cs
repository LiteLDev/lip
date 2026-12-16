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
using Semver;

namespace Lip.Cli.Host;

/// The game of lip, the server of Minecraft (IGameProvider; prot/lip-package.7.scd, "The server"):
/// its builds come from the builds list, https://levimc.org/api/v5/mc/bds/versions/index.json,
/// and each build from its zip on www.minecraft.net. Installing it asks the user to accept the
/// license of the game unless AcceptEula (prot/lip-setup.1.scd, "The license"), and prepares the
/// system for the Windows server (prot/lip-workspace.7.scd, "System dependencies"). It never reads
/// the repositories github.com/LiteLDev/minecraft or github.com/LiteLDev/bds.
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

  /// The user accepts the license of the game (--accept-eula).
  public bool AcceptEula { get; init; }

  /// The user accepts the license of Rosetta 2 (--accept-rosetta-license).
  public bool AcceptRosettaLicense { get; init; }

  public SemVersion? Installed(string workspace) =>
      Game(workspace) is { } game
          && SemVersion.TryParse(game.Version, SemVersionStyles.Strict, out SemVersion? version)
          ? version
          : null;

  public async Task InstallAsync(
      string workspace,
      SemVersion version,
      string buildHint,
      IProgress<Progress>? progress,
      CancellationToken cancellationToken) {
    GameBuild build = BuildOf(buildHint);
    string archive = await ArchiveUrl(build, version, cancellationToken)
        ?? throw new InvalidOperationException(
            $"The builds list ({BuildsUrl}) has no {GameSetup.Name(build)} build of the game"
            + $" {version}.");
    await AcceptLicense();
    if (build == GameBuild.Windows && _systemPreparer is not null) {
      await _systemPreparer.Prepare("win-x64", workspace, AcceptRosettaLicense, cancellationToken);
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

  public async Task UninstallAsync(
      string workspace, IProgress<Progress>? progress, CancellationToken cancellationToken) {
    if (Game(workspace) is not { } game
        || !SemVersion.TryParse(game.Version, SemVersionStyles.Strict, out SemVersion? version)) {
      return;
    }

    GameBuild build = GameSetup.BuildOf(game);
    string archive = await ArchiveUrl(build, version, cancellationToken)
        ?? throw new InvalidOperationException(
            $"The builds list ({BuildsUrl}) has no {GameSetup.Name(build)} build of the game"
            + $" {version}, so lip cannot tell which files are those of the game.");
    Report(progress, ProgressStage.Download, done: false);
    byte[] zip = await _downloader.Download(archive);
    cancellationToken.ThrowIfCancellationRequested();
    Report(progress, ProgressStage.Remove, done: false);
    using ZipArchive entries = new(new MemoryStream(zip), ZipArchiveMode.Read);
    List<string> directories = [];
    foreach (ZipArchiveEntry entry in entries.Entries) {
      if (Target(workspace, entry) is not string target
          || _preserve.Contains(entry.FullName, StringComparer.Ordinal)) {
        continue;
      }

      if (entry.FullName.EndsWith('/')) {
        directories.Add(target);
      } else if (_fs.File.Exists(target)) {
        _fs.File.Delete(target);
      }
    }

    // The deepest first, so that a directory is empty when its children are deleted.
    foreach (string directory in directories.OrderByDescending(d => d.Length)) {
      if (_fs.Directory.Exists(directory) && !_fs.Directory.EnumerateFileSystemEntries(directory).Any()) {
        _fs.Directory.Delete(directory);
      }
    }

    RunTrace.Write("game", $"Uninstalled the server {version} from {workspace}");
    Report(progress, ProgressStage.Remove, done: true);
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

  /// The build hint of the game (prot/lip-package.7.scd, "Dependency kinds"): linux for the
  /// Linux server, windows or "" for the Windows server.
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

  /// Asks the user to accept the license of the game, unless AcceptEula (prot/lip-setup.1.scd,
  /// "The license").
  private async Task AcceptLicense() {
    if (AcceptEula) {
      return;
    }

    await _ui.PrintInfo(
        "The Minecraft server is available under the Minecraft End User License Agreement"
        + $" ({GameSetup.EulaUrl}) and the Microsoft Privacy Policy"
        + $" ({GameSetup.PrivacyPolicyUrl}). Read them before you go on.");
    string answer;
    try {
      answer = await _ui.Ask("yes to accept the Minecraft EULA and the Privacy Policy");
    }
    catch (CannotAskException ex) {
      throw new InvalidOperationException(
          "Installing the Minecraft server needs you to accept the Minecraft EULA and the"
          + " Privacy Policy named above, but lip cannot ask you here. If you accept them, run"
          + " the command again with --accept-eula.",
          ex);
    }

    if (!GameSetup.IsYes(answer)) {
      throw new InvalidOperationException(
          "You did not accept the Minecraft EULA, so lip did not change the workspace.");
    }
  }

  /// The game that the state file of the workspace records, if any.
  private LockedPackage? Game(string workspace) =>
      GameSetup.Game(new LockStore(_fs).Load(workspace).GetAwaiter().GetResult());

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
