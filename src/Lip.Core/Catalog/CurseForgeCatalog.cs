using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Flurl.Http;
using Lip.Core.Mcmod;
using Semver;

namespace Lip.Core.Catalog;

/// What was read of CurseForge for the Marketplace: the projects that it shows, in the order
/// CurseForge gave them, each with its rank percentile when they are ordered by popularity;
/// whether every project of the order was read; the rank percentile of the first one that is
/// not; and the earliest date by which the order went, of the projects read.
public sealed record CurseForgeListing(
    IReadOnlyList<CatalogMod> Mods, bool Exhausted, double Next, DateTimeOffset? Last) {
  /// Nothing read yet.
  public static CurseForgeListing Empty { get; } = new([], false, 0, null);
}

/// The projects of CurseForge that one search of the Marketplace lists, in one order, read a
/// page of the search API at a time (protocol/lip-tui.md, "CurseForge"). A project is listed
/// when it is of a class whose content a server uses (CurseForgeCatalogClient.Classes) and
/// one of its latest files is installable (protocol/lip-package.md, "CurseForge").
public sealed class CurseForgeFeed {
  /// How many projects a page of the search API has at most.
  public const int PageSize = 50;

  /// How many projects the search API gives at most, from the first.
  public const int Limit = 10000;

  private readonly CurseForgeCatalogClient _client;
  private readonly string _search;
  private readonly CatalogSort _sort;
  private readonly Lock _gate = new();
  private Task? _reading;
  private readonly List<CatalogMod> _mods = [];
  private int _read;
  private int _total = -1;
  private DateTimeOffset? _last;

  internal CurseForgeFeed(CurseForgeCatalogClient client, string search, CatalogSort sort) {
    _client = client;
    _search = search;
    _sort = sort;
  }

  /// What was read.
  public CurseForgeListing Listing {
    get {
      lock (_gate) {
        int total = Math.Min(_total, Limit);
        bool exhausted = _total >= 0 && _read >= total;
        return new CurseForgeListing(
            [.. _mods], exhausted, _total > 0 ? (double)_read / _total : 0, _last);
      }
    }
  }

  /// Whether a page is being read.
  public bool Reading {
    get {
      lock (_gate) {
        return _reading is { IsCompleted: false };
      }
    }
  }

  /// Reads the next page, unless every one was; a call while a page is read waits for that
  /// one. Throws CatalogUnavailableException when the page cannot be read, which reads it
  /// again on the next call.
  public Task ReadNext(CancellationToken cancellationToken = default) {
    Task reading;
    lock (_gate) {
      if (_reading is not { IsCompleted: false }) {
        _reading = Read();
      }

      reading = _reading;
    }

    return reading.WaitAsync(cancellationToken);
  }

  private async Task Read() {
    int index;
    lock (_gate) {
      if (_total >= 0 && _read >= Math.Min(_total, Limit)) {
        return;
      }

      index = _read;
    }

    IReadOnlySet<int> classes = await _client.Classes();
    using JsonDocument document = await _client.Read(PageUrl(index));
    JsonElement root = document.RootElement;
    if (root.ValueKind != JsonValueKind.Object
        || !root.TryGetProperty("data", out JsonElement data)
        || data.ValueKind != JsonValueKind.Array) {
      throw new CatalogUnavailableException("CurseForge answered a search in a form lip does not read.");
    }

    int count = data.GetArrayLength();
    int total = root.TryGetProperty("pagination", out JsonElement pagination)
        && pagination.ValueKind == JsonValueKind.Object
        && pagination.TryGetProperty("totalCount", out JsonElement t)
        && t.ValueKind == JsonValueKind.Number && t.TryGetInt32(out int n) && n >= 0
        ? n
        : index + count;
    // A short page is the last one, whatever the total says.
    if (count < PageSize) {
      total = index + count;
    }

    List<CatalogMod> mods = [];
    DateTimeOffset? last = null;
    int position = index;
    foreach (JsonElement project in data.EnumerateArray()) {
      if (CurseForgeCatalogClient.Project(project, classes) is { } mod) {
        mods.Add(mod with {
          RankPercentile = _sort is CatalogSort.Updated or CatalogSort.Newest
              ? 0
              : (double)position / Math.Max(1, total),
        });
      }

      DateTimeOffset? date = _sort == CatalogSort.Newest
          ? CurseForgeCatalogClient.Time(project, "dateCreated")
          : CurseForgeCatalogClient.Time(project, "dateModified");
      if (date is { } d && (last is null || d < last)) {
        last = d;
      }

      position++;
    }

    lock (_gate) {
      _mods.AddRange(mods);
      _read = index + count;
      _total = total;
      if (last is { } l && (_last is null || l < _last)) {
        _last = l;
      }
    }
  }

