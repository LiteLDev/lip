using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Flurl.Http;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;
using Semver;

namespace Lip.Sdk.Catalog;

/// A mod of the catalogue (prot/lip-tui.1.scd, "Catalogue"), as index.json lists it. Id is a
/// package argument that names the mod. GameVersions are the versions of the game that the mod
/// is shown with and filtered by: the member server of its "games" for a mod of the catalogue,
/// the versions of the game of its files for a project of CurseForge. Stars are a non-negative
/// integer, 0 when index.json does not give one (prot/lip-catalog.7.scd, "Members").
public sealed record CatalogMod(
    string Id,
    string Name,
    string Description,
    string Owner,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Sides,
    IReadOnlyList<string> Platforms,
    IReadOnlyList<string> GameVersions,
    IReadOnlyDictionary<string, string> Dependencies,
    long Stars,
    DateTimeOffset? Updated,
    DateTimeOffset? Created,
    int RequiredBy,
    string Url,
    string? License = null) {
  /// How many times the mod was downloaded, a non-negative integer; null when index.json does
  /// not give one, which is not the same as never (prot/lip-catalog.7.scd, "Members").
  public long? Downloads { get; init; }

  /// Where the mod is listed.
  public CatalogSource Source { get; init; } = CatalogSource.LeviMC;

  /// Where the mod ranks among every mod of the catalogue by how popular it is, from 0 (none
  /// is more popular) to below 1 (CatalogPopularity); 0 for a project of CurseForge.
  public double Percentile { get; init; }

  /// How popular the mod is, as Resources shows it (CatalogPopularity); 0 for a project
  /// of CurseForge.
  public long Heat { get; init; }

  /// Whether the latest version of the mod is a modpack: whether its Kinds have "modpack"
  /// (prot/lip-catalog.7.scd, "Members"); false for a project of CurseForge.
  public bool Modpack => Kinds.Contains("modpack");

  /// What the latest version of the mod is, as index.json says with "kinds": "modpack" alone,
  /// else any of "mod", "addon" (behavior or resource packs) and "world", in the order of
  /// CatalogQuery.Categories, and "library" besides them when the latest version has
  /// "@library", as written or by the transitional rule (DependencyKinds.HasLibrary); without
  /// any but "library", "mod" too. Empty for a project of CurseForge.
  public IReadOnlyList<string> Kinds { get; init; } = [];

  /// Whether lip install of the latest version of the mod sets up a workspace without a game
  /// (prot/lip-install.1.scd, "Setting up"): it is a modpack, or depends on the server source
  /// or the loader source, as index.json says.
  public bool DeclaresGame =>
      Modpack || Dependencies.Keys.Any(GameSetup.DeclaresGame) || ServerGames is { Count: > 0 };

  /// The versions of the game, a.b.c, that the latest version of the mod runs on as a server,
  /// as the catalogue derives them along its dependencies; null when index.json does not say.
  public IReadOnlyList<string>? ServerGames { get; init; }

  /// Whether the latest version of the mod has an entry for the side.
  public bool RunsOn(string side) => Sides.Contains(side, StringComparer.OrdinalIgnoreCase);
}

/// Where the mods of Resources are listed.
public enum CatalogSource {
  /// The catalogue (prot/lip-tui.1.scd, "Catalogue").
  LeviMC,

  /// CurseForge (prot/lip-tui.1.scd, "CurseForge").
  CurseForge,
}

/// One entry of a variant of a version of a mod: what the variant is built for, and the
/// packages that it depends on, by their ids, with the range of each. Variant is "" for the
/// default variant.
public sealed record CatalogBuild(
    string Variant, string Side, string Platform, IReadOnlyDictionary<string, string> Dependencies) {
  /// Whether "deps" of the entry has the fake dependency "@modpack" (prot/lip-package.7.scd,
  /// "Dependency kinds").
  public bool Modpack { get; init; }

  /// Whether the entry has the fake dependency "@library", as written or by the transitional
  /// rule (DependencyKinds.HasLibrary). A mark only.
  public bool Library { get; init; }
}

/// One version of a mod, as its file of the catalogue lists it, with the entries of all of its
/// variants; there is none when the file does not say which variants the version has. Format is
/// 4 for a version read from a lip.toml, null for one read from a tooth.json.
public sealed record CatalogVersion(
    string Version, bool Prerelease, DateTimeOffset? Released, IReadOnlyList<CatalogBuild> Builds,
    int? Format = null) {
  private readonly bool _listsVariants;

  /// Whether the file says which variants the version has: it has variants, even with no
  /// entry ("variants": {}, or variants whose entries are []). A version with an entry lists
  /// them.
  public bool ListsVariants {
    get => _listsVariants || Builds.Count > 0;
    init => _listsVariants = value;
  }

  /// The versions of the game, a.b.c, that the version runs on as a server, as the catalogue
  /// derives them along its dependencies on the server source ("games": { "server": [...] });
  /// null when the file does not say, and CatalogCompatibility then reads the dependencies.
  public IReadOnlyList<string>? ServerGames { get; init; }

  /// The versions of the game, a.b.c, that the version runs on as a client ("games": {
  /// "client": [...] }); null when the file does not say.
  public IReadOnlyList<string>? ClientGames { get; init; }

  /// The builds of the client, as Mojang writes them, that the version runs on ("builds": {
  /// "client": [...] }); null when the file does not say. Those of LeviLamina make the loader
  /// list (LoaderDb).
  public IReadOnlyList<string>? ClientBuilds { get; init; }

  /// The names of the variants of the version in the order of the file, those without entries
  /// included; empty when the file lists no variants.
  public IReadOnlyList<string> VariantNames {
    get => _variantNames ?? [.. Builds.Select(build => build.Variant).Distinct(StringComparer.Ordinal)];
    init => _variantNames = value;
  }

  private readonly IReadOnlyList<string>? _variantNames;

  /// The variants that the version offers to lip (prot/lip-catalog.7.scd, "Offered variants"):
  /// those that have an entry for a server, the default variant ("") first, but for a variant
  /// "client" or "client_" followed by y of a version read from a tooth.json, which is for the
  /// client only (prot/lip-compatibility.7.scd, "tooth.json"); the default variant alone when
  /// the version has no variants. A version whose variants have no entry for a server offers
  /// none.
  public IReadOnlyList<string> Variants => OfferedVariants("server");

  /// The offered variants of the version for a side (prot/lip-catalog.7.scd, "Offered
  /// variants"), with an entry for platform too when it is not "":
  /// - for the server, as lip offers them: the variants with an entry for a server, but a
  ///   legacy client variant of a version not of format 4: "", then the others in the order of
  ///   the file. A version without variants offers "" alone.
  /// - for the client, as a launcher offers them: the variants with an entry for a client,
  ///   "client" first, then "", then the others by name.
  public IReadOnlyList<string> OfferedVariants(string side, string platform = "") {
    bool Has(CatalogBuild build) =>
        build.Side == side
        && (platform.Length == 0 || build.Platform.Equals(platform, StringComparison.OrdinalIgnoreCase));
    if (side != "server") {
      return [
        .. Builds.Where(Has).Select(build => build.Variant).Distinct(StringComparer.Ordinal)
            .OrderBy(LauncherRank).ThenBy(name => name, StringComparer.Ordinal),
      ];
    }

    return !ListsVariants
        ? [""]
        : [
          .. Builds.Where(build => Has(build)
                  && (Format == 4 || LegacyVariants.Base(build.Variant) is null))
              .Select(build => build.Variant)
              .Distinct(StringComparer.Ordinal).OrderBy(variant => variant.Length == 0 ? 0 : 1),
        ];
  }

  /// The order in which a launcher offers variants: "client", "", then the others.
  private static int LauncherRank(string name) => name switch {
    "client" => 0,
    "" => 1,
    _ => 2,
  };

  /// The entries of a variant for a server.
  public IEnumerable<CatalogBuild> ServerBuilds(string variant) =>
      Builds.Where(build => build.Side == "server" && build.Variant == variant);

  /// Whether a version is a prerelease: whether it has a "-", the rule every client of Resources
  /// (levimc.org, LeviLauncher, LeviLauncher-Android) follows, build metadata included.
  public static bool IsPrerelease(string version) => version.Contains('-');

  /// The latest of versions, listed newest first: the newest that is not a prerelease, or the
  /// newest when every one is; null for none.
  public static CatalogVersion? Latest(IReadOnlyList<CatalogVersion> versions) =>
      versions.FirstOrDefault(version => !version.Prerelease) ?? versions.FirstOrDefault();
}

