using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Flurl.Http;
using Lip.Sdk.Catalog;
using Lip.Sdk.Host;
using CurseForgeApi = Lip.Sdk.Mcmod.CurseForge;

namespace Lip.Sdk.CurseForge;

/// Operations of the module curseforge (prot/lip-sdk.3.scd, "curseforge";
/// prot/lip-package.7.scd, "CurseForge").
public static partial class CurseForge {
  private static readonly HashSet<string> s_packMarks = [
    "b", "r", "bp", "rp", "beh", "res", "behavior", "behaviour", "behaviors", "resource",
    "resources", "pack",
  ];

  /// Opens a client of the CurseForge API with the API key that the host provides.
  public static CurseForgeClient Open(string apiKey, HostServices host) {
    ArgumentNullException.ThrowIfNull(host);
    ArgumentNullException.ThrowIfNull(host.Environment);
    string key = apiKey ?? "";
    HostEnvironment.SetCurseForgeApiKey(host.Environment, key);
    return new CurseForgeClient(key, host);
  }

  /// The package version string of a CurseForge file (fileId and releaseType).
  public static string FileVersion(long fileId, int releaseType) => releaseType switch {
    1 => string.Create(CultureInfo.InvariantCulture, $"{fileId}.0.0"),
    2 => string.Create(CultureInfo.InvariantCulture, $"{fileId}.0.0-beta"),
    _ => string.Create(CultureInfo.InvariantCulture, $"{fileId}.0.0-alpha"),
  };

  /// Groups files released together as one add-on, mapping each file id to the ids in its group.
  public static IReadOnlyDictionary<long, IReadOnlyList<long>> FileGroups(
      IReadOnlyList<CurseForgeFile> files) {
    ArgumentNullException.ThrowIfNull(files);
    int count = files.Count;
    int[] parent = [.. Enumerable.Range(0, count)];
    int Root(int i) {
      while (parent[i] != i) {
        i = parent[i] = parent[parent[i]];
      }

      return i;
    }

    string?[] bases = [.. files.Select(BaseName)];
    HashSet<string>[] games = [.. files.Select(f => new HashSet<string>(f.GameVersions, StringComparer.Ordinal))];
    for (int i = 0; i < count; i++) {
      for (int j = i + 1; j < count; j++) {
        if (ReleasedTogether(files[i], bases[i], games[i], files[j], bases[j], games[j])) {
          parent[Root(i)] = Root(j);
        }
      }
    }

    Dictionary<long, IReadOnlyList<long>> result = [];
    foreach (IGrouping<int, int> group in Enumerable.Range(0, count).GroupBy(Root)) {
      List<long> ids = [.. group.Select(i => files[i].Id).Order()];
      foreach (long id in ids) {
        result[id] = ids;
      }
    }

    return result;
  }

  private static bool ReleasedTogether(
      CurseForgeFile a, string? baseA, HashSet<string> gamesA,
      CurseForgeFile b, string? baseB, HashSet<string> gamesB) =>
      a.FileName.EndsWith(".mcpack", StringComparison.OrdinalIgnoreCase)
      && b.FileName.EndsWith(".mcpack", StringComparison.OrdinalIgnoreCase)
      && a.ReleaseType == b.ReleaseType
      && gamesA.SetEquals(gamesB)
      && (a.FileDate - b.FileDate).Duration() <= TimeSpan.FromMinutes(30)
      && baseA is not null && baseA == baseB;

  private static string? BaseName(CurseForgeFile file) {
    if (!file.FileName.EndsWith(".mcpack", StringComparison.OrdinalIgnoreCase)) {
      return null;
    }

    string stem = file.FileName[..^".mcpack".Length].ToLowerInvariant();
    string name = string.Join(' ', WordRegex().Matches(stem)
        .Select(m => m.Value)
        .Where(w => !s_packMarks.Contains(w) && !VersionWordRegex().IsMatch(w)));
    return name.Length == 0 ? null : name;
  }

  [GeneratedRegex("[a-z0-9]+")]
  private static partial Regex WordRegex();

  [GeneratedRegex(@"^v?[0-9]+\z")]
  private static partial Regex VersionWordRegex();
}

