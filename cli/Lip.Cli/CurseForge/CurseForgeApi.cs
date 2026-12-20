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
  private const string VirtualGameId = "github.com/LiteLDev/minecraft";

  private static readonly string[] s_types = ["mcaddon", "mcpack", "mcworld"];

  private readonly List<(SemVersion Version, JsonElement PackageFile)> _packages;

  private CurseForgeApi(List<(SemVersion, JsonElement)> packages) => _packages = packages;

  public IReadOnlyList<SemVersion> Versions => [.. _packages.Select(p => p.Version)];

  public static bool IsRepository(string location) => LocationRegex().IsMatch(location);

  public static string ProjectId(string location) =>
      LocationRegex().Match(location).Groups[1].Value;

  public static async Task<string> Get(
      string url, string apiKey, IEnvironment environment, CancellationToken ct = default) {
    if (apiKey.Length == 0) {
      throw new LipException(
          ErrorCodes.PkgDownloadFailed,
          $"This build has no CurseForge API key, so it cannot read {url}.");
    }

    RunTrace.Write("download", $"Reading {url}");
    try {
      return await CliHttp.Request(url, environment)
          .WithHeader("x-api-key", apiKey)
          .WithTimeout(TimeSpan.FromSeconds(30))
          .GetStringAsync(cancellationToken: ct);
    }
    catch (OperationCanceledException ex) when (ct.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "CurseForge request was cancelled.", ex);
    }
    catch (FlurlHttpException ex) {
      throw new LipException(ErrorCodes.PkgDownloadFailed, $"Could not read {url} of CurseForge.", ex);
    }
  }

  public static async Task<CurseForgeApi> Load(string location, Func<string, Task<string>> get) {
    string project = ProjectId(location);
    string id = $"{Host}/{project}";
    JsonElement data = Data(await get($"{ApiUrl}/mods/{project}"), id);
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

    string? name = data.TryGetProperty("name", out JsonElement n)
        && n.ValueKind == JsonValueKind.String
        ? n.GetString()
        : null;

    List<CurseForgeFileInfo> installable = [];
    for (int index = 0; ; index += PageSize) {
      JsonElement files = Data(
          await get($"{ApiUrl}/mods/{project}/files?index={index}&pageSize={PageSize}"), id);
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

  private static JsonElement Data(string json, string id) {
    try {
      using JsonDocument document = JsonDocument.Parse(json);
      if (document.RootElement.ValueKind == JsonValueKind.Object
          && document.RootElement.TryGetProperty("data", out JsonElement data)) {
        return data.Clone();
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
