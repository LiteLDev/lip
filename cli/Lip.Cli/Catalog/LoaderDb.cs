using Lip.Cli.Internal;
using GameRules = Lip.Cli.Internal.CliGameVersions;

namespace Lip.Cli.Modules.Catalog;

/// The loader list (protocol/lip-catalog.7.scd, "Compatibility of the client"): the versions of
/// LeviLamina for each build of the client, as the file of LeviLamina in the catalogue tells.
internal sealed class LoaderDb {
  private readonly Dictionary<string, List<string>> _games = new(StringComparer.Ordinal);

  /// An empty list.
  public LoaderDb() {
  }

  /// A list of the games given, each with its versions of LeviLamina in order.
  public LoaderDb(IEnumerable<KeyValuePair<string, IReadOnlyList<string>>> games) {
    foreach ((string game, IReadOnlyList<string> versions) in games) {
      _games[game] = [.. versions];
    }
  }

  /// Each build of the client, as the file writes it, with its versions of LeviLamina in the
  /// order of the file.
  public IReadOnlyDictionary<string, IReadOnlyList<string>> Games =>
      _games.ToDictionary(
          p => p.Key, p => (IReadOnlyList<string>)p.Value.AsReadOnly(), StringComparer.Ordinal);

  /// Whether the list has no game.
  public bool IsEmpty => _games.Count == 0;

  /// The loader list of the file of LeviLamina: for each version V, in the order of the file,
  /// each client build of V that is a build of the game (GameRules.IsGame) is a game, as the
  /// file writes it, that has V, each version once. Two spellings of one build ("1.21.132.1"
  /// and "1.21.132.01") are two games; Versions joins them. No file gives an empty list.
  public static LoaderDb Of(CatalogDetail? loader) {
    LoaderDb db = new();
    foreach (CatalogVersion version in loader?.Versions ?? []) {
      string name = version.Version.Trim();
      if (name.Length == 0 || version.ClientBuilds is not { } builds) {
        continue;
      }

      foreach (string build in builds) {
        if (!GameRules.IsGame(build)) {
          continue;
        }

        if (!db._games.TryGetValue(build, out List<string>? list)) {
          db._games[build] = list = [];
        }

        if (!list.Contains(name)) {
          list.Add(name);
        }
      }
    }

    return db;
  }

  /// The versions of LeviLamina for a build of the client: those of the games equal to it
  /// (GameRules.GamesEqual), each once, in the order of the list (of several spellings, a
  /// version after every one that precedes it in one of them, the newest first where they leave
  /// the order open); none when there are none or game is not a build (white space included).
  public IReadOnlyList<string> Versions(string game) {
    if (!GameRules.IsGame(game)) {
      return [];
    }

    List<string> keys = [
      .. _games.Keys.Where(g => GameRules.GamesEqual(g, game)).Order(StringComparer.Ordinal),
    ];
    return keys.Count switch {
      0 => [],
      1 => _games[keys[0]].AsReadOnly(),
      _ => MergeOrders(keys),
    };
  }

  /// Whether LeviLamina has a version for a build of the client.
  public bool Supports(string game) => Versions(game).Count > 0;

  /// The versions of LeviLamina of a game exactly as the list writes it, none for another.
  internal IReadOnlyList<string> VersionsOf(string game) =>
      _games.TryGetValue(game, out List<string>? versions) ? versions.AsReadOnly() : [];

  /// The games of the list, the newest first.
  public IReadOnlyList<string> GameVersions() => [
    .. _games.Keys.Order(Comparer<string>.Create((a, b) => {
      int c = VersionOrder.CompareVersions(
          VersionOrder.NormalizeSemverInput(b), VersionOrder.NormalizeSemverInput(a));
      return c != 0 ? c : string.CompareOrdinal(b, a);
    })),
  ];

  /// The game of the list that spec names: "latest" (the newest), an equal game ("1.21.50.7"
  /// for "1.21.50.07"), else the newest game that spec names on dotted boundaries; null when
  /// none.
  public string? ResolveGame(string spec) {
    string s = VersionOrder.NormalizeSemverInput(spec);
    IReadOnlyList<string> games = GameVersions();
    if (s.Equals("latest", StringComparison.OrdinalIgnoreCase)) {
      return games.Count > 0 ? games[0] : null;
    }

    if (_games.ContainsKey(s)) {
      return s;
    }

    return games.FirstOrDefault(g => VersionOrder.VersionEqual(g, s))
        ?? games.FirstOrDefault(g => VersionOrder.HasVersionPrefix(g, s));
  }

  /// The versions of several spellings of one game, each once: a version after every version
  /// right before it in a list; of the versions that can come next, the newest first.
  private List<string> MergeOrders(List<string> keys) {
    Dictionary<string, List<string>> after = new(StringComparer.Ordinal);
    Dictionary<string, int> before = new(StringComparer.Ordinal);
    List<string> all = [];
    foreach (string key in keys) {
      List<string> list = _games[key];
      for (int i = 0; i < list.Count; i++) {
        if (before.TryAdd(list[i], 0)) {
          all.Add(list[i]);
        }

        if (i > 0) {
          List<string> next = after.TryGetValue(list[i - 1], out List<string>? n)
              ? n
              : after[list[i - 1]] = [];
          if (!next.Contains(list[i])) {
            next.Add(list[i]);
            before[list[i]]++;
          }
        }
      }
    }

    List<string> result = [];
    HashSet<string> done = new(StringComparer.Ordinal);
    while (result.Count < all.Count) {
      string? next = null;
      foreach (string v in all) {
        if (!done.Contains(v) && before[v] == 0
            && (next is null || VersionOrder.CompareSemverLike(v, next) > 0)) {
          next = v;
        }
      }

      if (next is null) {
        // The lists disagree on an order: the rest as found.
        result.AddRange(all.Where(done.Add));
        break;
      }

      done.Add(next);
      result.Add(next);
      foreach (string w in after.GetValueOrDefault(next) ?? []) {
        before[w]--;
      }
    }

    return result;
  }
}
