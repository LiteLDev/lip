using System.ComponentModel;
using System.Diagnostics;
using System.IO.Abstractions;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using Flurl;
using Lip.Cli.Host;
using Lip.Sdk.Versions;
using Semver;

namespace Lip.Cli.Infrastructure;

/// How lip was installed (protocol/lip-self-update.1.scd, "Terms"): from a portable archive or any
/// other way; or by the Windows Installer package, for every user (installation scope "machine")
/// or for the user that installed it ("user").
public enum InstallationKind {
  Portable,
  Msi,
  MsiForUser,
}

/// A release of lip: a version tag of its repository (protocol/lip-self-update.1.scd, "Terms").
public sealed record LipRelease(SemVersion Version);

/// Why lip self-update failed, other than the network or the file system.
public sealed class SelfUpdateException(string message, Exception? innerException = null)
    : Exception(message, innerException);

/// What lip self-update did.
public enum SelfUpdateOutcome {
  /// lip is up to date; nothing changed.
  UpToDate,

  /// --check found a newer release; nothing changed.
  Available,

  /// The installer of the newer release was started.
  InstallerStarted,

  /// The files of the installation directory were replaced.
  Replaced,
}

public sealed record SelfUpdateResult(SelfUpdateOutcome Outcome, SemVersion? Latest);

/// Starts an installer without waiting for it: elevated, as administrator, or as the user that
/// runs lip.
public interface IInstallerStarter {
  /// Throws when the program does not start, or the user declines the elevation.
  void Start(string fileName, IReadOnlyList<string> arguments, bool elevated);
}

/// Starts a program through the shell, elevated with the verb "runas", which asks the user for
/// consent.
public sealed class ShellInstallerStarter : IInstallerStarter {
  // ERROR_CANCELLED: the user declined the elevation.
  private const int _errorCancelled = 1223;

  public void Start(string fileName, IReadOnlyList<string> arguments, bool elevated) {
    ProcessStartInfo info = new(fileName) {
      UseShellExecute = true,
      Verb = elevated ? "runas" : "",
    };
    foreach (string argument in arguments) {
      info.ArgumentList.Add(argument);
    }

    try {
      using Process? process = Process.Start(info);
    }
    catch (Win32Exception ex) when (ex.NativeErrorCode == _errorCancelled) {
      throw new SelfUpdateException(
          $"The installer {fileName} was not started: running it as administrator was declined."
          + " Run 'lip self-update' again and allow it to make changes.", ex);
    }
    catch (Win32Exception ex) {
      throw new SelfUpdateException($"Could not start the installer {fileName}.", ex);
    }
  }
}

/// Where and how lip runs, as lip self-update needs to know.
/// InstallDirectory: the installation directory (protocol/lip-self-update.1.scd, "Terms").
/// Platform: the platform of lip, or null on a system that has none.
/// LinuxArchives: whether the portable archives are .tar.xz rather than .zip.
public sealed record SelfUpdateHost(
    string InstallDirectory,
    string CacheDirectory,
    string? Platform,
    bool IsWindows,
    bool LinuxArchives) {
  /// The host lip runs on.
  public static SelfUpdateHost Current => new(
      AppContext.BaseDirectory,
      LipDirectories.Cache,
      CurrentPlatform(),
      OperatingSystem.IsWindows(),
      OperatingSystem.IsLinux());

  /// The platform of lip: the operating system and the architecture of the process.
  private static string? CurrentPlatform() {
    string? os = OperatingSystem.IsWindows() ? "win"
        : OperatingSystem.IsLinux() ? "linux"
        : OperatingSystem.IsMacOS() ? "osx"
        : null;
    string? architecture = RuntimeInformation.ProcessArchitecture switch {
      Architecture.X64 => "x64",
      Architecture.Arm64 => "arm64",
      _ => null,
    };
    return os is null || architecture is null ? null : $"{os}-{architecture}";
  }
}

