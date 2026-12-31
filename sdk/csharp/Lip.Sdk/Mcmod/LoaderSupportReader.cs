using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Flurl.Http;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Services;
using Semver;

namespace Lip.Sdk.Mcmod;

/// Lightweight reader of levimc.org/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json used
/// solely by Setup (protocol/lip-setup.1.scd, "The loader"). Has no dependency on Catalog.
internal sealed class LoaderSupport {
  public const string LoaderIndexUrl =
      "https://levimc.org/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json";

  private static readonly TimeSpan s_staleAfter = TimeSpan.FromMinutes(10);
  private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(20);

  private readonly List<(string Version, bool Prerelease, List<VersionRange> Games)> _versions;

  internal LoaderSupport(List<(string Version, bool Prerelease, List<VersionRange> Games)> versions) {
    _versions = [.. versions.OrderBy(v => v.Prerelease ? 1 : 0)];
  }

  public IReadOnlyList<string> Versions => [.. _versions.Select(v => v.Version)];

  public bool IsFor(string loader, SemVersion game) =>
      _versions.Any(v => v.Version == loader && v.Games.Any(r => r.IsSatisfiedBy(game)));

  public IReadOnlyList<string> VersionsFor(SemVersion game) => [
    .. _versions.Where(v => v.Games.Any(r => VirtualGame.Satisfies(r, game)))
        .Select(v => v.Version),
  ];

  public string? VersionFor(SemVersion game) => VersionsFor(game).FirstOrDefault();

  public bool Supports(SemVersion game) => VersionFor(game) is not null;

  public static LoaderSupport Parse(string json) {
    using JsonDocument document = JsonDocument.Parse(json);
    JsonElement root = document.RootElement;
    if (root.ValueKind != JsonValueKind.Object) {
      throw new JsonException("Loader index is not a JSON object.");
    }

    List<(string Version, bool Prerelease, List<VersionRange> Games)> found = [];
    if (root.TryGetProperty("versions", out JsonElement list)
        && list.ValueKind == JsonValueKind.Array) {
      foreach (JsonElement version in list.EnumerateArray()) {
        if (version.ValueKind != JsonValueKind.Object
            || !version.TryGetProperty("version", out JsonElement vEl)
            || vEl.ValueKind != JsonValueKind.String
            || vEl.GetString() is not { Length: > 0 } versionStr) {
          continue;
        }

        List<VersionRange> games = [];
        if (version.TryGetProperty("variants", out JsonElement variants)
            && variants.ValueKind == JsonValueKind.Object) {
          foreach (JsonProperty variant in variants.EnumerateObject()) {
            if (variant.Value.ValueKind != JsonValueKind.Array) {
              continue;
            }

            foreach (JsonElement entry in variant.Value.EnumerateArray()) {
              if (entry.ValueKind != JsonValueKind.Object) {
                continue;
              }

              string side = entry.TryGetProperty("side", out JsonElement sEl)
                  && sEl.ValueKind == JsonValueKind.String ? sEl.GetString() ?? "" : "";
              string platform = entry.TryGetProperty("platform", out JsonElement pEl)
                  && pEl.ValueKind == JsonValueKind.String ? pEl.GetString() ?? "" : "";
              if (side != "server" || (platform.Length != 0 && platform != McmodService.Platform)) {
                continue;
              }

              if (!entry.TryGetProperty("deps", out JsonElement deps)
                  || deps.ValueKind != JsonValueKind.Object) {
                continue;
              }

              foreach (JsonProperty dep in deps.EnumerateObject()) {
                if (dep.Value.ValueKind != JsonValueKind.String || DependencyKinds.IsFake(dep.Name)) {
                  continue;
                }

                string expanded = PackageArguments.ExpandShorthand(dep.Name);
                if (VirtualGame.Is(expanded.Split('#')[0])
                    && VersionRange.TryParse(dep.Value.GetString() ?? "", out VersionRange? range)) {
                  games.Add(range!);
                }
              }
            }
          }
        }

        if (games.Count > 0) {
          found.Add((versionStr, versionStr.Contains('-'), games));
        }
      }
    }

    return new LoaderSupport(found);
  }

  public static async Task<LoaderSupport> ReadAsync(
      ICacheService? cache = null, CancellationToken cancellationToken = default) {
    try {
      string text = await ReadTextAsync(LoaderIndexUrl, cache, cancellationToken);
      return Parse(text);
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
      throw;
    }
    catch (LipException ex) when (ex.Code == ErrorCodes.FetchLoaderDb) {
      throw;
    }
    catch (Exception ex) {
      throw new LipException(
          ErrorCodes.FetchLoaderDb,
          $"Cannot choose the version of LeviLamina because the loader index"
          + $" ({LoaderIndexUrl}) cannot be read: {ex.Message}"
          + " Specify the loader version explicitly or try again later.",
          ex);
    }
  }