/// A README of a mod: its text and its language (a BCP 47 tag such as "en", "zh-Hans" or
/// "zh-Hant"), or null when the language is not known.
public sealed record CatalogReadme(string? Lang, string Text);

/// What the file of a mod adds to its entry in index.json.
public sealed record CatalogDetail(
    string Id,
    string? License,
    string? Repository,
    string? LatestVersion,
    string? LatestVariant,
    IReadOnlyList<CatalogVersion> Versions,
    IReadOnlyList<CatalogReadme> Readmes) {
  /// The README to show in an interface whose language is language ("en", "zh-Hans" or
  /// "zh-Hant"), as levimc.org picks it: the one in that language; for Chinese, else the one in
  /// the other script, else any other Chinese one; else the first. Null when there is none.
  public string? Readme(string language) {
    string[] wanted = language switch {
      "zh-Hans" => ["zh-Hans", "zh-Hant"],
      "zh-Hant" => ["zh-Hant", "zh-Hans"],
      _ => [language],
    };
    foreach (string lang in wanted) {
      if (Readmes.FirstOrDefault(readme => SameLanguage(readme.Lang, lang)) is { } hit) {
        return hit.Text;
      }
    }

    if (language.StartsWith("zh", StringComparison.Ordinal)
        && Readmes.FirstOrDefault(readme => IsChinese(readme.Lang)) is { } chinese) {
      return chinese.Text;
    }

    return Readmes.FirstOrDefault()?.Text;
  }

  private static bool SameLanguage(string? a, string b) =>
      string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

  private static bool IsChinese(string? lang) =>
      lang is not null
      && (string.Equals(lang, "zh", StringComparison.OrdinalIgnoreCase)
        || lang.StartsWith("zh-", StringComparison.OrdinalIgnoreCase)
        || lang.StartsWith("zh_", StringComparison.OrdinalIgnoreCase));

  /// Every variant that a version of the mod has an entry for a server in, the default variant
  /// ("") first, the others as the file first names them; the default variant alone when the
  /// file lists no version.
  public IReadOnlyList<string> ServerVariants() {
    List<string> variants = [
      .. Versions.SelectMany(version => version.Variants).Distinct(StringComparer.Ordinal)
          .OrderBy(variant => variant.Length == 0 ? 0 : 1),
    ];
    return variants.Count == 0 ? [""] : variants;
  }
}

/// The catalogue as index.json lists it, in its order.
public sealed record CatalogIndex(IReadOnlyList<CatalogMod> Mods) {
  /// The mod of the catalogue that an installed package is of: the one whose id is the
  /// identity of the package without its variant (what follows #), whatever the case of the
  /// ASCII letters; null when the catalogue has no such mod.
  public CatalogMod? Find(string identity) {
    string id = identity.Split('#')[0];
    return Mods.FirstOrDefault(mod => PackageNames.AreEqual(mod.Id, id));
  }
}

/// Thrown when a file of the catalogue cannot be read: ERR_PKG_INDEX_UNAVAILABLE unless a
/// subclass gives another code.
public class CatalogUnavailableException(
    string message, Exception? inner = null, string code = ErrorCodes.PkgIndexUnavailable)
    : LipException(code, message, inner);

/// Thrown when the catalogue has no file of a mod (a status 404). Code (LipException.Code) is the
/// error code (prot/lip-sdk.3.scd): ERR_PKG_NOT_FOUND.
public sealed class CatalogNotFoundException(string message, string code, Exception? inner = null)
    : CatalogUnavailableException(message, inner, code) {
  public const string PackageNotFound = ErrorCodes.PkgNotFound;
}

/// The response to a GET of a file of the catalogue: its status, its body for a 2xx status, and
/// its headers ETag and Last-Modified when it has them.
public sealed record CatalogResponse(
    int Status, string? Body = null, string? ETag = null, string? LastModified = null);