/// lip self-update (protocol/lip-self-update.1.scd): finds the latest release of lip on GitHub and
/// installs it, by the installer that installed lip, or by replacing the files of a portable
/// installation directory.
public sealed class SelfUpdater {
  /// The repository of lip, whose version tags are its releases (protocol/lip-self-update.1.scd,
  /// "Terms").
  public static readonly Url DefaultRepository = "https://github.com/LiteLDev/lip";

  /// The ref prefix of the version tags of the repository.
  public const string VersionTagRefPrefix = "refs/tags/v";

  public const string InstallFileName = "install.json";

  private const string _stagingDirectoryName = "self-update";

  private const string _oldSuffix = ".old";

  private readonly IFileSystem _fileSystem;
  private readonly IFileDownloader _downloader;
  private readonly Func<IReadOnlyList<string>, CancellationToken, Task<IReadOnlyDictionary<string, string>>> _listRefs;
  private readonly IInstallerStarter _installerStarter;
  private readonly SelfUpdateHost _host;
  private readonly Url _repository;
  private readonly Func<string, string, Task> _extractTarXz;

  public SelfUpdater(
      IFileSystem fileSystem,
      IFileDownloader downloader,
      Func<IReadOnlyList<string>, CancellationToken, Task<IReadOnlyDictionary<string, string>>> listRefs,
      IInstallerStarter installerStarter,
      SelfUpdateHost host,
      Url? repository = null,
      Func<string, string, Task>? extractTarXz = null) {
    _fileSystem = fileSystem;
    _downloader = downloader;
    _listRefs = listRefs;
    _installerStarter = installerStarter;
    _host = host;
    _repository = repository ?? DefaultRepository;
    _extractTarXz = extractTarXz ?? ExtractTarXz;
  }

  /// Checks for, or with checkOnly false installs, the latest release newer than running.
  public async Task<SelfUpdateResult> Run(SemVersion running, bool checkOnly) {
    if (_host.Platform is null) {
      throw new SelfUpdateException(
          $"lip self-update does not support this system ({RuntimeInformation.OSDescription},"
          + $" {RuntimeInformation.ProcessArchitecture}): lip is released only for Windows,"
          + " Linux and macOS on x64 and ARM64.");
    }

    Url gitUrl = Url.Parse(_repository.ToString().TrimEnd('/') + ".git");
    RunTrace.Write("self-update", $"reading the releases of lip, the version tags of {gitUrl}");
    IReadOnlyDictionary<string, string> refs = await _listRefs([VersionTagRefPrefix], CancellationToken.None);
    LipRelease? latest = FindLatest(ParseReleases(refs.Keys), running);
    if (latest is null || SemVersion.ComparePrecedence(latest.Version, running) <= 0) {
      return new(SelfUpdateOutcome.UpToDate, latest?.Version);
    }

    if (checkOnly) {
      return new(SelfUpdateOutcome.Available, latest.Version);
    }

    InstallationKind kind = ReadKind(_fileSystem, _host.InstallDirectory);
    RunTrace.Write("self-update", $"updating a {kind} installation to {latest.Version}");
    if (kind != InstallationKind.Portable && !_host.IsWindows) {
      throw new SelfUpdateException(
          $"{InstallFileName} in {_host.InstallDirectory} says that a Windows installer installed"
          + " lip, but lip does not run on Windows. Delete that file to update the files of lip"
          + " in place.");
    }

    string assetName = GetAssetName(kind, latest.Version, _host.Platform, _host.LinuxArchives);
    Url assetUrl = AssetUrl(latest.Version, assetName);

    string staging = _fileSystem.Path.Join(_host.CacheDirectory, _stagingDirectoryName);
    ResetStaging(staging);

    // Through github_proxy, then directly when the proxy fails, as the downloader does.
    string assetPath = _fileSystem.Path.Join(staging, assetName);
    string temporary = assetPath + ".tmp";
    await _downloader.DownloadFile(assetUrl, _fileSystem.FileInfo.New(temporary));
    _fileSystem.File.Move(temporary, assetPath, overwrite: true);

    switch (kind) {
      case InstallationKind.Msi or InstallationKind.MsiForUser:
        _installerStarter.Start(
            "msiexec.exe", ["/i", assetPath, "/qn", "/norestart"],
            elevated: kind == InstallationKind.Msi);
        return new(SelfUpdateOutcome.InstallerStarted, latest.Version);
      default:
        string extracted = _fileSystem.Path.Join(
            staging, $"lip-{latest.Version}-{_host.Platform}");
        await Extract(assetPath, extracted);
        ReplaceFiles(extracted, _host.InstallDirectory, _host.IsWindows);
        TryDeleteDirectory(staging);
        return new(SelfUpdateOutcome.Replaced, latest.Version);
    }
  }

