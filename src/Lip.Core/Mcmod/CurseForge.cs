using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Flurl.Http;
using Lip.Core.Infrastructure;
using Lip.Core.Sources;
using Semver;

namespace Lip.Core.Mcmod;

/// The packages of a source curseforge.com/&lt;project&gt;, which lip defines itself from the
/// files of that project of CurseForge instead of reading them from a repository
/// (protocol/lip-package.md, "CurseForge").
public sealed partial class CurseForge {
  /// The host of the locations of the sources of CurseForge.
  public const string Host = "curseforge.com";

  /// Where the API is.
  public const string ApiUrl = "https://api.curseforge.com/v1";

  /// The game id of Minecraft Bedrock.
  public const int BedrockGameId = 78022;

  /// How many files a page of the files of a project has at most.
  private const int PageSize = 50;

  /// The extensions of the files that are installable, which are the types of their assets.
  private static readonly string[] _types = ["mcaddon", "mcpack", "mcworld"];

  /// The packages of the project: the version of each installable file and its package file,
  /// from the highest version to the lowest.
  private readonly List<(SemVersion Version, JsonElement PackageFile)> _packages;

  private CurseForge(List<(SemVersion, JsonElement)> packages) {
    _packages = packages;
  }

  /// The versions of the packages, from highest to lowest.
  public IReadOnlyList<SemVersion> Versions => [.. _packages.Select(p => p.Version)];

  /// Whether a location is that of a source of CurseForge.
  public static bool IsRepository(string location) => LocationRegex().IsMatch(location);

  /// Whether a source names packages of CurseForge: a remote repository source of such a
  /// location.
  public static bool IsCurseForge(Ref source) =>
      source.Kind == RefKind.Spec && IsRepository(source.Target);

  /// The project id of a location of CurseForge.
  public static string ProjectId(string location) =>
      LocationRegex().Match(location).Groups[1].Value;

  /// An archive without files: the packages of CurseForge are in no archive.
  public static ArchiveHandle Archive(string location, SemVersion version) =>
      new($"{Host}/{ProjectId(location)}@{version}", new NoFiles(location));

  /// Reads the API with an HTTPS GET of a URL, with the API key of this build. Throws
  /// ArchiveUnavailableException when the response cannot be obtained.
  public static async Task<string> Get(string url) {
    if (CurseForgeApiKey.Value.Length == 0) {
      throw new ArchiveUnavailableException(
          $"This build of lip has no CurseForge API key, so it cannot read {url}. Install a"
          + " release of lip to install packages of CurseForge.");
    }

    RunTrace.Write("download", $"Reading {url}");
    try {
      return await url.WithHeader("x-api-key", CurseForgeApiKey.Value)
          .WithTimeout(TimeSpan.FromSeconds(30))
          .GetStringAsync();
    }
    catch (FlurlHttpException ex) {
      throw new ArchiveUnavailableException($"Could not read {url} of CurseForge.", ex);
    }
  }

  /// Reads the project of a location and its files with get, which reads a URL of the API.
  /// Throws ArchiveUnavailableException when a response cannot be obtained or is not of the
  /// form the API defines, or when the project is not one of Minecraft Bedrock.
  public static async Task<CurseForge> Load(string location, Func<string, Task<string>> get) {
    string project = ProjectId(location);
    string id = $"{Host}/{project}";
    JsonElement data = Data(await get($"{ApiUrl}/mods/{project}"), id);
    if (data.ValueKind != JsonValueKind.Object
        || !data.TryGetProperty("gameId", out JsonElement gameId)
        || gameId.ValueKind != JsonValueKind.Number) {
      throw new ArchiveUnavailableException($"CurseForge describes the project {id} in a form"
          + " lip does not read.");
    }

    if (!gameId.TryGetInt32(out int game) || game != BedrockGameId) {
      throw new ArchiveUnavailableException(
          $"The project {id} of CurseForge is not one of Minecraft Bedrock.");
    }

    string? name = data.TryGetProperty("name", out JsonElement n)
        && n.ValueKind == JsonValueKind.String
        ? n.GetString()
        : null;

    List<(SemVersion, JsonElement)> packages = [];
    for (int index = 0; ; index += PageSize) {
      JsonElement files = Data(
          await get($"{ApiUrl}/mods/{project}/files?index={index}&pageSize={PageSize}"), id);
      if (files.ValueKind != JsonValueKind.Array) {
        throw new ArchiveUnavailableException(
            $"CurseForge lists the files of {id} in a form lip does not read.");
      }

      foreach (JsonElement file in files.EnumerateArray()) {
        if (Package(id, name, file) is { } package) {
          packages.Add(package);
        }
      }

      if (files.GetArrayLength() < PageSize) {
        break;
      }
    }

    packages.Sort((a, b) => SemVersion.ComparePrecedence(b.Item1, a.Item1));
    return new CurseForge(packages);
  }