/// Reads the catalogue (prot/lip-tui.1.scd, "Catalogue") with HTTPS GETs, whatever github_proxy
/// is.
///
/// With a cache, each file is kept on disk as the http-<H> entry of its URL, with an
/// http-<H>.meta entry that says when it was received and its validators: a file received or
/// validated less than ten minutes ago is read from the disk; an older one is revalidated with
/// If-None-Match and If-Modified-Since; one that cannot be read from the network is read from the
/// disk, however old.
///
/// What was read is kept in memory too, so that everything that shows the catalogue shares it:
/// index.json for ten minutes (StaleAfter), and the file of a mod as long, or until
/// index.json is read again. What could not be read is not kept: the next call reads again.
/// Calls that ask for a file while it is read share the one request. A call that is
/// cancelled stops waiting, and the request is abandoned once no call waits for it.
///
/// get reads the text at a URL: an HTTPS GET when not given. fetch sends a GET with the
/// validators given, and is made of get when not given. clock tells the time in milliseconds:
/// that of the system when not given; now tells the time of the day for the meta entries.
public sealed class ModCatalogClient(
    Func<string, CancellationToken, Task<string>>? get = null,
    Func<long>? clock = null,
    Services.ICacheService? cache = null,
    Func<string, string?, string?, CancellationToken, Task<CatalogResponse>>? fetch = null,
    Func<DateTimeOffset>? now = null) {
  public const string BaseUrl = "https://levimc.org/api/v5/mods/";

  /// How long a file of the catalogue that was read is taken to be what the catalogue holds.
  public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(10);

  private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(20);

  /// A file of the catalogue that is read, or was: the one request for it, what abandons the
  /// request, how many calls wait for it, and when it was read, null until then.
  private sealed class Entry<T>(CancellationTokenSource cancel) {
    public Task<T> Task { get; set; } = null!;
    public CancellationTokenSource Cancel { get; } = cancel;
    public int Waiters { get; set; }
    public long? ReadAt { get; set; }
  }

  private readonly Func<string, string?, string?, CancellationToken, Task<CatalogResponse>> _fetch =
      fetch ?? (get is null
          ? Fetch
          : async (url, _, _, token) => new CatalogResponse(200, await get(url, token)));
  private readonly Services.ICacheService? _cache = cache;
  private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.UtcNow);
  private readonly Func<long> _clock = clock ?? (() => Environment.TickCount64);
  private readonly Lock _gate = new();
  private readonly Dictionary<string, Entry<CatalogDetail>> _details =
      new(StringComparer.OrdinalIgnoreCase);
  private Entry<CatalogIndex>? _index;

  /// The URL of the file of a mod.
  public static string DetailUrl(string id) => $"{BaseUrl}{id.Trim('/')}/index.json";

  /// The mods of the catalogue: what was read less than ten minutes ago, otherwise index.json
  /// as it is now. The same object is returned until index.json is read again.
  public Task<CatalogIndex> GetIndexAsync(CancellationToken cancellationToken = default) =>
      Shared(
          () => _index,
          entry => _index = entry,
          async token => {
            CatalogIndex index = await ReadIndex(token);
            lock (_gate) {
              // The files of the mods are those of the index that names them: once it is
              // read again, they are too. An index that cannot be read drops nothing.
              _details.Clear();
            }

            return index;
          },
          cancellationToken);

  /// Whether a file that was read, or is being read, answers a call now.
  private bool Usable<T>(Entry<T> entry) =>
      !entry.Cancel.IsCancellationRequested
      && (!entry.Task.IsCompleted
          || (entry.Task.IsCompletedSuccessfully && entry.ReadAt is { } at
              && _clock() - at <= StaleAfter.TotalMilliseconds));

  /// What find gives when it answers a call now, otherwise what read reads, which store then
  /// keeps; store gets null to drop what it kept. find and store are called under the lock.
  private async Task<T> Shared<T>(
      Func<Entry<T>?> find,
      Action<Entry<T>?> store,
      Func<CancellationToken, Task<T>> read,
      CancellationToken cancellationToken) {
    Entry<T> entry;
    lock (_gate) {
      if (find() is { } kept && Usable(kept)) {
        entry = kept;
      } else {
        Entry<T> started = new(new CancellationTokenSource());
        started.Task = Task.Run(async () => {
          T value = await read(started.Cancel.Token);
          started.ReadAt = _clock();
          return value;
        });
        store(started);
        entry = started;
      }

      entry.Waiters++;
    }

    try {
      return await entry.Task.WaitAsync(cancellationToken);
    }
    finally {
      lock (_gate) {
        entry.Waiters--;
        if (!entry.Task.IsCompletedSuccessfully) {
          if (entry.Waiters == 0 && !entry.Task.IsCompleted) {
            // No call waits for the request any more: it is abandoned.
            entry.Cancel.Cancel();
          }

          // What was not read, or is abandoned, answers no later call.
          if ((entry.Task.IsCompleted || entry.Waiters == 0) && ReferenceEquals(find(), entry)) {
            store(null);
          }
        }
      }
    }
  }

  /// The member server of the member games of a mod or a version, or null when it has none.
  private static IReadOnlyList<string>? ServerGames(JsonElement element) =>
      element.ValueKind == JsonValueKind.Object
      && element.TryGetProperty("games", out JsonElement games)
      && games.ValueKind == JsonValueKind.Object
      && games.TryGetProperty("server", out JsonElement server)
      && server.ValueKind == JsonValueKind.Array
          ? [.. server.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String)
              .Select(v => v.GetString()!)]
          : null;

  private async Task<CatalogIndex> ReadIndex(CancellationToken cancellationToken) {
    using JsonDocument document = await Read(BaseUrl + "index.json", cancellationToken);
    List<CatalogMod> mods = [];
    // Ids are taken as given, white space included, and a mod whose id equals that of an
    // earlier one, ASCII case-insensitively, is left out (prot/lip-catalog.7.scd, "Members").
    HashSet<string> seen = new(StringComparer.Ordinal);
    if (document.RootElement.ValueKind == JsonValueKind.Object
        && document.RootElement.TryGetProperty("mods", out JsonElement list)
        && list.ValueKind == JsonValueKind.Array) {
      foreach (JsonElement mod in list.EnumerateArray()) {
        string id = String(mod, "id") ?? "";
        if (id.Length == 0 || !seen.Add(PackageNames.Fold(id))) {
          continue;
        }

        IReadOnlyList<string>? games = ServerGames(mod);
        mods.Add(new CatalogMod(
            id,
            String(mod, "name") ?? id[(id.LastIndexOf('/') + 1)..],
            String(mod, "description") ?? "",
            String(mod, "owner") ?? "",
            Strings(mod, "tags"),
            Strings(mod, "side"),
            Strings(mod, "platform"),
            games ?? [],
            Dependencies(mod),
            Count(mod, "stars") ?? 0,
            Time(mod, "updated"),
            Time(mod, "created"),
            Number(mod, "requiredBy"),
            String(mod, "url") ?? "",
            String(mod, "license")) {
          Downloads = Count(mod, "downloads"),
          ServerGames = games,
          Kinds = KindsOf(id, Strings(mod, "kinds")),
        });
      }
    }

    return new CatalogIndex(CatalogPopularity.Ranked(mods));
  }

  /// Which versions of the game have a version of LeviLamina, as the file of LeviLamina in the
  /// catalogue tells: one request.
  public async Task<LoaderSupport> GetLoaderSupportAsync(
      CancellationToken cancellationToken = default) =>
      new(await GetDetailAsync(GameSetup.LoaderRepository, cancellationToken));

  /// The loader list (prot/lip-catalog.7.scd, "Compatibility of the client"), as the file of
  /// LeviLamina in the catalogue tells: one request.
  public async Task<LoaderDb> GetLoaderDbAsync(CancellationToken cancellationToken = default) =>
      LoaderDb.Of(await GetDetailAsync(CatalogVariants.LeviLamina, cancellationToken));

  /// The versions the catalogue lists for a package (prot/lip-catalog.7.scd): the "version" of
  /// each of "versions" of its file, https://levimc.org/api/v5/mods/&lt;id&gt;/index.json, in the
  /// order of the file, through the cache as GetDetailAsync reads it. A read for user
  /// interfaces: what a package resolves to comes from its source, not from this list. Throws
  /// CatalogNotFoundException (ERR_PKG_NOT_FOUND) when the catalogue has no file of it, and
  /// CatalogUnavailableException when it cannot be read.
  public async Task<IReadOnlyList<string>> GetVersionsAsync(
      string id, CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(id);
    CatalogDetail detail = await GetDetailAsync(id.Split('#', '@')[0], cancellationToken);
    return [.. detail.Versions.Select(version => version.Version)];
  }

  /// The versions of the game of a side ("server" or "client") and a platform
  /// (prot/lip-package.7.scd, "Game versions"), read from the list of levimc.org that
  /// GameVersionLists.UrlOf names, through the cache as the files of the catalogue are; none,
  /// without a request, for a pair without a list. Throws CatalogUnavailableException when the
  /// list cannot be read.
  public async Task<IReadOnlyList<GameVersionEntry>> GetGameVersionsAsync(
      string side, string platform, CancellationToken cancellationToken = default) {
    if (GameVersionLists.UrlOf(side, platform) is not { } url) {
      return [];
    }

    string text;
    try {
      text = await ReadText(url, cancellationToken);
    }
    catch (Exception ex) when (ex is not OperationCanceledException
        || !cancellationToken.IsCancellationRequested) {
      throw new CatalogUnavailableException(
          $"Could not read the versions of the game at {url}: {ex.Message}", ex);
    }

    return GameVersionLists.Parse(side, platform, text);
  }

  /// The file of a mod: what was read less than ten minutes ago, and since index.json was
  /// last read, otherwise the file as it is now.
  public Task<CatalogDetail> GetDetailAsync(string id, CancellationToken cancellationToken = default) {
    string key = id.Trim('/');
    return Shared(
        () => _details.GetValueOrDefault(key),
        entry => {
          if (entry is null) {
            _details.Remove(key);
          } else {
            // What is too old to answer a call is not kept for nothing.
            foreach (string stale in _details.Where(pair => !Usable(pair.Value))
                .Select(pair => pair.Key).ToList()) {
              _details.Remove(stale);
            }

            _details[key] = entry;
          }
        },
        token => ReadDetail(id, token), cancellationToken);
  }

  private async Task<CatalogDetail> ReadDetail(string id, CancellationToken cancellationToken) {
    using JsonDocument document = await Read(DetailUrl(id), cancellationToken, modFile: true);
    JsonElement root = document.RootElement;
    if (root.ValueKind != JsonValueKind.Object) {
      throw new CatalogUnavailableException($"The catalogue file of {id} is not a JSON object.");
    }

    JsonElement latest = root.TryGetProperty("latest", out JsonElement l) ? l : default;
    string? named = latest.ValueKind == JsonValueKind.Object ? String(latest, "version") : null;
    string? variant = latest.ValueKind == JsonValueKind.Object ? String(latest, "variant") : null;

    // The catalogue folds the legacy client variants of the versions read from a tooth.json
    // itself: variants and latest are read as the file has them (prot/lip-catalog.7.scd,
    // "Legacy client variants").
    List<CatalogVersion> versions = [];
    if (root.TryGetProperty("versions", out JsonElement list)
        && list.ValueKind == JsonValueKind.Array) {
      foreach (JsonElement version in list.EnumerateArray()) {
        if (String(version, "version") is { Length: > 0 } name) {
          int? format = version.TryGetProperty("format", out JsonElement f)
              && f.ValueKind == JsonValueKind.Number && f.TryGetInt32(out int n) ? n : null;
          versions.Add(new CatalogVersion(
              name, CatalogVersion.IsPrerelease(name), Time(version, "released"),
              Builds(id, version), format) {
            ListsVariants = version.TryGetProperty("variants", out JsonElement v)
                && v.ValueKind == JsonValueKind.Object,
            ServerGames = ServerGames(version),
            ClientGames = SideList(version, "games", "client"),
            ClientBuilds = SideList(version, "builds", "client"),
            VariantNames = VariantNamesOf(version),
          });
        }
      }
    }

    // The latest version is the newest that is not a prerelease; its variant is the one that
    // the file names as the latest when that version has it, otherwise its first.
    CatalogVersion? newest = CatalogVersion.Latest(versions);
    if (newest is not null && (variant is null || !newest.Variants.Contains(variant))) {
      // A version with no entry for a server has no variant to offer.
      variant = newest.Variants.Count > 0 ? newest.Variants[0] : null;
    }

    return new CatalogDetail(
        String(root, "id") ?? id,
        String(root, "license"),
        String(root, "repository"),
        newest?.Version ?? named,
        variant,
        versions,
        Readmes(root));
  }

  /// The member side of the member name of a version ("games" or "builds"), its strings in
  /// order, or null when it has none.
  private static IReadOnlyList<string>? SideList(JsonElement element, string name, string side) =>
      element.TryGetProperty(name, out JsonElement member)
      && member.ValueKind == JsonValueKind.Object
      && member.TryGetProperty(side, out JsonElement list)
      && list.ValueKind == JsonValueKind.Array
          ? [.. list.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String)
              .Select(v => v.GetString()!)]
          : null;

  /// The names of the variants of a version in the order of the file, each once.
  private static List<string> VariantNamesOf(JsonElement version) =>
      version.TryGetProperty("variants", out JsonElement variants)
      && variants.ValueKind == JsonValueKind.Object
          ? [.. variants.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal)]
          : [];

  /// The entries of the variants of a version, in the order of the file.
  private static List<CatalogBuild> Builds(string id, JsonElement version) {
    List<CatalogBuild> builds = [];
    if (!version.TryGetProperty("variants", out JsonElement variants)
        || variants.ValueKind != JsonValueKind.Object) {
      return builds;
    }

    foreach (JsonProperty variant in variants.EnumerateObject()) {
      if (variant.Value.ValueKind != JsonValueKind.Array) {
        continue;
      }

      foreach (JsonElement entry in variant.Value.EnumerateArray()) {
        if (entry.ValueKind == JsonValueKind.Object) {
          builds.Add(new CatalogBuild(
              variant.Name, String(entry, "side") ?? "", String(entry, "platform") ?? "",
              Dependencies(entry)) {
            Modpack = StringMap(entry, "deps").ContainsKey(DependencyKinds.Modpack),
            Library = DependencyKinds.HasLibrary(id, StringMap(entry, "deps").Keys),
          });
        }
      }
    }

    return builds;
  }

  /// The READMEs of the file, in its order, without those that have no text.
  private static List<CatalogReadme> Readmes(JsonElement root) {
    List<CatalogReadme> result = [];
    if (!root.TryGetProperty("readmes", out JsonElement readmes)
        || readmes.ValueKind != JsonValueKind.Array) {
      return result;
    }

    foreach (JsonElement readme in readmes.EnumerateArray()) {
      if (readme.ValueKind == JsonValueKind.Object
          && String(readme, "text") is { Length: > 0 } text) {
        result.Add(new CatalogReadme(String(readme, "lang"), text));
      }
    }

    return result;
  }

  /// The JSON of a file of the catalogue. A file of a mod (modFile) that the catalogue does not
  /// have is a CatalogNotFoundException.
  private async Task<JsonDocument> Read(
      string url, CancellationToken cancellationToken, bool modFile = false) {
    try {
      return JsonDocument.Parse(await ReadText(url, cancellationToken));
    }
    catch (Exception ex) when (ex is not OperationCanceledException
        || !cancellationToken.IsCancellationRequested) {
      throw modFile && ex is HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound }
          ? new CatalogNotFoundException(
              $"The mod catalogue has no file at {url}.", CatalogNotFoundException.PackageNotFound,
              ex)
          : new CatalogUnavailableException(
              $"Could not read the mod catalogue at {url}: {ex.Message}", ex);
    }
  }

  /// What the meta entry of a file says (prot/lip-userspace.7.scd, "Cache").
  private sealed record Meta(
      DateTimeOffset Fetched, string Sha256, string? ETag, string? LastModified);

  /// The text of a file of the catalogue: from the cache while it is fresh, otherwise from the
  /// network, revalidating what the cache holds, and from the cache however old when the
  /// network fails (prot/lip-tui.1.scd, "Catalogue").
  private async Task<string> ReadText(string url, CancellationToken cancellationToken) {
    if (_cache is null) {
      CatalogResponse plain = await _fetch(url, null, null, cancellationToken);
      return plain.Status is >= 200 and < 300 && plain.Body is not null
          ? plain.Body
          : throw StatusException(plain.Status);
    }

    (string? cached, Meta? meta) = await Cached(url);
    if (cached is not null && meta is not null
        && _now() - meta.Fetched < StaleAfter && meta.Fetched <= _now()) {
      RunTrace.Write("catalog", $"{url}: fresh in the cache");
      return cached;
    }

    CatalogResponse response;
    try {
      response = await _fetch(
          url, cached is null ? null : meta?.ETag, cached is null ? null : meta?.LastModified,
          cancellationToken);
    }
    catch (Exception ex) when (cached is not null && (ex is not OperationCanceledException
        || !cancellationToken.IsCancellationRequested)) {
      RunTrace.Write("catalog", $"{url}: using the cache, as the request failed: {ex.Message}");
      return cached;
    }

    if (response.Status == 304 && cached is not null) {
      RunTrace.Write("catalog", $"{url}: unchanged");
      await Store(url, null, meta! with { Fetched = _now() });
      return cached;
    }

    if (response.Status is >= 200 and < 300 && response.Body is not null) {
      byte[] body = Encoding.UTF8.GetBytes(response.Body);
      await Store(url, body, new Meta(
          _now(), Convert.ToHexStringLower(SHA256.HashData(body)), response.ETag,
          response.LastModified));
      return response.Body;
    }

    if (cached is not null) {
      RunTrace.Write("catalog", $"{url}: using the cache, as the server answered {response.Status}");
      return cached;
    }

    throw StatusException(response.Status);
  }

  private static HttpRequestException StatusException(int status) =>
      new($"The server answered with the status {status}.", null, (System.Net.HttpStatusCode)status);

  /// The entry of a URL in the cache and its meta entry, each null when it is missing or cannot
  /// be read; the meta entry only when it describes the entry.
  private async Task<(string? Body, Meta? Meta)> Cached(string url) {
    try {
      if (await _cache!.TryGetFile(Services.CacheKeys.Http(url)) is not { } file) {
        return (null, null);
      }

      byte[] body = await file.FileSystem.File.ReadAllBytesAsync(file.FullName);
      string text = Encoding.UTF8.GetString(body);
      if (await _cache.TryGetFile(Services.CacheKeys.HttpMeta(url)) is not { } metaFile) {
        return (text, null);
      }

      using JsonDocument document =
          JsonDocument.Parse(await metaFile.FileSystem.File.ReadAllBytesAsync(metaFile.FullName));
      JsonElement root = document.RootElement;
      string? sha = String(root, "sha256");
      Meta? meta = sha == Convert.ToHexStringLower(SHA256.HashData(body))
          && DateTimeOffset.TryParse(
              String(root, "fetched"), CultureInfo.InvariantCulture,
              DateTimeStyles.AssumeUniversal, out DateTimeOffset fetched)
          ? new Meta(fetched, sha, String(root, "etag"), String(root, "last_modified"))
          : null;
      return (text, meta);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
        or DecoderFallbackException) {
      RunTrace.Write("catalog", $"{url}: the cache cannot be read: {ex.Message}");
      return (null, null);
    }
  }

  /// Writes the entry of a URL, when body is given, and then its meta entry. A cache that cannot
  /// be written is no failure: the file is read all the same.
  private async Task Store(string url, byte[]? body, Meta meta) {
    try {
      if (body is not null) {
        await _cache!.PutFile(Services.CacheKeys.Http(url), body);
      }

      System.Text.Json.Nodes.JsonObject json = new() {
        ["fetched"] = meta.Fetched.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fffK",
            CultureInfo.InvariantCulture),
        ["sha256"] = meta.Sha256,
      };
      if (meta.ETag is not null) {
        json["etag"] = meta.ETag;
      }

      if (meta.LastModified is not null) {
        json["last_modified"] = meta.LastModified;
      }

      await _cache!.PutFile(
          Services.CacheKeys.HttpMeta(url), Encoding.UTF8.GetBytes(json.ToJsonString()));
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      RunTrace.Write("catalog", $"{url}: the cache cannot be written: {ex.Message}");
    }
  }

  /// A GET of a URL with the validators given, which takes 304 as an answer.
  private static async Task<CatalogResponse> Fetch(
      string url, string? etag, string? lastModified, CancellationToken cancellationToken) {
    IFlurlRequest request = url.WithTimeout(_timeout).AllowHttpStatus(304, 404);
    if (etag is not null) {
      request = request.WithHeader("If-None-Match", etag);
    }

    if (lastModified is not null) {
      request = request.WithHeader("If-Modified-Since", lastModified);
    }

    using IFlurlResponse response = await request.GetAsync(cancellationToken: cancellationToken);
    string? Header(string name) =>
        response.Headers.TryGetFirst(name, out string? value) ? value : null;

    return response.StatusCode == 304
        ? new CatalogResponse(304, null, Header("ETag"), Header("Last-Modified"))
        : new CatalogResponse(
            response.StatusCode, await response.GetStringAsync(), Header("ETag"),
            Header("Last-Modified"));
  }

  private static string? String(JsonElement element, string name) =>
      element.ValueKind == JsonValueKind.Object
          && element.TryGetProperty(name, out JsonElement value)
          && value.ValueKind == JsonValueKind.String
          ? value.GetString()
          : null;

  private static int Number(JsonElement element, string name) =>
      element.TryGetProperty(name, out JsonElement value)
          && value.ValueKind == JsonValueKind.Number
          && value.TryGetDouble(out double number)
          ? (int)number
          : 0;

  /// A count of a mod, such as its "stars" or its "downloads": a non-negative integer, or null
  /// when it is missing, or is negative, has a fraction or is not a number, which is read as if
  /// it were missing (prot/lip-catalog.7.scd, "Members").
  private static long? Count(JsonElement element, string name) =>
      element.TryGetProperty(name, out JsonElement value) ? CatalogCount.Of(value) : null;

  private static DateTimeOffset? Time(JsonElement element, string name) =>
      DateTimeOffset.TryParse(
          String(element, name), CultureInfo.InvariantCulture,
          DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
          out DateTimeOffset time)
          ? time
          : null;

  /// The kinds of a mod of index.json: the known ones of "kinds", each once, in the order of
  /// CatalogQuery.Categories, a modpack only a modpack; "library" as well for a package of the
  /// transitional rule of "@library" (DependencyKinds.HasLibrary); without any but "library", a
  /// mod too (prot/lip-catalog.7.scd, "Members").
  private static List<string> KindsOf(string id, List<string> kinds) {
    bool library = kinds.Contains("library") || DependencyKinds.HasLibrary(id, []);
    List<string> known = [
      .. CatalogQuery.Categories.Select(c => c.Id)
          .Where(kind => kind == "library" ? library : kinds.Contains(kind)),
    ];
    if (known.Contains("modpack")) {
      return ["modpack"];
    }

    return known.Any(kind => kind != "library") ? known : ["mod", .. known];
  }

  private static List<string> Strings(JsonElement element, string name) {
    List<string> values = [];
    if (element.TryGetProperty(name, out JsonElement list)
        && list.ValueKind == JsonValueKind.Array) {
      foreach (JsonElement value in list.EnumerateArray()) {
        if (value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } s) {
          values.Add(s);
        }
      }
    }

    return values;
  }

  /// The "deps" of a mod or an entry without its virtual dependencies, which name no package,
  /// each key read as a key of a package file is (prot/lip-catalog.7.scd, "Members";
  /// prot/lip.toml.5.scd, "Keys"): a bare "LeviLamina" or "LeviLamina#lua" is
  /// "github.com/LiteLDev/LeviLamina" with that variant. Of keys that so name the same, the
  /// first in the file is kept.
  private static Dictionary<string, string> Dependencies(JsonElement element) {
    Dictionary<string, string> deps = new(StringComparer.Ordinal);
    foreach ((string key, string range) in StringMap(element, "deps")) {
      if (!DependencyKinds.IsFake(key)) {
        deps.TryAdd(PackageArguments.ExpandShorthand(key), range);
      }
    }

    return deps;
  }

  private static Dictionary<string, string> StringMap(JsonElement element, string name) {
    Dictionary<string, string> values = new(StringComparer.Ordinal);
    if (element.TryGetProperty(name, out JsonElement map)
        && map.ValueKind == JsonValueKind.Object) {
      foreach (JsonProperty property in map.EnumerateObject()) {
        if (property.Value.ValueKind == JsonValueKind.String) {
          values[property.Name] = property.Value.GetString() ?? "";
        }
      }
    }

    return values;
  }
}

