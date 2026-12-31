using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Flurl.Http;
using Lip.Cli.Infrastructure;
using Lip.Cli.Internal;
using Lip.Sdk;
using Lip.Sdk.Host;
using Semver;

namespace Lip.Cli.Modules.CurseForge;

/// The packages of a source curseforge.com/&lt;project&gt;, which lip defines itself from the
/// files of that project of CurseForge (protocol/lip-package.7.scd, "CurseForge").
internal sealed partial class CurseForgeApi {
  public const string Host = "curseforge.com";
  public const string ApiUrl = "https://api.curseforge.com/v1";
  public const int BedrockGameId = 78022;
  private const int PageSize = 50;
  private const int PagesAtOnce = 6;

  // CurseForge lists at most 10000 files; pages past that are read one after another.
  private const int MaxAhead = 10000 - PageSize;
  private const string VirtualGameId = "github.com/LiteLDev/minecraft";

  private static readonly CurseForgeCache<CurseForgeApi> s_cache =
      new(TimeSpan.FromMinutes(2), capacity: 64);

  private static readonly string[] s_types = ["mcaddon", "mcpack", "mcworld"];

  private readonly List<(SemVersion Version, JsonElement PackageFile)> _packages;

  private CurseForgeApi(List<(SemVersion, JsonElement)> packages) => _packages = packages;

  public IReadOnlyList<SemVersion> Versions => [.. _packages.Select(p => p.Version)];

  public static bool IsRepository(string location) => LocationRegex().IsMatch(location);

  public static string ProjectId(string location) =>
      LocationRegex().Match(location).Groups[1].Value;