  /// The releases among the ref names of the repository: its version tags; the other refs are
  /// ignored.
  public static IReadOnlyList<LipRelease> ParseReleases(IEnumerable<string> refNames) =>
      [.. refNames
          .Where(name => name.StartsWith(VersionTagRefPrefix, StringComparison.Ordinal))
          .Select(name => name[VersionTagRefPrefix.Length..])
          .Where(tag => Versions.Parse(tag) is not null)
          .Select(tag => new LipRelease(SemVersion.Parse(tag, SemVersionStyles.Strict)))];

  /// The URL of the asset of the release of version.
  public Url AssetUrl(SemVersion version, string name) =>
      Url.Parse($"{_repository.ToString().TrimEnd('/')}/releases/download/v{version}/{name}");

  /// The latest release (protocol/lip-self-update.1.scd, "Terms"): the release of the highest
  /// precedence, skipping pre-release versions unless the running version is one.
  public static LipRelease? FindLatest(IEnumerable<LipRelease> releases, SemVersion running) {
    LipRelease? latest = null;
    foreach (LipRelease release in releases) {
      if (release.Version.IsPrerelease && !running.IsPrerelease) {
        continue;
      }
      if (latest is null || SemVersion.ComparePrecedence(release.Version, latest.Version) > 0) {
        latest = release;
      }
    }
    return latest;
  }

  /// The installation kind, from install.json in the installation directory: portable without
  /// it; the Windows Installer package when it is a JSON object whose member kind is "msi", for
  /// every user unless its member scope is "user"; a failure otherwise, and when scope is there
  /// and neither "user" nor "machine".
  public static InstallationKind ReadKind(IFileSystem fileSystem, string installDirectory) {
    string path = fileSystem.Path.Join(installDirectory, InstallFileName);
    if (!fileSystem.File.Exists(path)) {
      return InstallationKind.Portable;
    }

    string invalid = $"{path} is not valid: it must be {{\"kind\": \"msi\", \"scope\": \"user\"}}"
        + " or {\"kind\": \"msi\", \"scope\": \"machine\"}. Reinstall lip with its Windows"
        + " installer, or delete that file if lip was not installed by one.";
    try {
      using JsonDocument document = JsonDocument.Parse(fileSystem.File.ReadAllBytes(path));
      JsonElement root = document.RootElement;
      if (root.ValueKind == JsonValueKind.Object
          && root.TryGetProperty("kind", out JsonElement kind)
          && kind.ValueKind == JsonValueKind.String
          && kind.GetString() == "msi") {
        if (!root.TryGetProperty("scope", out JsonElement scope)) {
          return InstallationKind.Msi;
        }

        if (scope.ValueKind == JsonValueKind.String) {
          switch (scope.GetString()) {
            case "machine":
              return InstallationKind.Msi;
            case "user":
              return InstallationKind.MsiForUser;
          }
        }
      }
    }
    catch (JsonException ex) {
      throw new SelfUpdateException(invalid, ex);
    }
    throw new SelfUpdateException(invalid);
  }