/// How the mods of Resources are ordered: the orders of levimc.org/mods, in its order.
public enum CatalogSort {
  /// The order of index.json; with a search, the best match first, then that order.
  Relevance,

  /// The most popular first (CatalogPopularity), then the last updated.
  Popularity,

  /// The last updated first, then the most popular.
  Updated,

  /// The last created first, then the most popular.
  Newest,
}

/// How popular the mods of the catalogue are, as every client of the catalogue tells it.
///
/// Among the N mods of index.json, a mod has k mods above it: the more of how many mods have
/// more stars and how many have more downloads (a mod whose downloads index.json does not
/// count has none). Its percentile is k / N, from 0 for a mod that none is above. Its heat is
/// the geometric mean of the stars and of the downloads that are k-th among those of every
/// mod, each sorted from the most: round(sqrt((S[k] + 1) * (D[k] + 1))) - 1, rounded half
/// away from zero. So heat never goes up with k, and is never above that of the mod itself.
public static class CatalogPopularity {
  /// Where a mod ranks: how many mods are above it, its percentile and its heat.
  public readonly record struct Rank(int Above, double Percentile, long Heat);

  /// The rank of each mod among mods, given by their stars and their downloads (null for not
  /// counted), in their order. Stars and downloads below 0 count as 0, as reading index.json
  /// leaves them (prot/lip-catalog.7.scd, "Members").
  public static IReadOnlyList<Rank> Ranks(IReadOnlyList<(long Stars, long? Downloads)> mods) {
    long[] own = [.. mods.Select(mod => Math.Max(mod.Stars, 0))];
    long[] counts = [.. mods.Select(mod => Math.Max(mod.Downloads ?? 0, 0))];
    long[] stars = [.. own.OrderDescending()];
    long[] downloads = [.. counts.OrderDescending()];
    return [
      .. mods.Select((_, i) => {
        int k = Math.Max(Above(stars, own[i]), Above(downloads, counts[i]));
        double mean = Math.Sqrt(((double)stars[k] + 1.0) * ((double)downloads[k] + 1.0));
        return new Rank(
            k, (double)k / mods.Count, (long)Math.Round(mean, MidpointRounding.AwayFromZero) - 1);
      }),
    ];
  }