  private static async Task<string> ReadTextAsync(
      string url, ICacheService? cache, CancellationToken cancellationToken) {
    if (cache is null) {
      return await HostEnvironment.Request(url)
          .WithTimeout(s_timeout)
          .GetStringAsync(cancellationToken: cancellationToken);
    }

    (string? cached, DateTimeOffset? fetched, string? etag, string? lastModified) =
        await ReadCachedAsync(cache, url);
    DateTimeOffset now = DateTimeOffset.UtcNow;
    if (cached is not null && fetched is { } at && now - at < s_staleAfter && at <= now) {
      return cached;
    }

    try {
      using IFlurlResponse response = await HttpRetry.Send(() => {
        IFlurlRequest request = HostEnvironment.Request(url)
            .WithTimeout(s_timeout)
            .AllowHttpStatus("304,429,503");
        if (cached is not null && etag is not null) {
          request = request.WithHeader("If-None-Match", etag);
        }

        if (cached is not null && lastModified is not null) {
          request = request.WithHeader("If-Modified-Since", lastModified);
        }

        return request.GetAsync(cancellationToken: cancellationToken);
      }, cancellationToken);
      if (HttpRetry.IsRetryable(response.StatusCode)) {
        throw new HttpRequestException(
            $"The server answered HTTP {response.StatusCode}.", null,
            (System.Net.HttpStatusCode)response.StatusCode);
      }

      string? resEtag = response.Headers.TryGetFirst("ETag", out string? e) ? e : null;
      string? resLm = response.Headers.TryGetFirst("Last-Modified", out string? lm) ? lm : null;
      if (response.StatusCode == 304 && cached is not null) {
        await StoreCacheAsync(cache, url, null, now,
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(cached))),
            resEtag ?? etag, resLm ?? lastModified);
        return cached;
      }

      string body = await response.GetStringAsync();
      byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
      await StoreCacheAsync(cache, url, bodyBytes, now,
          Convert.ToHexStringLower(SHA256.HashData(bodyBytes)), resEtag, resLm);
      return body;
    }
    catch (Exception ex) when (cached is not null
        && (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)) {
      RunTrace.Write("setup", $"{url}: using cached loader index after error: {ex.Message}");
      return cached;
    }
  }

  private static async Task<(string? Body, DateTimeOffset? Fetched, string? ETag, string? LastModified)>
      ReadCachedAsync(ICacheService cache, string url) {
    try {
      if (await cache.TryGetFile(CacheKeys.Http(url)) is not { } file) {
        return (null, null, null, null);
      }

      byte[] body = await file.FileSystem.File.ReadAllBytesAsync(file.FullName);
      string text = Encoding.UTF8.GetString(body);
      if (await cache.TryGetFile(CacheKeys.HttpMeta(url)) is not { } metaFile) {
        return (text, null, null, null);
      }

      using JsonDocument doc = JsonDocument.Parse(
          await metaFile.FileSystem.File.ReadAllBytesAsync(metaFile.FullName));
      JsonElement root = doc.RootElement;
      string? sha = Str(root, "sha256");
      if (sha != Convert.ToHexStringLower(SHA256.HashData(body))
          || !DateTimeOffset.TryParse(
              Str(root, "fetched"), CultureInfo.InvariantCulture,
              DateTimeStyles.AssumeUniversal, out DateTimeOffset fetched)) {
        return (text, null, null, null);
      }

      return (text, fetched, Str(root, "etag"), Str(root, "last_modified"));
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
        or DecoderFallbackException) {
      return (null, null, null, null);
    }
  }

  private static async Task StoreCacheAsync(
      ICacheService cache, string url, byte[]? body, DateTimeOffset fetched, string sha,
      string? etag, string? lastModified) {
    try {
      if (body is not null) {
        await cache.PutFile(CacheKeys.Http(url), body);
      }

      System.Text.Json.Nodes.JsonObject json = new() {
        ["fetched"] = fetched.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fffK",
            CultureInfo.InvariantCulture),
        ["sha256"] = sha,
      };
      if (etag is not null) {
        json["etag"] = etag;
      }

      if (lastModified is not null) {
        json["last_modified"] = lastModified;
      }

      await cache.PutFile(
          CacheKeys.HttpMeta(url), Encoding.UTF8.GetBytes(json.ToJsonString()));
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      RunTrace.Write("setup", $"{url}: could not write loader index cache: {ex.Message}");
    }
  }

  private static string? Str(JsonElement el, string name) =>
      el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out JsonElement v)
      && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