/// A client of the CurseForge API (prot/lip-sdk.3.scd, "curseforge").
public sealed class CurseForgeClient {
  private const int PageSize = 50;
  private const int MaxBrowseTotal = 10000;
  private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(20);
  private static readonly string[] s_types = [".mcaddon", ".mcpack", ".mcworld"];

  private readonly HostServices _host;
  private readonly Lock _gate = new();
  private IReadOnlySet<int>? _classes;

  internal CurseForgeClient(string apiKey, HostServices host) {
    ApiKey = apiKey;
    _host = host;
  }

  public string ApiKey { get; }

  /// Lists the package versions of curseforge.com/&lt;project&gt; (prot/lip-package.7.scd,
  /// "CurseForge").
  public async Task<IReadOnlyList<string>> PackagesAsync(
      long project,
      CancellationToken cancellationToken = default) {
    if (project <= 0) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument, $"'{project}' is not a valid CurseForge project id.");
    }

    string location = $"{CurseForgeApi.Host}/{project}";
    CurseForgeApi loaded = await CurseForgeApi.Load(
        location, url => ReadTextAsync(url, cancellationToken));
    return [.. loaded.Versions.Select(v => v.ToString())];
  }

  /// Browses CurseForge projects in pages of 50, up to 10000 (prot/lip-tui.1.scd, "CurseForge").
  public async Task<CurseForgeFeed> BrowseAsync(
      string? search,
      int sort,
      int index,
      CancellationToken cancellationToken = default) {
    if (index < 0 || index >= MaxBrowseTotal) {
      return new CurseForgeFeed([], 0);
    }

    IReadOnlySet<int> classes = await GetClassesAsync(cancellationToken);
    int field = sort switch {
      3 or 11 or 2 => sort,
      _ => 2,
    };
    string url = $"{CurseForgeApi.ApiUrl}/mods/search?gameId={CurseForgeApi.BedrockGameId}"
        + $"&sortField={field}&sortOrder=desc&index={index}&pageSize={PageSize}";
    string trimmed = (search ?? "").Trim();
    if (trimmed.Length > 0) {
      url += "&searchFilter=" + Uri.EscapeDataString(trimmed);
    }

    using JsonDocument document = await ReadJsonAsync(url, cancellationToken);
    JsonElement root = document.RootElement;
    if (root.ValueKind != JsonValueKind.Object
        || !root.TryGetProperty("data", out JsonElement data)
        || data.ValueKind != JsonValueKind.Array) {
      throw new LipException(
          ErrorCodes.PkgIndexUnavailable,
          "CurseForge answered a search in an unexpected format.");
    }

    int count = data.GetArrayLength();
    long total = root.TryGetProperty("pagination", out JsonElement pagination)
        && pagination.ValueKind == JsonValueKind.Object
        && pagination.TryGetProperty("totalCount", out JsonElement t)
        && t.ValueKind == JsonValueKind.Number && t.TryGetInt64(out long n) && n >= 0
        ? Math.Min(n, MaxBrowseTotal)
        : index + count;
    if (count < PageSize) {
      total = index + count;
    }

    List<CurseForgeProject> items = [];
    foreach (JsonElement project in data.EnumerateArray()) {
      if (ParseProject(project, classes) is { } parsed) {
        items.Add(parsed);
      }
    }

    return new CurseForgeFeed(items, total);
  }

  private async Task<IReadOnlySet<int>> GetClassesAsync(CancellationToken cancellationToken) {
    lock (_gate) {
      if (_classes is { } cached) {
        return cached;
      }
    }

    using JsonDocument document = await ReadJsonAsync(
        $"{CurseForgeApi.ApiUrl}/categories?gameId={CurseForgeApi.BedrockGameId}&classesOnly=true",
        cancellationToken);
    HashSet<int> classes = [];
    if (document.RootElement.ValueKind == JsonValueKind.Object
        && document.RootElement.TryGetProperty("data", out JsonElement data)
        && data.ValueKind == JsonValueKind.Array) {
      foreach (JsonElement category in data.EnumerateArray()) {
        if (JsonStr(category, "slug") is { } slug
            && CurseForgeCatalogClient.ClassSlugs.Contains(slug, StringComparer.OrdinalIgnoreCase)
            && category.TryGetProperty("id", out JsonElement id)
            && id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out int number)) {
          classes.Add(number);
        }
      }
    }

    lock (_gate) {
      _classes = classes;
    }

    return classes;
  }

  private static CurseForgeProject? ParseProject(JsonElement project, IReadOnlySet<int> classes) {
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
      foreach (JsonElement idx in indexes.EnumerateArray()) {
        if (JsonStr(idx, "filename") is { } name
            && s_types.Any(type => name.EndsWith(type, StringComparison.OrdinalIgnoreCase))) {
          installable = true;
          if (CurseForgeCatalogClient.GameVersion(JsonStr(idx, "gameVersion")) is { } game
              && !games.Contains(game)) {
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
        if (JsonStr(category, "slug") is { Length: > 0 } slug && !tags.Contains(slug)) {
          tags.Add(slug);
        }
      }
    }

    string owner = "";
    if (project.TryGetProperty("authors", out JsonElement authors)
        && authors.ValueKind == JsonValueKind.Array && authors.GetArrayLength() > 0) {
      owner = JsonStr(authors[0], "name") ?? "";
    }

    string url = project.TryGetProperty("links", out JsonElement links)
        && JsonStr(links, "websiteUrl") is { } website
        && website.StartsWith("https://", StringComparison.Ordinal)
        ? website
        : "";
    string location = $"{CurseForgeApi.Host}/{id}";
    long? downloads = project.TryGetProperty("downloadCount", out JsonElement dl)
        ? CatalogCount.Floor(dl)
        : null;
    return new CurseForgeProject(
        location,
        JsonStr(project, "name") ?? location,
        JsonStr(project, "summary") ?? "",
        owner,
        tags,
        [.. games.OrderByDescending(VersionKey, StringComparer.Ordinal)],
        downloads,
        JsonStr(project, "dateModified") ?? "",
        JsonStr(project, "dateCreated") ?? "",
        url);
  }

  private async Task<JsonDocument> ReadJsonAsync(string url, CancellationToken cancellationToken) {
    string text = await ReadTextAsync(url, cancellationToken);
    try {
      return JsonDocument.Parse(text);
    }
    catch (JsonException ex) {
      throw new LipException(
          ErrorCodes.PkgIndexUnavailable,
          $"CurseForge answered {url} in an unexpected format.", ex);
    }
  }

  private async Task<string> ReadTextAsync(string url, CancellationToken cancellationToken) {
    if (ApiKey.Length == 0) {
      throw new LipException(
          ErrorCodes.PkgIndexUnavailable,
          "No CurseForge API key is configured.");
    }

    try {
      return await HostEnvironment.Request(url, _host.Environment)
          .WithHeader("x-api-key", ApiKey)
          .WithTimeout(s_timeout)
          .GetStringAsync(cancellationToken: cancellationToken);
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "CurseForge request was cancelled.", ex);
    }
    catch (Exception ex) {
      throw new LipException(
          ErrorCodes.PkgIndexUnavailable,
          $"Could not read {url} of CurseForge: {ex.Message}", ex);
    }
  }

  private static string VersionKey(string version) =>
      string.Join('.', version.Split('.').Select(part => part.PadLeft(6, '0')));

  private static string? JsonStr(JsonElement element, string name) =>
      element.ValueKind == JsonValueKind.Object
      && element.TryGetProperty(name, out JsonElement value)
      && value.ValueKind == JsonValueKind.String
          ? value.GetString()
          : null;
}

/// Metadata of one file of a CurseForge project, used by CurseForge.FileGroups.
public sealed record CurseForgeFile(
    long Id,
    string FileName,
    int ReleaseType,
    IReadOnlyList<string> GameVersions,
    DateTimeOffset FileDate);

/// One page of CurseForge browsing results (prot/lip-sdk.3.scd, "curseforge").
public sealed record CurseForgeFeed(IReadOnlyList<CurseForgeProject> Items, long Total);

/// A CurseForge project in a browsing feed (prot/lip-sdk.3.scd, "curseforge").
public sealed record CurseForgeProject(
    string Id,
    string Name,
    string Summary,
    string Owner,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> GameVersions,
    long? Downloads,
    string Updated,
    string Created,
    string Url);
