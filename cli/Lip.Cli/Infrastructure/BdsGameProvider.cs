using System.IO.Abstractions;
using System.IO.Compression;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Lock;
using Semver;

namespace Lip.Cli.Infrastructure;

/// The game of the workspaces of lip, the Bedrock Dedicated Server, which lip installs for the
/// SDK (Lip.Sdk.Host.IGameProvider; prot/lip-package.7.scd, "The server"): the version that the
/// state file records as its game is the one installed; installing a version extracts the
/// archive of its build from minecraft.net, chosen from the builds list, into the workspace,
/// keeping server.properties, allowlist.json and permissions.json when they exist. The build
/// hint "linux" is the Linux server; "" and "windows", the Windows server. The SDK never asks
/// it to remove the game.
internal sealed class BdsGameProvider(IFileSystem fileSystem, IUserInteraction userInteraction)
    : IGameProvider {
  private static readonly string[] _preserve =
      ["server.properties", "allowlist.json", "permissions.json"];

  public SemVersion? Installed(string workspace) {
    LockFile? lockFile = new LockStore(fileSystem).LoadSynchronously(workspace);
    return lockFile?.Packages.FirstOrDefault(p => VirtualGame.Is(p.Id)) is { } game
        && SemVersion.TryParse(game.Version, SemVersionStyles.Strict, out SemVersion? version)
            ? version
            : null;
  }

  public async Task InstallAsync(
      string workspace,
      SemVersion version,
      string buildHint,
      IProgress<Lip.Sdk.Host.Progress>? progress,
      CancellationToken cancellationToken) {
    bool linux = buildHint == VirtualGame.LinuxBuild;
    BedrockServer server = BedrockServer.Parse(await BedrockServer.Download());
    string build = server.Build(linux ? GameBuild.Linux : GameBuild.Windows, version)
        ?? throw new InvalidOperationException(
            $"The builds list has no build of the server {version}"
            + (linux ? " for Linux." : " for Windows."));
    string url = $"https://www.minecraft.net/bedrockdedicatedserver/bin-{(linux ? "linux" : "win")}"
        + $"/bedrock-server-{build}.zip";
    byte[] archive = await new FileDownloader(userInteraction).Download(url, direct: true);
    cancellationToken.ThrowIfCancellationRequested();
    using ZipArchive zip = new(new MemoryStream(archive), ZipArchiveMode.Read);
    long total = zip.Entries.Sum(e => e.Length);
    long done = 0;
    foreach (ZipArchiveEntry entry in zip.Entries) {
      cancellationToken.ThrowIfCancellationRequested();
      string path = fileSystem.Path.GetFullPath(fileSystem.Path.Join(workspace, entry.FullName));
      if (!path.StartsWith(
          fileSystem.Path.TrimEndingDirectorySeparator(fileSystem.Path.GetFullPath(workspace))
              + fileSystem.Path.DirectorySeparatorChar,
          StringComparison.Ordinal)) {
        continue;
      }

      if (entry.FullName.EndsWith('/')) {
        fileSystem.Directory.CreateDirectory(path);
      } else if (!(_preserve.Contains(entry.FullName) && fileSystem.File.Exists(path))) {
        fileSystem.Directory.CreateDirectory(fileSystem.Path.GetDirectoryName(path)!);
        await using Stream input = entry.Open();
        await using Stream output = fileSystem.File.Create(path);
        await input.CopyToAsync(output, cancellationToken);
        if (linux && entry.FullName == "bedrock_server" && !OperatingSystem.IsWindows()) {
          fileSystem.File.SetUnixFileMode(path, (UnixFileMode)0b111_101_101);
        }
      }

      done += entry.Length;
      progress?.Report(new Lip.Sdk.Host.Progress(
          "game", ProgressStage.Extract, VirtualGame.Id, ProgressUnit.Bytes, done, total,
          Done: false));
    }

    progress?.Report(new Lip.Sdk.Host.Progress(
        "game", ProgressStage.Extract, VirtualGame.Id, ProgressUnit.Bytes, done, total,
        Done: true));
    RunTrace.Write("game", $"Installed the server {version} (build {build}) in {workspace}");
  }
}

/// What lip answers the SDK when an operation would install or change the game
/// (Lip.Sdk.Host.IConfirmer.ConfirmGameAsync): yes, as lip changes the game only as a setup
/// (prot/lip-setup.1.scd, "Setting up"), which asks the user to accept the license of the game
/// first. lip confirms hook commands itself (prot/lip-workspace.7.scd, "Confirming hook
/// commands"), so the SDK never asks this confirmer about them.
public sealed class SetupGameConfirmer : IConfirmer {
  public Task<bool> ConfirmHooksAsync(
      IReadOnlyList<HookConfirmation> packages, CancellationToken cancellationToken) =>
      throw new NotSupportedException("lip confirms hook commands itself.");

  public Task<bool> ConfirmGameAsync(
      SemVersion? current, SemVersion wanted, CancellationToken cancellationToken) {
    RunTrace.Write("game", $"The setup installs the game {wanted}"
        + (current is null ? "" : $", replacing {current}"));
    return Task.FromResult(true);
  }
}
