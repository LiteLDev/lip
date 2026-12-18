using System.IO.Abstractions;
using Lip.Cli.Host;
using Lip.Sdk.Host;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Versions;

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

    if (!fileSystem.File.Exists(fileSystem.Path.Join(workspace, PackageFile.StateFileName))) {
      return Task.FromResult<GameVersion?>(null);
    }

    using (Lip.Sdk.Infrastructure.SdkTestHooks.Use(fileSystem))
    using (Lip.Cli.Internal.CliFileSystem.Use(fileSystem)) {
      StateFile? state = PackageFile.ReadState(workspace);
      if (state?.Game is { } record && Versions.ParseGame(record.Build) is { } parsed) {
        return Task.FromResult<GameVersion?>(parsed with { BuildHint = record.BuildHint });
      }
    }

    return Task.FromResult<GameVersion?>(null);
  }

  public Task InstallAsync(
      string workspace,
      GameVersion version,
      string build,
      IReporter progress,
      CancellationToken cancellationToken) {
    if (InstallFailure is { } failure) {
      throw failure;
    }

    string server = build == GameSetup.LinuxBuild ? "bedrock_server" : "bedrock_server.exe";
    fileSystem.Directory.CreateDirectory(workspace);
    fileSystem.File.WriteAllText(fileSystem.Path.Join(workspace, server), "server");
    string properties = fileSystem.Path.Join(workspace, "server.properties");
    if (!fileSystem.File.Exists(properties)) {
      fileSystem.File.WriteAllText(properties, "server-name=Dedicated Server");
    }

    string label = version.Patch ?? version.Release;
    lock (_installed) {
      Calls.Add($"install {label} {build}".TrimEnd());
      _installed[workspace] = version;
    }

    progress.Progress(new Lip.Sdk.Host.Progress(
        "game", ProgressStage.Place, GameSetup.MinecraftId, ProgressUnit.Packages, 1, 1, Done: true));
    return Task.CompletedTask;
  }
}
