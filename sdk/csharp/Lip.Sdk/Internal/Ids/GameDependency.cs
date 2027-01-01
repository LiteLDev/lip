using Lip.Sdk.Internal.Mcmod;
using Lip.Sdk.Internal.Sources;

namespace Lip.Sdk.Internal.Ids;

/// The client game and the game dependency of a modpack (protocol/lip-package.7.scd, "The client
/// game" and "Resolution"), and the modpack files that name only modpacks with one
/// (protocol/lip-package.7.scd, "Local paths").
internal static class GameDependency {
  /// The source of the client of Minecraft, which a launcher sets up; lip names no package of
  /// it.
  public const string ClientGame = "github.com/LiteLDev/minecraft";

  /// The extension of the name of a modpack file.
  public const string ModpackExtension = ".mcmodpack";

  /// Whether a source is the client game, whatever its variant and its ref.
  public static bool IsClientGame(Ref source) =>
      source.Kind == RefKind.Spec
      && PackageNames.AreEqual(source.Target, ClientGame);

  /// Whether a source is a modpack file: a local path whose name ends with .mcmodpack.
  public static bool IsModpackFile(Ref source) =>
      source.Kind == RefKind.File
      && source.LocalPath.EndsWith(ModpackExtension, StringComparison.OrdinalIgnoreCase);

  /// Whether an entry is that of a modpack with its game dependency: a dependency on the server
  /// for an entry of the side server, and on the client game without a variant for one of the
  /// side client.
  public static bool IsModpackWithGame(PackageEntry entry) =>
      entry.Modpack && entry.Dependencies.Any(
          d => VirtualGame.Is(d.Source) && (entry.Side == McmodSide.Server || d.Source.Variant == ""));
}