  /// The name of the asset that updates an installation of the kind.
  public static string GetAssetName(
      InstallationKind kind, SemVersion version, string platform, bool linuxArchives) =>
      kind switch {
        InstallationKind.Msi or InstallationKind.MsiForUser => $"lip-{version}-{platform}.msi",
        _ => $"lip-{version}-{platform}{(linuxArchives ? ".tar.xz" : ".zip")}",
      };

  /// Deletes what an earlier lip self-update left in the staging directory, as far as it can (an
  /// installer that still runs cannot be deleted), and creates the directory.
  private void ResetStaging(string staging) {
    if (_fileSystem.Directory.Exists(staging)) {
      foreach (string file in _fileSystem.Directory.EnumerateFiles(
          staging, "*", SearchOption.AllDirectories)) {
        TryDeleteFile(file);
      }
      foreach (string directory in _fileSystem.Directory
          .EnumerateDirectories(staging, "*", SearchOption.AllDirectories)
          .OrderByDescending(d => d.Length)) {
        TryDeleteDirectory(directory);
      }
    }
    _fileSystem.Directory.CreateDirectory(staging);
  }

  private async Task Extract(string archive, string destination) {
    if (_fileSystem.Directory.Exists(destination)) {
      _fileSystem.Directory.Delete(destination, recursive: true);
    }
    _fileSystem.Directory.CreateDirectory(destination);

    if (archive.EndsWith(".tar.xz", StringComparison.Ordinal)) {
      await _extractTarXz(archive, destination);
      return;
    }

    string root = _fileSystem.Path.GetFullPath(destination);
    using Stream stream = _fileSystem.File.OpenRead(archive);
    using ZipArchive zip = new(stream, ZipArchiveMode.Read);
    foreach (ZipArchiveEntry entry in zip.Entries) {
      if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\')) {
        continue;
      }
      string target = _fileSystem.Path.GetFullPath(_fileSystem.Path.Join(root, entry.FullName));
      string rootWithSeparator = root.EndsWith(_fileSystem.Path.DirectorySeparatorChar)
          ? root : root + _fileSystem.Path.DirectorySeparatorChar;
      if (!target.StartsWith(rootWithSeparator,
          StringComparison.Ordinal)) {
        throw new SelfUpdateException(
            $"The archive {archive} holds a file outside its root ({entry.FullName}).");
      }
      _fileSystem.Directory.CreateDirectory(_fileSystem.Path.GetDirectoryName(target)!);
      using (Stream source = entry.Open())
      using (Stream file = _fileSystem.File.Create(target)) {
        await source.CopyToAsync(file);
      }

      // The permissions the archive records, such as the execute bit of lip on macOS, which a
      // ZIP written on Unix keeps in the high 16 bits of the external attributes.
      int mode = (entry.ExternalAttributes >> 16) & 0x1FF;
      if (!OperatingSystem.IsWindows() && !_host.IsWindows && mode != 0) {
        _fileSystem.File.SetUnixFileMode(target, (UnixFileMode)mode);
      }
    }
  }

  /// Extracts a .tar.xz archive with tar, which the systems that have one read xz with.
  private static async Task ExtractTarXz(string archive, string destination) {
    ProcessStartInfo info = new("tar") { UseShellExecute = false, RedirectStandardError = true };
    foreach (string argument in new[] { "-xJf", archive, "-C", destination }) {
      info.ArgumentList.Add(argument);
    }

    Process process;
    try {
      process = Process.Start(info)
          ?? throw new SelfUpdateException("Could not start tar to extract the update.");
    }
    catch (Win32Exception ex) {
      throw new SelfUpdateException(
          "Could not start tar to extract the update. Install tar and xz, then try again.", ex);
    }

    using (process) {
      string error = await process.StandardError.ReadToEndAsync();
      await process.WaitForExitAsync();
      if (process.ExitCode != 0) {
        throw new SelfUpdateException(
            $"tar could not extract {archive} (exit code {process.ExitCode}): {error.Trim()}."
            + " Check that xz is installed, then try again.");
      }
    }
  }

  /// Replaces the files of the installation directory with the files of the extracted archive:
  /// each existing file is renamed to "&lt;name&gt;.old" first, which Windows allows for a
  /// running executable, then the new file is written atomically in its place. On failure, the
  /// renamed files are restored. A .old file that cannot be deleted, the running executable on
  /// Windows, is deleted when lip next starts (DeleteOldExecutable).
  public void ReplaceFiles(string extracted, string installDirectory, bool isWindows) {
    List<(string Target, string Old, bool HadOld, bool Placed)> done = [];
    try {
      foreach (string source in _fileSystem.Directory.EnumerateFiles(
          extracted, "*", SearchOption.AllDirectories)) {
        string relative = _fileSystem.Path.GetRelativePath(extracted, source);
        string target = _fileSystem.Path.Join(installDirectory, relative);
        string old = target + _oldSuffix;
        _fileSystem.Directory.CreateDirectory(_fileSystem.Path.GetDirectoryName(target)!);

        bool hadOld = _fileSystem.File.Exists(target);
        if (hadOld) {
          _fileSystem.File.Move(target, old, overwrite: true);
        }
        done.Add((target, old, hadOld, false));

        string temporary = target + ".tmp";
        _fileSystem.File.Copy(source, temporary, overwrite: true);
        _fileSystem.File.Move(temporary, target);
        done[^1] = (target, old, hadOld, true);
      }
    }
    catch (Exception ex) when (FileSystemHelpers.IsFileError(ex)) {
      for (int i = done.Count - 1; i >= 0; i--) {
        (string target, string old, bool hadOld, bool placed) = done[i];
        try {
          // Deleting a file that does not exist does nothing.
          _fileSystem.File.Delete(target + ".tmp");
          if (placed) {
            _fileSystem.File.Delete(target);
          }
          if (hadOld) {
            _fileSystem.File.Move(old, target, overwrite: true);
          }
        }
        catch (Exception restoreException) when (FileSystemHelpers.IsFileError(restoreException)) {
          RunTrace.Write("self-update", $"could not restore {target}: {restoreException.Message}");
        }
      }
      throw FileSystemHelpers.WrapFileError(
          $"Could not replace the files of lip in {installDirectory}; they were restored."
          + (ex is not UnauthorizedAccessException
              ? " Close the other programs that use them, such as another lip, and try again."
              : isWindows
                  ? " If lip is installed below Program Files, run 'lip self-update' as"
                    + " administrator."
                  : " Check that you may write to that directory."),
          ex);
    }

    foreach ((_, string old, bool hadOld, _) in done) {
      if (hadOld) {
        TryDeleteFile(old);
      }
    }
  }

  /// Deletes "&lt;executable&gt;.old", which a portable update on Windows could not delete while
  /// it ran, ignoring a failure: it may still be in use by another lip (protocol/
  /// lip-self-update.md, "Starting").
  public static void DeleteOldExecutable(IFileSystem fileSystem, string? executablePath) {
    if (string.IsNullOrEmpty(executablePath)) {
      return;
    }
    try {
      fileSystem.File.Delete(executablePath + _oldSuffix);
    }
    catch (Exception ex) when (FileSystemHelpers.IsFileError(ex)) {
      // In use, or the directory cannot be written to.
    }
  }

  private void TryDeleteFile(string path) {
    try {
      _fileSystem.File.Delete(path);
    }
    catch (Exception ex) when (FileSystemHelpers.IsFileError(ex)) {
      RunTrace.Write("self-update", $"could not delete {path}: {ex.Message}");
    }
  }

  private void TryDeleteDirectory(string path) {
    try {
      _fileSystem.Directory.Delete(path, recursive: true);
    }
    catch (Exception ex) when (FileSystemHelpers.IsFileError(ex)) {
      RunTrace.Write("self-update", $"could not delete {path}: {ex.Message}");
    }
  }
}