  /// The mods of the catalogue, in their order, each with its percentile and its heat among
  /// them.
  public static IReadOnlyList<CatalogMod> Ranked(IReadOnlyList<CatalogMod> mods) {
    IReadOnlyList<Rank> ranks = Ranks([.. mods.Select(mod => (mod.Stars, mod.Downloads))]);
    return [
      .. mods.Select((mod, i) => mod with {
        Percentile = ranks[i].Percentile, Heat = ranks[i].Heat,
      }),
    ];
  }

  /// How many of values, ordered from the highest, are higher than value.
  private static int Above(long[] values, long value) {
    int low = 0;
    int high = values.Length;
    while (low < high) {
      int middle = (low + high) / 2;
      if (values[middle] > value) {
        low = middle + 1;
      } else {
        high = middle;
      }
    }

    return low;
  }
}

/// The versions of the game and of LeviLamina that a workspace has; null for what it lacks.
public sealed record CatalogWorkspace(string? Game, string? Loader) {
  /// What the installed packages of a workspace (LipClient.ListPackages) say.
  public static CatalogWorkspace Of(IEnumerable<InstalledPackage> packages) {
    string? game = null;
    string? loader = null;
    foreach (InstalledPackage package in packages) {
      string id = package.Identity.Split('#')[0];
      if (BedrockServer.IsRepository(id)) {
        game ??= package.Version;
      } else if (GameSetup.IsLoaderRepository(id)) {
        loader ??= package.Version;
      }
    }

    return new CatalogWorkspace(game, loader);
  }
}

