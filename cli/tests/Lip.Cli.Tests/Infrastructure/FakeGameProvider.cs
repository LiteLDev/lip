using System.IO.Abstractions;
using Lip.Sdk.Host;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Lock;
using Semver;

namespace Lip.Cli.Tests.Infrastructure;

/// A host that installs the game of the tests (Lip.Sdk.Host.IGameProvider) without the network:
/// installing a version writes bedrock_server.exe (or bedrock_server for the build hint linux)
/// and server.properties into the workspace; until it installs or uninstalls one, the game
/// installed in a workspace is the one its state file records.
public sealed class FakeGameProvider(IFileSystem fileSystem) : IGameProvider {
  private readonly Dictionary<string, SemVersion?> _installed = [];

  /// What the provider was asked: "install <version> <hint>" and "uninstall".
  public List<string> Calls { get; } = [];

  /// When set, InstallAsync throws it, installing nothing.
  public Exception? InstallFailure { get; init; }

  public SemVersion? Installed(string workspace) {
    lock (_installed) {
      if (_installed.TryGetValue(workspace, out SemVersion? version)) {
        return version;
      }
    }

    LockFile? lockFile = new LockStore(fileSystem).LoadSynchronously(workspace);
    return lockFile?.Packages.FirstOrDefault(p => VirtualGame.Is(p.Id)) is { } game
        && SemVersion.TryParse(game.Version, SemVersionStyles.Strict, out SemVersion? recorded)
            ? recorded
            : null;
  }

  public Task InstallAsync(
      string workspace, SemVersion version, string buildHint, IProgress<Lip.Sdk.Host.Progress>? progress,
      CancellationToken cancellationToken) {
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
      _installed[workspace] = version;
    }

    progress?.Report(new Lip.Sdk.Host.Progress(
        "game", ProgressStage.Place, VirtualGame.Id, ProgressUnit.Packages, 1, 1, Done: true));
    return Task.CompletedTask;
  }

  public Task UninstallAsync(
      string workspace, IProgress<Lip.Sdk.Host.Progress>? progress, CancellationToken cancellationToken) {
    lock (_installed) {
      Calls.Add("uninstall");
      _installed[workspace] = null;
    }

    return Task.CompletedTask;
  }
}
