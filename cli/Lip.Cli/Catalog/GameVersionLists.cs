using System.Text.Json;
using Lip.Cli.Internal;

namespace Lip.Cli.Modules.Catalog;

/// A version of the game of a side and a platform: the build as its file of levimc.org writes
/// it, and whether it is a preview.
internal sealed record GameVersionEntry(string Version, bool Preview);

/// A game version (a release or a patch) with the build that has it.
internal sealed record GameVersionBuild(string Version, string Build);

/// The lists of versions of the game on levimc.org (protocol/lip-package.7.scd, "Game versions";
/// protocol/lip-catalog.7.scd, "Versions of the client"): the builds of the server from mc/bds, and
/// the versions of the client from mc/gdk (win-x64) and mc/android (android-arm64,
/// android-arm, android-x64 and android-x86). ModCatalogClient.GetGameVersionsAsync reads them.
internal static class GameVersionLists {
  /// The directory of the lists.
  public const string BaseUrl = "https://levimc.org/api/v5/mc/";

  /// The builds of the server, by "server/&lt;platform&gt;".
  public const string BdsUrl = BaseUrl + "bds/versions/index.json";

  /// The versions of the client for win-x64.
  public const string GdkUrl = BaseUrl + "gdk/versions/index.json";

  /// The versions of the client for Android, by ABI.
  public const string AndroidUrl = BaseUrl + "android/versions/index.json";

  private static readonly Dictionary<string, string> _androidAbis =
      new(StringComparer.OrdinalIgnoreCase) {
        ["android-arm64"] = "arm64-v8a",
        ["android-arm"] = "armeabi-v7a",
        ["android-x64"] = "x86_64",
        ["android-x86"] = "x86",
      };

  /// The URL of the list of a side ("server" or "client") and a platform, compared ASCII
  /// case-insensitively; null for a pair that has no list.
  public static string? UrlOf(string side, string platform) => side switch {
    "server" when platform.Equals("win-x64", StringComparison.OrdinalIgnoreCase)
        || platform.Equals("linux-x64", StringComparison.OrdinalIgnoreCase) => BdsUrl,
    "client" when platform.Equals("win-x64", StringComparison.OrdinalIgnoreCase) => GdkUrl,
    "client" when _androidAbis.ContainsKey(platform) => AndroidUrl,
    _ => null,
  };

  /// The versions of the game of a side and a platform read from its list, json: in the order
  /// of the list, leaving out what is not a build of the game (GameVersions.IsGame) and builds
  /// equal to one before them (GameVersions.GamesEqual).
  /// - server: the strings of "server/&lt;platform&gt;" that are four decimal numbers, none a
  ///   preview;
  /// - client win-x64: "release", then "preview" (previews), of objects whose "version" is a
  ///   string;
  /// - client Android: the member of the ABI of the platform, of objects whose "version" is a
  ///   string, a preview when "beta" is exactly true.
  ///
  /// A document that is not a JSON object, or a pair without a list, has none.
  public static IReadOnlyList<GameVersionEntry> Parse(string side, string platform, string json) {
    List<GameVersionEntry> result = [];
    string? url = UrlOf(side, platform);
    JsonDocument document;
    try {
      document = JsonDocument.Parse(json);
    }
    catch (JsonException) {
      return result;
    }

    using (document) {
      JsonElement root = document.RootElement;
      if (url is null || root.ValueKind != JsonValueKind.Object) {
        return result;
      }

      if (url == BdsUrl) {
        foreach (JsonElement build in Array(root, $"server/{platform.ToLowerInvariant()}")) {
          // A build of the server is four decimal numbers (protocol/lip-package.7.scd, "The
          // server").
          if (build.ValueKind == JsonValueKind.String && IsServerBuild(build.GetString()!)) {
            Add(result, build.GetString()!, false);
          }
        }
      } else if (url == GdkUrl) {
        ReadEntries(result, Array(root, "release"), _ => false);
        ReadEntries(result, Array(root, "preview"), _ => true);
      } else {
        ReadEntries(
            result, Array(root, _androidAbis[platform]),
            entry => entry.TryGetProperty("beta", out JsonElement beta)
                && beta.ValueKind == JsonValueKind.True);
      }
    }

    return result;
  }

  /// The versions of the game a launcher can set up for an instance (protocol/lip-catalog.7.scd,
  /// "Setting up an instance"): those that are not previews, in their order.
  public static IReadOnlyList<string> SetupGames(IEnumerable<GameVersionEntry> versions) =>
      [.. versions.Where(v => !v.Preview).Select(v => v.Version)];

  /// Whether a game of the loader list can be set up: it equals one of versions that is not a
  /// preview (SetupGames). It is the available of InstallPlanner.SetupTarget.
  public static Func<string, bool> CanSetUp(IEnumerable<GameVersionEntry> versions) {
    IReadOnlyList<string> games = SetupGames(versions);
    return game => games.Any(g => CliGameVersions.GamesEqual(g, game.Trim()));
  }

  /// The game versions of builds (protocol/lip-package.7.scd, "Game versions"): the release and
  /// the patch of each, each once, from the highest SemVer precedence to the lowest, each with
  /// the first of the builds that has it.
  public static IReadOnlyList<GameVersionBuild> GameVersionsOf(IEnumerable<GameVersionEntry> builds) {
    ArgumentNullException.ThrowIfNull(builds);
    Dictionary<string, string> first = new(StringComparer.Ordinal);
    foreach (GameVersionEntry entry in builds) {
      if (CliGameVersions.ParseGame(entry.Version) is not { } names) {
        continue;
      }

      first.TryAdd(names.Release, entry.Version);
      if (names.Patch is { } patch) {
        first.TryAdd(patch, entry.Version);
      }
    }

    return [
      .. first.Select(pair => new GameVersionBuild(pair.Key, pair.Value))
          .OrderByDescending(v => Semver.SemVersion.Parse(v.Version), Semver.SemVersion.PrecedenceComparer),
    ];
  }

  private static bool IsServerBuild(string build) {
    string[] parts = build.Split('.');
    return parts.Length == 4 && parts.All(p => p.Length > 0 && p.All(char.IsAsciiDigit));
  }

  private static IEnumerable<JsonElement> Array(JsonElement root, string name) =>
      root.TryGetProperty(name, out JsonElement list) && list.ValueKind == JsonValueKind.Array
          ? list.EnumerateArray()
          : [];

  private static void ReadEntries(
      List<GameVersionEntry> result, IEnumerable<JsonElement> entries,
      Func<JsonElement, bool> preview) {
    foreach (JsonElement entry in entries) {
      if (entry.ValueKind == JsonValueKind.Object
          && entry.TryGetProperty("version", out JsonElement version)
          && version.ValueKind == JsonValueKind.String) {
        Add(result, version.GetString()!, preview(entry));
      }
    }
  }

  private static void Add(List<GameVersionEntry> result, string version, bool preview) {
    if (CliGameVersions.IsGame(version)
        && !result.Any(v => CliGameVersions.GamesEqual(v.Version, version))) {
      result.Add(new GameVersionEntry(version, preview));
    }
  }
}