  /// The package file of a version, or null when no installable file has it.
  public JsonElement? PackageFile(SemVersion version) {
    foreach ((SemVersion v, JsonElement file) in _packages) {
      if (v.Equals(version)) {
        return file;
      }
    }

    return null;
  }

  /// The member "data" of a response of the API.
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

    throw new ArchiveUnavailableException(
        $"CurseForge answered about {id} in a form lip does not read.");
  }

  /// The version and the package file of a file, or null when it is not installable.
  private static (SemVersion, JsonElement)? Package(string id, string? name, JsonElement file) {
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
        || _types.FirstOrDefault(t => fileName.GetString()!.EndsWith(
            "." + t, StringComparison.OrdinalIgnoreCase)) is not string type) {
      return null;
    }

    int releaseType = file.TryGetProperty("releaseType", out JsonElement r)
        && r.ValueKind == JsonValueKind.Number && r.TryGetInt32(out int t)
        ? t
        : 0;
    SemVersion version = new(new BigInteger(number), 0, 0);
    version = releaseType switch {
      1 => version,
      2 => version.WithPrerelease("beta"),
      _ => version.WithPrerelease("alpha"),
    };

    JsonObject deps = [];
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
          deps[$"{Host}/{mod}"] = "*";
        }
      }
    }

    if (GameRange(file) is string gameRange) {
      deps[BedrockServer.Repository] = gameRange;
    }

    JsonObject entry = new() {
      ["side"] = "server",
      ["platform"] = "win-x64",
      ["assets"] = new JsonArray(new JsonObject {
        ["type"] = type,
        ["urls"] = new JsonArray(url.GetString()),
      }),
    };
    if (deps.Count > 0) {
      entry["deps"] = deps;
    }

    JsonObject info = new() { ["description"] = $"The file {number} of {id} on CurseForge." };
    if (name is not null) {
      info["name"] = name;
    }

    JsonObject packageFile = new() {
      [PackageFormat.FormatKey] = PackageFormat.Format,
      ["id"] = id,
      ["version"] = version.ToString(),
      ["info"] = info,
      ["variants"] = new JsonObject { [""] = new JsonArray(entry) },
    };
    using JsonDocument json = JsonDocument.Parse(packageFile.ToJsonString());
    return (version, json.RootElement.Clone());
  }

  /// The game range of a file: its distinct game lines, from the highest to the lowest, joined
  /// with " || "; null when it has none. A string of its gameVersions that is two or three
  /// decimal numbers names the game 1.B.C for 1.B and 1.B.C, and 1.A.B for A.B and A.B.C when A
  /// is not 1; its game line is that version and its hotfixes, &gt;=1.X.L &lt;1.X.L+10, L the patch
  /// rounded down to a multiple of 10.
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

  [GeneratedRegex(@"^curseforge\.com/([1-9][0-9]*)\z", RegexOptions.IgnoreCase)]
  private static partial Regex LocationRegex();

  private sealed class NoFiles(string location) : ISource {
    public IEnumerable<string> Keys => [];

    public Task<Stream> OpenRead(string key) => throw new FileNotFoundException(
        $"The packages of {location} have no file '{key}'.");
  }
}
