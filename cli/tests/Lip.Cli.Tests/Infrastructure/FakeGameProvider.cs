using System.IO.Abstractions;
using Lip.Sdk.Host;
using Lip.Sdk.Mcmod;
using Lip.Sdk.PackageFile;
using Semver;

using GameVersion = Lip.Sdk.Versions.GameVersion;

namespace Lip.Cli.Tests.Infrastructure;

/// A host that installs the game of the tests (Lip.Sdk.Host.IGameProvider) without the network:
/// installing a version writes bedrock_server.exe (or bedrock_server for the build hint linux)
/// and server.properties into the workspace; until it installs one, the game installed in a
/// workspace is the one its state file records.
public sealed class FakeGameProvider(IFileSystem fileSystem) : IGameProvider {
  private readonly Dictionary<string, GameVersion?> _installed = [];

  /// What the provider was asked: "install <version> <hint>", the version being the patch of the
  /// build asked for, or its release.
  public List<string> Calls { get; } = [];

  /// When set, InstallAsync throws it, installing nothing.
  public Exception? InstallFailure { get; init; }

  public Task<GameVersion?> InstalledAsync(string workspace, CancellationToken cancellationToken) {
    lock (_installed) {
      if (_installed.TryGetValue(workspace, out GameVersion? version)) {
        return Task.FromResult(version);
      }
    }

    LockFile? lockFile = new LockStore(fileSystem).LoadSynchronously(workspace);
    return Task.FromResult(lockFile?.Packages.FirstOrDefault(p => VirtualGame.Is(p.Id)) is { } game
        ? lockFile.Game is { } record && VirtualGame.Describe(record.Build, record.BuildHint)
            is { } recorded
            ? recorded
            : SemVersion.TryParse(game.Version, SemVersionStyles.Strict, out SemVersion? release)
                ? VirtualGame.Describe(VirtualGame.BuildOf(release), "")
                : null
        : null);
  }

  public Task InstallAsync(
      string workspace, GameVersion game, string buildHint, IProgress<Lip.Sdk.Host.Progress>? progress,
      CancellationToken cancellationToken) {
    SemVersion version = VirtualGame.VersionOf(game)!;
    if (InstallFailure is { } failure) {
      throw failure;
    }

    string server = buildHint == VirtualGame.LinuxBuild ? "bedrock_server" : "bedrock_server.exe";
    fileSystem.Directory.CreateDirectory(workspace);
    fileSystem.File.WriteAllText(fileSystem.Path.Join(workspace, server), "server");
    string properties = fileSystem.Path.Join(workspace, "server.properties");
    if (!fileSystem.File.Exists(properties)) {
      fileSystem.File.WriteAllText(properties, "server-name=Dedicated Server");
    }

    lock (_installed) {
      Calls.Add($"install {version} {buildHint}".TrimEnd());
      _installed[workspace] = game;
    }

    progress?.Report(new Lip.Sdk.Host.Progress(
        "game", ProgressStage.Place, VirtualGame.Id, ProgressUnit.Packages, 1, 1, Done: true));
    return Task.CompletedTask;
  }
}