  private string PageUrl(int index) {
    int field = _sort switch {
      CatalogSort.Updated => 3,
      CatalogSort.Newest => 11,
      _ => 2,
    };
    string url = $"{CurseForge.ApiUrl}/mods/search?gameId={CurseForge.BedrockGameId}"
        + $"&sortField={field}&sortOrder=desc&index={index}&pageSize={PageSize}";
    return _search.Length == 0 ? url : url + "&searchFilter=" + Uri.EscapeDataString(_search);
  }
}

/// Reads CurseForge for the Marketplace (protocol/lip-tui.md, "CurseForge") with the API key of
/// this build, and keeps nothing on disk. A feed of a search in an order is kept for ten
/// minutes (ModCatalogClient.StaleAfter), and so are the classes of Minecraft Bedrock and the
/// files of the projects.
///
/// get reads the text at a URL of the API: an HTTPS GET with the API key when not given, and
/// none when this build has no key (Available). clock tells the time in milliseconds. A client
/// that is not enabled reads nothing.
public sealed partial class CurseForgeCatalogClient(
    Func<string, CancellationToken, Task<string>>? get = null,
    Func<long>? clock = null,
    bool enabled = true) {
  /// The slugs of the classes of Minecraft Bedrock whose content a server uses.
  public static IReadOnlyList<string> ClassSlugs { get; } =
      ["addons", "maps", "worlds", "texture-packs", "scripts"];

  private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(20);
  private static readonly string[] _types = [".mcaddon", ".mcpack", ".mcworld"];

  private readonly Func<string, CancellationToken, Task<string>>? _get = get;
  private readonly Func<long> _clock = clock ?? (() => Environment.TickCount64);
  private readonly Lock _gate = new();
  private readonly Dictionary<(string, CatalogSort), (CurseForgeFeed Feed, long At)> _feeds = [];
  private readonly Dictionary<string, (Task<CatalogDetail> Task, long At)> _details =
      new(StringComparer.OrdinalIgnoreCase);
  private (Task<IReadOnlySet<int>> Task, long At)? _classes;

  /// Whether CurseForge can be read: not by a build without an API key.
  public bool Available => enabled && (_get is not null || CurseForgeApiKey.Value.Length > 0);

  /// Whether an id is that of a project of CurseForge.
  public static bool IsProject(string id) => CurseForge.IsRepository(id.Split('#')[0]);

  /// The feed of a search in an order; Relevance and Popularity read the same one.
  public CurseForgeFeed Feed(string search, CatalogSort sort) {
    search = search.Trim();
    if (sort == CatalogSort.Relevance) {
      sort = CatalogSort.Popularity;
    }

    lock (_gate) {
      if (_feeds.TryGetValue((search, sort), out var kept) && Fresh(kept.At)) {
        return kept.Feed;
      }

      foreach (var stale in _feeds.Where(pair => !Fresh(pair.Value.At)).ToList()) {
        _feeds.Remove(stale.Key);
      }

      CurseForgeFeed feed = new(this, search, sort);
      _feeds[(search, sort)] = (feed, _clock());
      return feed;
    }
  }

  /// The ids of the classes of Minecraft Bedrock whose content a server uses.
  internal Task<IReadOnlySet<int>> Classes() {
    lock (_gate) {
      if (_classes is { } kept && Fresh(kept.At) && !kept.Task.IsFaulted
          && !kept.Task.IsCanceled) {
        return kept.Task;
      }

      Task<IReadOnlySet<int>> task = ReadClasses();
      _classes = (task, _clock());
      return task;
    }
  }

  private async Task<IReadOnlySet<int>> ReadClasses() {
    using JsonDocument document = await Read(
        $"{CurseForge.ApiUrl}/categories?gameId={CurseForge.BedrockGameId}&classesOnly=true");
    HashSet<int> classes = [];
    if (document.RootElement.ValueKind == JsonValueKind.Object
        && document.RootElement.TryGetProperty("data", out JsonElement data)
        && data.ValueKind == JsonValueKind.Array) {
      foreach (JsonElement category in data.EnumerateArray()) {
        if (String(category, "slug") is { } slug
            && ClassSlugs.Contains(slug, StringComparer.OrdinalIgnoreCase)
            && category.TryGetProperty("id", out JsonElement id)
            && id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out int number)) {
          classes.Add(number);
        }
      }
    }

    return classes;
  }

  /// The file of a project as the Marketplace shows it: its installable files as versions,
  /// each with one entry of the default variant for a server, as its package file has it
  /// (protocol/lip-package.md, "CurseForge"); and its description as its README.
  public Task<CatalogDetail> GetDetail(string id, CancellationToken cancellationToken = default) {
    string key = id.Split('#')[0];
    Task<CatalogDetail> task;
    lock (_gate) {
      if (_details.TryGetValue(key, out var kept) && Fresh(kept.At) && !kept.Task.IsFaulted
          && !kept.Task.IsCanceled) {
        task = kept.Task;
      } else {
        task = ReadDetail(key);
        _details[key] = (task, _clock());
      }
    }

    return task.WaitAsync(cancellationToken);
  }

  private async Task<CatalogDetail> ReadDetail(string id) {
    CurseForge project;
    try {
      project = await CurseForge.Load(id, url => Text(url));
    }
    catch (ArchiveUnavailableException ex) {
      throw new CatalogUnavailableException(ex.Message, ex);
    }

    List<CatalogVersion> versions = [];
    foreach (SemVersion version in project.Versions) {
      List<CatalogBuild> builds = [];
      if (project.PackageFile(version) is { } file
          && file.TryGetProperty("variants", out JsonElement variants)
          && variants.TryGetProperty("", out JsonElement entries)) {
        foreach (JsonElement entry in entries.EnumerateArray()) {
          Dictionary<string, string> deps = new(StringComparer.Ordinal);
          if (entry.TryGetProperty("deps", out JsonElement map)) {
            foreach (JsonProperty dep in map.EnumerateObject()) {
              deps[dep.Name] = dep.Value.GetString() ?? "";
            }
          }

          builds.Add(new CatalogBuild(
              "", String(entry, "side") ?? "", String(entry, "platform") ?? "", deps));
        }
      }

      versions.Add(new CatalogVersion(
          version.ToString(), version.IsPrerelease, null, builds));
    }

    string? readme = null;
    try {
      using JsonDocument description = await Read(
          $"{CurseForge.ApiUrl}/mods/{CurseForge.ProjectId(id)}/description");
      if (description.RootElement.ValueKind == JsonValueKind.Object
          && String(description.RootElement, "data") is { Length: > 0 } html) {
        readme = PlainText(html);
      }
    }
    catch (CatalogUnavailableException) {
      // A project without a description that can be read still has its versions.
    }

    return new CatalogDetail(
        id, null, null, versions.FirstOrDefault()?.Version, versions.Count > 0 ? "" : null,
        versions, readme);
  }

  /// A project of a page of the search API as a mod of the Marketplace, or null when the
  /// Marketplace does not list it.
  internal static CatalogMod? Project(JsonElement project, IReadOnlySet<int> classes) {
    if (project.ValueKind != JsonValueKind.Object
        || !project.TryGetProperty("id", out JsonElement idElement)
        || idElement.ValueKind != JsonValueKind.Number
        || !idElement.TryGetInt64(out long id) || id <= 0
        || !project.TryGetProperty("classId", out JsonElement classElement)
        || classElement.ValueKind != JsonValueKind.Number
        || !classElement.TryGetInt32(out int classId) || !classes.Contains(classId)) {
      return null;
    }

    List<string> games = [];
    bool installable = false;
    if (project.TryGetProperty("latestFilesIndexes", out JsonElement indexes)
        && indexes.ValueKind == JsonValueKind.Array) {
      foreach (JsonElement index in indexes.EnumerateArray()) {
        if (String(index, "filename") is { } name
            && _types.Any(type => name.EndsWith(type, StringComparison.OrdinalIgnoreCase))) {
          installable = true;
          if (GameVersion(String(index, "gameVersion")) is { } game && !games.Contains(game)) {
            games.Add(game);
          }
        }
      }
    }

    if (!installable) {
      return null;
    }

    List<string> tags = [];
    if (project.TryGetProperty("categories", out JsonElement categories)
        && categories.ValueKind == JsonValueKind.Array) {
      foreach (JsonElement category in categories.EnumerateArray()) {
        if (String(category, "slug") is { Length: > 0 } slug && !tags.Contains(slug)) {
          tags.Add(slug);
        }
      }
    }

    string owner = "";
    if (project.TryGetProperty("authors", out JsonElement authors)
        && authors.ValueKind == JsonValueKind.Array && authors.GetArrayLength() > 0) {
      owner = String(authors[0], "name") ?? "";
    }

    string url = project.TryGetProperty("links", out JsonElement links)
        && String(links, "websiteUrl") is { } website
        && website.StartsWith("https://", StringComparison.Ordinal)
        ? website
        : "";
    string location = $"{CurseForge.Host}/{id}";
    return new CatalogMod(
        location,
        String(project, "name") ?? location,
        String(project, "summary") ?? "",
        owner,
        tags,
        ["server"],
        [CatalogCompatibility.Platform],
        [.. games.OrderByDescending(VersionKey, StringComparer.Ordinal)],
        new Dictionary<string, string>(),
        0,
        Time(project, "dateModified"),
        Time(project, "dateCreated"),
        0,
        url) {
      Downloads = project.TryGetProperty("downloadCount", out JsonElement downloads)
          && downloads.ValueKind == JsonValueKind.Number
          && downloads.TryGetDouble(out double count) && count >= 0
          ? (long)count
          : null,
      Source = CatalogSource.CurseForge,
    };
  }

  /// A game version of CurseForge as the catalogue names it: 1.B.C for 1.B.C, 1.B for 1.B.0,
  /// and 1.A.B for A.B and A.B.C when A is not 1 (as protocol/lip-package.md, "CurseForge",
  /// reads it); null for what is not one.
  internal static string? GameVersion(string? version) {
    if (version is null || GameVersionRegex().Match(version) is not { Success: true } match) {
      return null;
    }

    string first = match.Groups[1].Value.TrimStart('0').PadLeft(1, '0');
    string second = match.Groups[2].Value.TrimStart('0').PadLeft(1, '0');
    string third = match.Groups[3].Success
        ? match.Groups[3].Value.TrimStart('0').PadLeft(1, '0')
        : "0";
    return first == "1" ? $"1.{second}.{third}" : $"1.{first}.{second}";
  }

  private static string VersionKey(string version) =>
      string.Join('.', version.Split('.').Select(part => part.PadLeft(6, '0')));

  /// The text of HTML: its tags removed, a line break for each break and end of a block, its
  /// entities decoded, and no more than one empty line in a row.
  internal static string PlainText(string html) {
    string text = BlockEndRegex().Replace(html, "\n");
    text = TagRegex().Replace(text, "");
    text = WebUtility.HtmlDecode(text).Replace("\r", "");
    IEnumerable<string> lines = text.Split('\n').Select(line => line.Trim());
    return BlankLinesRegex().Replace(string.Join('\n', lines), "\n\n").Trim();
  }

  internal async Task<JsonDocument> Read(string url, CancellationToken cancellationToken = default) {
    string text = await Text(url, cancellationToken);
    try {
      return JsonDocument.Parse(text);
    }
    catch (JsonException ex) {
      throw new CatalogUnavailableException($"CurseForge answered {url} in a form lip does not read.", ex);
    }
  }

  private async Task<string> Text(string url, CancellationToken cancellationToken = default) {
    if (!Available) {
      throw new CatalogUnavailableException(
          "This build of lip has no CurseForge API key, so it cannot read CurseForge.");
    }

    try {
      return _get is not null
          ? await _get(url, cancellationToken)
          : await url.WithHeader("x-api-key", CurseForgeApiKey.Value).WithTimeout(_timeout)
              .GetStringAsync(cancellationToken: cancellationToken);
    }
    catch (Exception ex) when (ex is not CatalogUnavailableException
        && (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)) {
      throw new CatalogUnavailableException($"Could not read {url} of CurseForge: {ex.Message}", ex);
    }
  }

  private bool Fresh(long at) => _clock() - at <= ModCatalogClient.StaleAfter.TotalMilliseconds;

  private static string? String(JsonElement element, string name) =>
      element.ValueKind == JsonValueKind.Object
          && element.TryGetProperty(name, out JsonElement value)
          && value.ValueKind == JsonValueKind.String
          ? value.GetString()
          : null;

  internal static DateTimeOffset? Time(JsonElement element, string name) =>
      DateTimeOffset.TryParse(
          String(element, name), CultureInfo.InvariantCulture,
          DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
          out DateTimeOffset time)
          ? time
          : null;

  [GeneratedRegex(@"^([0-9]+)\.([0-9]+)(?:\.([0-9]+))?\z")]
  private static partial Regex GameVersionRegex();

  [GeneratedRegex(@"<\s*(br\s*/?|/\s*(p|div|li|h[1-6]|tr|ul|ol|table|blockquote|pre))\s*>",
      RegexOptions.IgnoreCase)]
  private static partial Regex BlockEndRegex();

  [GeneratedRegex(@"<[^>]*>")]
  private static partial Regex TagRegex();

  [GeneratedRegex(@"\n{3,}")]
  private static partial Regex BlankLinesRegex();
}