/// Whether the versions of a mod of the catalogue fit a workspace. This is what the catalogue
/// tells before anything is installed; lip install decides.
public static class CatalogCompatibility {
  /// The platform of every environment (prot/lip.1.scd, "Environment"): an entry for another
  /// platform is never installed. An entry that names no platform is taken to be for it.
  public const string Platform = "win-x64";

  /// Whether an entry is one that lip can install for a server.
  internal static bool IsForServer(CatalogBuild build) =>
      build.Side == "server" && (build.Platform.Length == 0 || build.Platform == Platform);

  /// Whether a variant of a version of a mod fits the game and the LeviLamina of a workspace.
  /// The version must have an entry of the variant for a server, and in one such entry, of
  /// the platform of lip, every range of a dependency on LeviLamina or on the game must
  /// contain the installed version of it. When the catalogue says which games the version runs
  /// on as a server ("games"), derived along all of its dependencies, the game must be one of
  /// them instead of being in the ranges of its own dependencies on the game. So a variant that depends on neither fits any
  /// workspace, and one that depends on LeviLamina fits no workspace without LeviLamina. A
  /// version whose variants the file does not list fits, and a range that lip cannot read
  /// rules nothing out.
  public static bool IsCompatible(
      CatalogVersion version, string variant, CatalogWorkspace workspace) {
    if (!version.Variants.Contains(variant)) {
      return false;
    }

    // The versions of the game that the catalogue derived along every dependency, when it
    // says them, rule on the game; the dependencies of the version itself on the server source
    // only when it does not.
    if (version.ServerGames is { } games && !RunsOn(games, workspace.Game)) {
      return false;
    }

    if (!version.ListsVariants) {
      return true;
    }

    return version.ServerBuilds(variant).Where(IsForServer).Any(
        build => build.Dependencies.All(dependency => {
          string id = dependency.Key.Split('#')[0];
          return GameSetup.IsLoaderRepository(id) ? Contains(dependency.Value, workspace.Loader)
              : !BedrockServer.IsRepository(id) || version.ServerGames is not null
                  || Contains(dependency.Value, workspace.Game);
        }));
  }

  /// Whether a game version, such as 1.21.50 or 1.21.50-patch.1, is one of games, a.b.c each;
  /// false for no game.
  private static bool RunsOn(IReadOnlyList<string> games, string? game) {
    if (game is null
        || !SemVersion.TryParse(game, SemVersionStyles.Any, out SemVersion? version)) {
      return false;
    }

    string release = $"{version.Major}.{version.Minor}.{version.Patch}";
    return games.Contains(release, StringComparer.Ordinal);
  }

  /// Whether an entry for a server of a variant of a version of the mod depends on
  /// LeviLamina: what to tell the user when no version fits.
  public static bool NeedsLoader(CatalogDetail detail, string variant) =>
      detail.Versions.Any(version => version.ServerBuilds(variant).Any(
          build => build.Dependencies.Keys.Any(
              id => GameSetup.IsLoaderRepository(id.Split('#')[0]))));

  /// The versions of a mod that fit a workspace in a variant, in the order of the file, which
  /// lists the newest first.
  public static IReadOnlyList<CatalogVersion> Versions(
      CatalogDetail detail, string variant, CatalogWorkspace workspace) =>
      [.. detail.Versions.Where(version => IsCompatible(version, variant, workspace))];

  /// Whether a range contains an installed version; false for nothing installed.
  private static bool Contains(string range, string? installed) {
    if (installed is null) {
      return false;
    }

    return !VersionRange.TryParse(range, out VersionRange? parsed)
        || !SemVersion.TryParse(installed, SemVersionStyles.Any, out SemVersion? version)
        || parsed!.IsSatisfiedBy(version);
  }
}

/// Which versions of LeviLamina are for which versions of the game, as the file of LeviLamina in
/// the catalogue tells (prot/lip-catalog.7.scd, "Compatibility of the server"): a version of
/// LeviLamina is for the versions of the game that the range of its dependency on the game
/// contains, in an entry for a server of the platform of lip.
public sealed class LoaderSupport {
  // The versions of LeviLamina that are for a version of the game, those that are not
  // prereleases first, each in the order of the file, which lists the newest first, each with
  // the ranges of the game that it is for.
  private readonly List<(string Version, bool Prerelease, List<VersionRange> Games)> _versions;

  /// loader is the file of LeviLamina (GameSetup.LoaderRepository) in the catalogue.
  public LoaderSupport(CatalogDetail loader) {
    List<(string Version, bool Prerelease, List<VersionRange> Games)> found = [];
    foreach (CatalogVersion version in loader.Versions) {
      List<VersionRange> games = [];
      foreach (CatalogBuild build in version.Builds.Where(CatalogCompatibility.IsForServer)) {
        foreach (KeyValuePair<string, string> dependency in build.Dependencies) {
          if (BedrockServer.IsRepository(dependency.Key.Split('#')[0])
              && VersionRange.TryParse(dependency.Value, out VersionRange? range)) {
            games.Add(range!);
          }
        }
      }

      if (games.Count > 0) {
        found.Add((version.Version, version.Prerelease, games));
      }
    }

    // OrderBy is stable: each kind stays in the order of the file.
    _versions = [.. found.OrderBy(version => version.Prerelease ? 1 : 0)];
  }

  /// The versions of LeviLamina that are for some version of the game, those that are not
  /// prereleases first, each in the order of the file.
  public IReadOnlyList<string> Versions => [.. _versions.Select(version => version.Version)];

  /// Whether a version of LeviLamina, as the file writes it, is for a version of the game.
  public bool IsFor(string loader, SemVersion game) =>
      _versions.Any(version => version.Version == loader
          && version.Games.Any(range => range.IsSatisfiedBy(game)));

  /// The versions of LeviLamina for a version of the game: those that are not prereleases
  /// first, each in the order of the file.
  public IReadOnlyList<string> VersionsFor(SemVersion game) => [
    .. _versions.Where(version => version.Games.Any(range => range.IsSatisfiedBy(game)))
        .Select(version => version.Version),
  ];

  /// The loader for a version of the game: the newest version of LeviLamina for it, or null
  /// when there is none. Prereleases of LeviLamina do not count, unless no other version is
  /// for the game: then the newest prerelease is the answer.
  public string? VersionFor(SemVersion game) => VersionsFor(game).FirstOrDefault();

  /// The same for a version of the game as text; null for what is not a version.
  public string? VersionFor(string game) =>
      SemVersion.TryParse(game, SemVersionStyles.Any, out SemVersion? version)
          ? VersionFor(version)
          : null;

  /// Whether a version of the game has a version of LeviLamina.
  public bool Supports(SemVersion game) => VersionFor(game) is not null;

