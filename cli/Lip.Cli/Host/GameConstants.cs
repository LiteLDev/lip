using Lip.Sdk;
using Lip.Sdk.Ids;
using Lip.Sdk.PackageFile;

namespace Lip.Cli.Host;

/// The build of the Minecraft Bedrock server (protocol/lip-setup.1.scd, "Terms").
public enum GameBuild {
  Windows,
  Linux,
}

/// Thrown when a hook command fails to start or exits non-zero.
public sealed class CommandFailedException(string message, Exception? inner = null)
    : LipException(ErrorCodes.PkgHookFailed, message, inner);

/// Host-level constants and helpers for Minecraft Bedrock Server setup and licensing.
public static class GameSetup {
  public const string ServerPlatform = "win-x64";

  public const string MinecraftId = "github.com/LiteLDev/minecraft";

  public const string BdsId = "github.com/LiteLDev/bds";

  public const string LoaderRepository = "github.com/LiteLDev/LeviLamina";

  public const string EulaUrl = "https://www.minecraft.net/eula";

  public const string PrivacyPolicyUrl = "https://go.microsoft.com/fwlink/?LinkId=521839";

  public const string LinuxBuild = "linux";

  public const string EulaDryRunMessage =
      "Dry run: would ask you to accept the Minecraft EULA";

  public static string Name(GameBuild build) => build == GameBuild.Linux ? "linux" : "windows";

  public static bool IsGameId(string id) {
    string key = Ids.PackageKey(id.Split('#')[0]);
    return key == Ids.PackageKey(MinecraftId) || key == Ids.PackageKey(BdsId);
  }

  public static bool IsLoaderRepository(string id) =>
      Ids.PackageKey(id.Split('#')[0]) == Ids.PackageKey(LoaderRepository);

  public static bool IsYes(string? answer) =>
      answer?.Trim().ToLowerInvariant() is "y" or "yes";

  public static string Abbreviate(string idOrIdentity) {
    const string prefix = "github.com/LiteLDev/";
    if (idOrIdentity.Length > prefix.Length
        && idOrIdentity.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
        && !idOrIdentity.AsSpan(prefix.Length).Contains('/')) {
      return idOrIdentity[prefix.Length..];
    }

    return Ids.DisplayId(idOrIdentity);
  }

  public static StatePackage? Loader(StateFile? state) =>
      state?.Packages.FirstOrDefault(p => IsLoaderRepository(p.Manifest.Id));

  public static GameBuild BuildOf(StateGame game) =>
      string.Equals(game.BuildHint, "linux", StringComparison.OrdinalIgnoreCase)
          ? GameBuild.Linux
          : GameBuild.Windows;
}