  /// The packages of the project at location, read with apiKey or kept from a recent read.
  /// failure makes the error of the caller for a URL that could not be read.
  public static async Task<CurseForgeApi> LoadShared(
      string location,
      string apiKey,
      IEnvironment environment,
      TimeSpan timeout,
      Func<string, Exception, LipException> failure,
      CancellationToken ct) {
    try {
      return await s_cache.GetAsync(
          environment.Transport,
          apiKey,
          ProjectId(location),
          shared => Load(location, (url, token) => Get(url, apiKey, environment, timeout, token), shared),
          ct);
    }
    catch (OperationCanceledException ex) when (ct.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "CurseForge request was cancelled.", ex);
    }
    catch (ReadFailedException ex) {
      throw failure(ex.Url, ex.InnerException!);
    }
  }

  private static async Task<string> Get(
      string url, string apiKey, IEnvironment environment, TimeSpan timeout, CancellationToken ct) {
    RunTrace.Write("download", $"Reading {url}");
    try {
      return await CliHttp.Request(url, environment)
          .WithHeader("x-api-key", apiKey)
          .WithTimeout(timeout)
          .GetStringAsync(cancellationToken: ct);
    }
    catch (Exception ex) {
      ct.ThrowIfCancellationRequested();
      throw new ReadFailedException(url, ex);
    }
  }

  private sealed class ReadFailedException(string url, Exception inner)
      : Exception(inner.Message, inner) {
    public string Url { get; } = url;
  }

  private static async Task<CurseForgeApi> Load(
      string location, Func<string, CancellationToken, Task<string>> get, CancellationToken ct) {
    string project = ProjectId(location);
    string id = $"{Host}/{project}";
    using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
    List<Task<string>> started = [];

    Task<string> Start(string url) {
      Task<string> request = get(url, stop.Token);
      started.Add(request);
      return request;
    }

    Task<string> Page(int index) =>
        Start($"{ApiUrl}/mods/{project}/files?index={index}&pageSize={PageSize}");

    string? name;
    List<CurseForgeFileInfo> installable = [];
    try {
      Task<string> described = Start($"{ApiUrl}/mods/{project}");
      Task<string> page = Page(0);
      name = ProjectName(Data(await described, id), id);

      // The pages after the one at hand, read ahead when the total is known.
      Queue<Task<string>> ahead = new();
      int next = PageSize;
      int known = 0;
      for (bool first = true; ; first = false) {
        (JsonElement files, long? total) = Response(await page, id);
        if (files.ValueKind != JsonValueKind.Array) {
          throw new LipException(
              ErrorCodes.PkgDownloadFailed,
              $"CurseForge lists the files of {id} in a form lip does not read.");
        }

        foreach (JsonElement file in files.EnumerateArray()) {
          if (Installable(file) is { } f) {
            installable.Add(f);
          }
        }

        if (files.GetArrayLength() < PageSize) {
          break;
        }

        if (first && total is long count) {
          // The page that ends the list holds fewer than PageSize files.
          known = (int)(Math.Min(count, MaxAhead) / PageSize * PageSize);
        }

        while (next <= known && ahead.Count < PagesAtOnce) {
          ahead.Enqueue(Page(next));
          next += PageSize;
        }

        if (!ahead.TryDequeue(out Task<string>? following)) {
          following = Page(next);
          next += PageSize;
        }

        page = following;
      }
    }
    finally {
      await stop.CancelAsync();
      try {
        await Task.WhenAll(started);
      }
      catch (Exception) {
        // What failed first is what the caller hears of.
      }
    }

    List<(SemVersion, JsonElement)> packages = [];
    foreach (IReadOnlyList<CurseForgeFileInfo> release in Releases(installable)) {
      foreach (CurseForgeFileInfo file in release) {
        packages.Add(Package(id, name, file, release));
      }
    }

    packages.Sort((a, b) => SemVersion.ComparePrecedence(b.Item1, a.Item1));
    return new CurseForgeApi(packages);
  }

  public JsonElement? PackageFile(SemVersion version) {
    foreach ((SemVersion v, JsonElement file) in _packages) {
      if (v.Equals(version)) {
        return file;
      }
    }

    return null;
  }

  private static string? ProjectName(JsonElement data, string id) {
    if (data.ValueKind != JsonValueKind.Object
        || !data.TryGetProperty("gameId", out JsonElement gameId)
        || gameId.ValueKind != JsonValueKind.Number) {
      throw new LipException(
          ErrorCodes.PkgDownloadFailed,
          $"CurseForge describes the project {id} in a form lip does not read.");
    }

    if (!gameId.TryGetInt32(out int game) || game != BedrockGameId) {
      throw new LipException(
          ErrorCodes.PkgDownloadFailed,
          $"The project {id} of CurseForge is not one of Minecraft Bedrock.");
    }

    return data.TryGetProperty("name", out JsonElement n)
        && n.ValueKind == JsonValueKind.String
        ? n.GetString()
        : null;
  }

  private static JsonElement Data(string json, string id) => Response(json, id).Data;

  /// The member data of a response, and pagination.totalCount when it has one.
  private static (JsonElement Data, long? Total) Response(string json, string id) {
    try {
      using JsonDocument document = JsonDocument.Parse(json);
      JsonElement root = document.RootElement;
      if (root.ValueKind == JsonValueKind.Object
          && root.TryGetProperty("data", out JsonElement data)) {
        long? total = root.TryGetProperty("pagination", out JsonElement pagination)
            && pagination.ValueKind == JsonValueKind.Object
            && pagination.TryGetProperty("totalCount", out JsonElement count)
            && count.ValueKind == JsonValueKind.Number
            && count.TryGetInt64(out long n) && n >= 0
            ? n
            : null;
        return (data.Clone(), total);
      }
    }
    catch (JsonException) {
    }

    throw new LipException(
        ErrorCodes.PkgDownloadFailed,
        $"CurseForge answered about {id} in a form lip does not read.");
  }

  private sealed record CurseForgeFileInfo(
      long Id,
      string FileName,
      string Type,
      string Url,
      int ReleaseType,
      IReadOnlyList<long> Deps,
      IReadOnlySet<string> GameVersions,
      DateTimeOffset? Date,
      JsonElement Json);

  private static CurseForgeFileInfo? Installable(JsonElement file) {
    if (file.ValueKind != JsonValueKind.Object
        || !file.TryGetProperty("id", out JsonElement fileId)
        || fileId.ValueKind != JsonValueKind.Number
        || !fileId.TryGetInt64(out long number) || number < 0
        || !file.TryGetProperty("isAvailable", out JsonElement available)
        || available.ValueKind != JsonValueKind.True
        || !file.TryGetProperty("downloadUrl", out JsonElement url)
        || url.ValueKind != JsonValueKind.String
        || !url.GetString()!.StartsWith("https://", StringComparison.Ordinal)
        || !file.TryGetProperty("fileName", out JsonElement fileName)
        || fileName.ValueKind != JsonValueKind.String
        || s_types.FirstOrDefault(t => fileName.GetString()!.EndsWith(
            "." + t, StringComparison.OrdinalIgnoreCase)) is not string type) {
      return null;
    }

    int releaseType = file.TryGetProperty("releaseType", out JsonElement r)
        && r.ValueKind == JsonValueKind.Number && r.TryGetInt32(out int t)
        ? t
        : 0;

    List<long> deps = [];
    if (file.TryGetProperty("dependencies", out JsonElement dependencies)
        && dependencies.ValueKind == JsonValueKind.Array) {
      foreach (JsonElement dependency in dependencies.EnumerateArray()) {
        if (dependency.ValueKind == JsonValueKind.Object
            && dependency.TryGetProperty("relationType", out JsonElement relation)
            && relation.ValueKind == JsonValueKind.Number
            && relation.TryGetInt32(out int relationType) && relationType == 3
            && dependency.TryGetProperty("modId", out JsonElement modId)
            && modId.ValueKind == JsonValueKind.Number
            && modId.TryGetInt64(out long mod) && mod > 0) {
          deps.Add(mod);
        }
      }
    }

    HashSet<string> games = new(StringComparer.Ordinal);
    if (file.TryGetProperty("gameVersions", out JsonElement versions)
        && versions.ValueKind == JsonValueKind.Array) {
      foreach (JsonElement version in versions.EnumerateArray()) {
        if (version.ValueKind == JsonValueKind.String) {
          games.Add(version.GetString()!);
        }
      }
    }

    DateTimeOffset? date = file.TryGetProperty("fileDate", out JsonElement d)
        && d.ValueKind == JsonValueKind.String
        && DateTimeOffset.TryParse(d.GetString(), CultureInfo.InvariantCulture,
            DateTimeStyles.None, out DateTimeOffset parsed)
        ? parsed
        : null;

    return new CurseForgeFileInfo(number, fileName.GetString()!, type, url.GetString()!, releaseType,
        deps, games, date, file);
  }

  private static List<IReadOnlyList<CurseForgeFileInfo>> Releases(IReadOnlyList<CurseForgeFileInfo> files) {
    int[] parent = [.. Enumerable.Range(0, files.Count)];
    int Root(int i) {
      while (parent[i] != i) {
        i = parent[i] = parent[parent[i]];
      }

      return i;
    }

    string?[] bases = [.. files.Select(BaseName)];
    for (int i = 0; i < files.Count; i++) {
      for (int j = i + 1; j < files.Count; j++) {
        if (ReleasedTogether(files[i], bases[i], files[j], bases[j])) {
          parent[Root(i)] = Root(j);
        }
      }
    }

    return [.. Enumerable.Range(0, files.Count)
        .GroupBy(Root)
        .Select(g => (IReadOnlyList<CurseForgeFileInfo>)[.. g.Select(i => files[i]).OrderBy(f => f.Id)])];
  }

  private static bool ReleasedTogether(
      CurseForgeFileInfo a, string? baseA, CurseForgeFileInfo b, string? baseB) =>
      a.Type == "mcpack" && b.Type == "mcpack"
      && a.ReleaseType == b.ReleaseType
      && a.GameVersions.SetEquals(b.GameVersions)
      && a.Date is { } dateA && b.Date is { } dateB
      && (dateA - dateB).Duration() <= TimeSpan.FromMinutes(30)
      && baseA is not null && baseA == baseB;

  private static string? BaseName(CurseForgeFileInfo file) {
    if (file.Type != "mcpack") {
      return null;
    }

    string stem = file.FileName[..^".mcpack".Length].ToLowerInvariant();
    string name = string.Join(' ', WordRegex().Matches(stem)
        .Select(m => m.Value)
        .Where(w => !s_packMarks.Contains(w) && !VersionWordRegex().IsMatch(w)));
    return name.Length == 0 ? null : name;
  }

  private static readonly HashSet<string> s_packMarks = [
    "b", "r", "bp", "rp", "beh", "res", "behavior", "behaviour", "behaviors", "resource",
    "resources", "pack",
  ];

  private static (SemVersion, JsonElement) Package(
      string id, string? name, CurseForgeFileInfo file, IReadOnlyList<CurseForgeFileInfo> release) {
    SemVersion version = new(new BigInteger(file.Id), 0, 0);
    version = file.ReleaseType switch {
      1 => version,
      2 => version.WithPrerelease("beta"),
      _ => version.WithPrerelease("alpha"),
    };

    JsonObject deps = [];
    foreach (long mod in release.SelectMany(f => f.Deps)) {
      deps[$"{Host}/{mod}"] = "*";
    }

    if (GameRange(file.Json) is string gameRange) {
      deps[VirtualGameId] = gameRange;
    }

    JsonObject entry = new() {
      ["side"] = "server",
      ["platform"] = "win-x64",
      ["assets"] = new JsonArray([.. release.Select(f => (JsonNode)new JsonObject {
        ["type"] = f.Type,
        ["urls"] = new JsonArray(f.Url),
      })]),
    };
    if (deps.Count > 0) {
      entry["deps"] = deps;
    }

    JsonObject info = new() { ["description"] = $"The file {file.Id} of {id} on CurseForge." };
    if (name is not null) {
      info["name"] = name;
    }

    JsonObject packageFile = new() {
      ["format"] = 4,
      ["id"] = id,
      ["version"] = version.ToString(),
      ["info"] = info,
      ["variants"] = new JsonObject { [""] = new JsonArray(entry) },
    };
    using JsonDocument json = JsonDocument.Parse(packageFile.ToJsonString());
    return (version, json.RootElement.Clone());
  }

  public static string? GameRange(JsonElement file) {
    if (!file.TryGetProperty("gameVersions", out JsonElement versions)
        || versions.ValueKind != JsonValueKind.Array) {
      return null;
    }

    SortedSet<(BigInteger Minor, BigInteger Line)> lines = new(
        Comparer<(BigInteger Minor, BigInteger Line)>.Create(
            (a, b) => a.Minor != b.Minor ? b.Minor.CompareTo(a.Minor) : b.Line.CompareTo(a.Line)));
    foreach (JsonElement version in versions.EnumerateArray()) {
      if (version.ValueKind != JsonValueKind.String
          || GameVersionRegex().Match(version.GetString()!) is not { Success: true } match) {
        continue;
      }

      BigInteger first = BigInteger.Parse(match.Groups[1].Value);
      BigInteger second = BigInteger.Parse(match.Groups[2].Value);
      BigInteger third = match.Groups[3].Success ? BigInteger.Parse(match.Groups[3].Value) : 0;
      (BigInteger minor, BigInteger patch) = first == 1 ? (second, third) : (first, second);
      lines.Add((minor, patch / 10 * 10));
    }

    return lines.Count == 0
        ? null
        : string.Join(" || ", lines.Select(l => $">=1.{l.Minor}.{l.Line} <1.{l.Minor}.{l.Line + 10}"));
  }

  [GeneratedRegex(@"^([0-9]+)\.([0-9]+)(?:\.([0-9]+))?\z")]
  private static partial Regex GameVersionRegex();

  [GeneratedRegex("[a-z0-9]+")]
  private static partial Regex WordRegex();

  [GeneratedRegex(@"^v?[0-9]+\z")]
  private static partial Regex VersionWordRegex();

  [GeneratedRegex(@"^curseforge\.com/([1-9][0-9]*)\z", RegexOptions.IgnoreCase)]
  private static partial Regex LocationRegex();
}