  /// The same for a version of the game as text.
  public bool Supports(string game) => VersionFor(game) is not null;
}

/// Which mods of the catalogue to select: those that have an entry for Side (when not null),
/// carry every tag of IncludeTags and none of ExcludeTags (tags as CatalogQuery.DisplayTags gives
/// them), and run on one of GameVersions (when there are any).
public sealed record CatalogFilter(
    string? Side,
    IReadOnlyCollection<string> IncludeTags,
    IReadOnlyCollection<string> ExcludeTags,
    IReadOnlyCollection<string> GameVersions) {
  /// The license families (CatalogQuery.LicenseFamily) a mod must be under one of, when any.
  public IReadOnlyCollection<string> Licenses { get; init; } = [];

  /// The ids (CatalogQuery.DependencyKey) of the packages that the latest version of a mod must
  /// depend on, every one of them.
  public IReadOnlyCollection<string> IncludeDependencies { get; init; } = [];

  /// The ids of the packages that the latest version of a mod must not depend on.
  public IReadOnlyCollection<string> ExcludeDependencies { get; init; } = [];

  /// The categories (CatalogQuery.CategoriesOf) a mod must have one of, when any.
  public IReadOnlyCollection<string> Categories { get; init; } = [];

  public static CatalogFilter For(string? side) => new(side, [], [], []);

  public bool Matches(CatalogMod mod) {
    if (Side is not null && !mod.RunsOn(Side)) {
      return false;
    }

    if (GameVersions.Count > 0 && !mod.GameVersions.Any(GameVersions.Contains)) {
      return false;
    }

    if (Categories.Count > 0 && !CatalogQuery.CategoriesOf(mod).Any(Categories.Contains)) {
      return false;
    }

    if (Licenses.Count > 0 && !Licenses.Contains(CatalogQuery.LicenseFamily(mod))) {
      return false;
    }

    if (IncludeDependencies.Count > 0 || ExcludeDependencies.Count > 0) {
      HashSet<string> dependencies = [.. mod.Dependencies.Keys.Select(CatalogQuery.DependencyKey)];
      if (!IncludeDependencies.All(dependencies.Contains)
          || ExcludeDependencies.Any(dependencies.Contains)) {
        return false;
      }
    }

    if (IncludeTags.Count == 0 && ExcludeTags.Count == 0) {
      return true;
    }

    IReadOnlyList<string> tags = CatalogQuery.DisplayTags(mod);
    return IncludeTags.All(tags.Contains) && !ExcludeTags.Any(tags.Contains);
  }
}

/// A tag that groups other tags, as levimc.org/mods lists them first, with its names in English,
/// in Simplified Chinese and in Traditional Chinese.
public sealed record FeaturedTag(
    string Id, string Label, string ZhHans, string ZhHant, IReadOnlyList<string> Aliases);

/// Searching, filtering and ordering the mods of the catalogue, as levimc.org/mods does.
public static class CatalogQuery {
  /// The featured tags of levimc.org/mods, in its order, with the tags that count as each:
  /// Modrinth's mod categories, with its ids and in its order
  /// (https://api.modrinth.com/v2/tag/category, project_type "mod"). The aliases are tags mods
  /// already use, the former featured tags (visual, teleport, anticheat, bugfix, protocol) among
  /// them, so that older manifests still group.
  public static IReadOnlyList<FeaturedTag> FeaturedTags { get; } = [
    new("adventure", "Adventure", "冒险", "冒險", []),
    new("cursed", "Cursed", "奇奇怪怪", "奇奇怪怪", []),
    new("decoration", "Decoration", "装饰", "裝飾", []),
    new("economy", "Economy", "经济", "經濟", ["money"]),
    new("equipment", "Equipment", "装备", "裝備", []),
    new("food", "Food", "食物", "食物", []),
    new("game-mechanics", "Game mechanics", "游戏机制", "遊戲機制", ["gameplay", "vanilla-plus", "achievement"]),
    new("library", "Library", "库", "庫",
        ["api", "modapi", "nativeapi", "event", "export", "form", "pland:library"]),
    new("magic", "Magic", "魔法", "魔法", []),
    new("management", "Management", "管理", "管理",
        ["backup", "ban", "whitelist", "login", "command", "land", "checkbag", "anticheat",
          "antixray"]),
    new("minigame", "Minigame", "小游戏", "小遊戲", []),
    new("mobs", "Mobs", "生物", "生物", []),
    new("optimization", "Optimization", "优化", "優化", ["performance", "cleaner"]),
    new("social", "Social", "社交", "社交", ["chat"]),
    new("storage", "Storage", "存储", "儲存", []),
    new("technology", "Technology", "科技", "科技", ["redstone", "piston", "automation"]),
    new("transportation", "Transportation", "交通运输", "交通運輸", ["teleport", "tp", "waystones"]),
    new("utility", "Utility", "实用", "實用",
        ["tools", "essential", "inventory", "waila", "info-display", "tooltip", "recipe-viewer",
          "item-list", "visual", "hud", "sidebar", "shader", "replay", "recording", "bugfix",
          "fix", "protocol", "multiversion"]),
    new("worldgen", "World generation", "世界生成", "世界生成", ["terrain", "biome"]),
  ];

  private static readonly Dictionary<string, FeaturedTag> _featured = FeaturedTags
      .SelectMany(tag => tag.Aliases.Append(tag.Id).Select(alias => (alias, tag)))
      .ToDictionary(pair => pair.alias, pair => pair.tag, StringComparer.Ordinal);

  // Tags nearly every mod carries, or that say what the side and the platform already do.
  private static readonly HashSet<string> _hidden = new(StringComparer.Ordinal) {
    "levilamina", "ll", "mod", "plugin", "native", "client", "server", "minecraft-bedrock",
  };

  /// The tags of a mod as they are shown and filtered: lower case, without the hidden ones, a
  /// tag of a featured group replaced by the id of the group, each once.
  public static IReadOnlyList<string> DisplayTags(CatalogMod mod) {
    List<string> tags = [];
    foreach (string raw in mod.Tags) {
      string tag = raw.Trim().ToLowerInvariant();
      if (tag.Length == 0 || _hidden.Contains(tag)
          || (!_featured.ContainsKey(tag)
              && (tag.StartsWith("platform:", StringComparison.Ordinal)
                  || tag.StartsWith("type:", StringComparison.Ordinal)))) {
        continue;
      }

      string shown = _featured.TryGetValue(tag, out FeaturedTag? group) ? group.Id : tag;
      if (!tags.Contains(shown)) {
        tags.Add(shown);
      }
    }

    return tags;
  }

  /// The label of a tag as DisplayTags gives it.
  public static string Label(string tag) =>
      _featured.TryGetValue(tag, out FeaturedTag? group) ? group.Label : tag;

  /// The categories of levimc.org/mods, in its order, with their labels: mod, modpack, addon
  /// (behavior or resource packs), world and library (a prerequisite library)
  /// (CatalogMod.Kinds).
  public static IReadOnlyList<(string Id, string Label)> Categories { get; } = [
    ("mod", "Mods"),
    ("modpack", "Modpacks"),
    ("addon", "Add-ons"),
    ("world", "Worlds"),
    ("library", "Libraries"),
  ];

  /// The ids of the categories of a mod (Categories): its kinds, else a mod.
  public static IReadOnlyList<string> CategoriesOf(CatalogMod mod) =>
      mod.Kinds.Count > 0 ? mod.Kinds : ["mod"];

  /// The id of the first category of a mod (CategoriesOf).
  public static string Category(CatalogMod mod) => CategoriesOf(mod)[0];

  /// The license families of levimc.org/mods, in its order, with their labels.
  public static IReadOnlyList<(string Id, string Label)> LicenseFamilies { get; } = [
    ("permissive", "Permissive"),
    ("weak-copyleft", "Weak copyleft"),
    ("copyleft", "Copyleft"),
    ("other", "Other"),
    ("none", "No license"),
  ];

  // Licenses GitHub cannot tell, read from the license files of the repositories, by
  // lower-case owner/repo, as levimc.org/mods overrides them.
  private static readonly Dictionary<string, string> _licenseOverrides = new(StringComparer.Ordinal) {
    ["copper-lamp/bschat"] = "AGPL-3.0",
    ["ieckseyr/hologramlib"] = "MIT",
  };

  /// The SPDX id of the license of a mod as levimc.org/mods shows it, or null without one.
  public static string? LicenseOf(CatalogMod mod) {
    string[] parts = mod.Id.ToLowerInvariant().Split('/');
    return parts.Length >= 2
        && _licenseOverrides.TryGetValue($"{parts[^2]}/{parts[^1]}", out string? license)
        ? license
        : mod.License is { Length: > 0 } ? mod.License : null;
  }

  /// The id of the license family of a mod (LicenseFamilies).
  public static string LicenseFamily(CatalogMod mod) {
    if (LicenseOf(mod) is not { } license) {
      return "none";
    }

    string id = license.ToUpperInvariant();
    if (id is "MIT" or "APACHE-2.0" or "ISC" or "ZLIB" or "CC0-1.0" or "UNLICENSE" or "0BSD"
        || id.StartsWith("BSD-", StringComparison.Ordinal)) {
      return "permissive";
    }

    if (id is "MPL-2.0" or "EPL-2.0" || id.StartsWith("LGPL-", StringComparison.Ordinal)) {
      return "weak-copyleft";
    }

    return id.StartsWith("GPL-", StringComparison.Ordinal)
        || id.StartsWith("AGPL-", StringComparison.Ordinal)
        ? "copyleft"
        : "other";
  }

  /// What dependencies are compared by: the id of the package, in lower case, without a variant.
  public static string DependencyKey(string id) => id.Split('#')[0].ToLowerInvariant();

  /// Whether a tag, as DisplayTags gives it, is a featured tag.
  public static bool IsFeatured(string tag) => _featured.ContainsKey(tag);

  /// The label of a category, by its id; the id for what is none.
  public static string CategoryLabel(string category) {
    foreach ((string id, string label) in Categories) {
      if (id == category) {
        return label;
      }
    }

    return category;
  }

  /// The label of a license family, by its id; the id for what is none.
  public static string LicenseFamilyLabel(string family) {
    foreach ((string id, string label) in LicenseFamilies) {
      if (id == family) {
        return label;
      }
    }

    return family;
  }

  /// The mods of the catalogue that the filter selects and that match the search, ordered by
  /// sort (CatalogSort). What the orders leave equal is in the order of index.json, then
  /// ordered by the id in lower case.
  public static IReadOnlyList<CatalogMod> Select(
      CatalogIndex index, string search, CatalogFilter filter, CatalogSort sort) {
    IReadOnlyDictionary<CatalogMod, int>? scores = Scores(index, search);
    List<(CatalogMod Mod, int Order, int Score)> matches = [];
    for (int i = 0; i < index.Mods.Count; i++) {
      CatalogMod mod = index.Mods[i];
      int score = 0;
      if ((scores is null || scores.TryGetValue(mod, out score)) && filter.Matches(mod)) {
        matches.Add((mod, i, score));
      }
    }

    IOrderedEnumerable<(CatalogMod Mod, int Order, int Score)> ordered = sort switch {
      CatalogSort.Popularity => matches.OrderBy(m => m.Mod.Percentile)
          .ThenByDescending(m => m.Mod.Updated),
      CatalogSort.Updated => matches.OrderByDescending(m => m.Mod.Updated)
          .ThenBy(m => m.Mod.Percentile),
      CatalogSort.Newest => matches.OrderByDescending(m => m.Mod.Created)
          .ThenBy(m => m.Mod.Percentile),
      _ => matches.OrderByDescending(m => m.Score).ThenBy(m => m.Order),
    };
    return [
      .. ordered.ThenBy(m => m.Mod.Id.ToLowerInvariant(), StringComparer.Ordinal)
          .Select(m => m.Mod),
    ];
  }

  /// The projects of CurseForge that were read for a search, in the order of CurseForge, that
  /// the filter selects. CurseForge matched them to the search.
  public static IReadOnlyList<CatalogMod> Select(CurseForgeListing listing, CatalogFilter filter) =>
      [.. listing.Mods.Where(filter.Matches)];

  /// How well each mod of the catalogue that matches a search does, the higher the better, as
  /// levimc.org/mods scores it; null for an empty search.
  ///
  /// The search, in lower case, is split into words at white space and at , ， 、. A mod
  /// matches when every word is found in one of its fields: its name, weighing 3; the path of
  /// its id after the host and its owner, 2; the names of its featured tags in every language
  /// and its tags, 2; its description, 1. A word adds the weight of each field it is found in
  /// times how well: 3 as a whole word, 2 at the start of a word, 1 anywhere (a word being a
  /// run of letters and digits). A mod whose name is the whole search gets 100 more.
  public static IReadOnlyDictionary<CatalogMod, int>? Scores(CatalogIndex index, string search) {
    string query = search.Trim().ToLowerInvariant();
    if (query.Length == 0) {
      return null;
    }

    string[] words = [
      .. query.Split([',', '，', '、'])
          .SelectMany(part => part.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
          .Distinct(StringComparer.Ordinal),
    ];
    Dictionary<CatalogMod, int> scores = new(ReferenceEqualityComparer.Instance);
    foreach (CatalogMod mod in index.Mods) {
      (string Text, int Weight)[] fields = SearchFields(mod);
      int total = 0;
      bool all = true;
      foreach (string word in words) {
        int score = fields.Sum(field => field.Weight * MatchQuality(field.Text, word));
        if (score == 0) {
          all = false;
          break;
        }

        total += score;
      }

      if (all) {
        scores[mod] = total + (fields[0].Text == query ? 100 : 0);
      }
    }

    return scores;
  }

  /// The fields that a search finds a mod by, in lower case, with their weights (Scores).
  private static (string Text, int Weight)[] SearchFields(CatalogMod mod) {
    string path = string.Join(' ', mod.Id.Split('/').Skip(1));
    IEnumerable<string> labels = DisplayTags(mod)
        .Where(_featured.ContainsKey)
        .Select(tag => _featured[tag])
        .SelectMany(tag => (string[])[tag.Label, tag.ZhHans, tag.ZhHant]);
    IEnumerable<string> tags = mod.Tags
        .Select(tag => tag.Trim().ToLowerInvariant())
        .Where(tag => tag.Length > 0 && !_hidden.Contains(tag)
            && !tag.StartsWith("platform:", StringComparison.Ordinal)
            && !tag.StartsWith("type:", StringComparison.Ordinal));
    return [
      (mod.Name.ToLowerInvariant(), 3),
      ($"{path} {mod.Owner}".ToLowerInvariant(), 2),
      (string.Join(' ', labels.Concat(tags).Distinct(StringComparer.Ordinal)).ToLowerInvariant(), 2),
      (mod.Description.ToLowerInvariant(), 1),
    ];
  }

  /// How well a word is found in a text: 3 as a whole word, 2 at the start of a word, 1
  /// anywhere, 0 not at all.
  private static int MatchQuality(string text, string word) {
    int best = 0;
    for (int at = text.IndexOf(word, StringComparison.Ordinal); at >= 0;
        at = text.IndexOf(word, at + 1, StringComparison.Ordinal)) {
      bool start = at == 0 || !IsWordChar(text[at - 1]);
      bool end = at + word.Length >= text.Length || !IsWordChar(text[at + word.Length]);
      best = Math.Max(best, start ? (end ? 3 : 2) : 1);
      if (best == 3) {
        break;
      }
    }

    return best;
  }

  /// Whether a character is a letter or a digit of any kind.
  private static bool IsWordChar(char c) => char.GetUnicodeCategory(c) switch {
    UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter
        or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter
        or UnicodeCategory.OtherLetter or UnicodeCategory.DecimalDigitNumber
        or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber => true,
    _ => false,
  };
}
