using System.Net;
using Flurl.Http.Testing;

namespace Lip.Sdk.Tests.Acceptance;

/// The network of a test of the public API: every HTTP request of the SDK goes through it and is
/// recorded, with its body. The files of levimc.org that tests/sdk/conformance/ holds are served as
/// levimc.org serves them (tests/sdk/conformance/README.md, "Sources"); every other URL answers 404, so
/// that no test reaches a real host.
internal sealed class RecordingNetwork : IDisposable {
  /// Where the catalogue is (protocol/lip-catalog.7.scd, "Files").
  public const string Mods = "https://levimc.org/api/v5/mods/";

  /// The builds list of the server (protocol/lip-package.7.scd, "The server").
  public const string ServerBuilds = "https://levimc.org/api/v5/mc/bds/versions/index.json";

  /// The repositories that no program ever reads (D3, D5): the virtual dependencies.
  public static readonly string[] GameRepositories = [
    "github.com/LiteLDev/minecraft",
    "github.com/LiteLDev/bds",
  ];

  private readonly HttpTest _http = new();

  public RecordingNetwork() {
    // Unless a test serves the URL, it does not exist.
    _http.RespondWith("", 404);
  }

  public void Dispose() => _http.Dispose();

  /// Serves body at url, for every request of it.
  public void Serve(string url, string body) =>
      _http.ForCallsTo(url).RespondWith(() => new StringContent(body));

  /// Serves the file of the catalogue of id from tests/sdk/conformance/catalog/mods/.
  public void ServeCatalogueFile(string id) => Serve(
      $"{Mods}{id}/index.json",
      File.ReadAllText(Conformance.PathOf(["catalog", "mods", .. id.Split('/'), "index.json"])));

  /// Serves a builds list of the server.
  public void ServeServerBuilds(string body) => Serve(ServerBuilds, body);

  /// Every request made, in order: "VERB URL".
  public IReadOnlyList<string> Requests =>
      [.. _http.CallLog.Select(c => $"{c.Request.Verb} {c.Request.Url}")];

  /// The URLs of every request made.
  public IReadOnlyList<string> Urls => [.. _http.CallLog.Select(c => c.Request.Url.ToString())];

  /// Whether a request named a repository, directly or through a GitHub proxy, which ends with
  /// the URL it forwards (protocol/config.toml.5.scd, "User configuration"), ASCII case-insensitively
  /// (protocol/lip-package.7.scd, "Terms"). The files of levimc.org about it are not the repository.
  public bool Contacted(string repository) => Urls.Any(url => NamesRepository(url, repository));

  private static bool NamesRepository(string url, string repository) {
    Uri uri = new(url);
    if (uri.Host.Equals("levimc.org", StringComparison.OrdinalIgnoreCase)) {
      return false;
    }

    string path = uri.GetLeftPart(UriPartial.Path);
    return path.Contains($"/{repository}.git", StringComparison.OrdinalIgnoreCase)
        || path.Contains($"/{repository}/", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith($"/{repository}", StringComparison.OrdinalIgnoreCase);
  }

  /// The git requests that list the version tags of a repository (the command ls-refs of git
  /// protocol version 2 with a prefix that every version tag has, refs/tags/ or refs/tags/v, or
  /// the advertisement of all refs), as a program that learns the versions of the repository from
  /// its tags makes them. Reading one tag by its full name is not listing.
  public async Task<IReadOnlyList<string>> VersionListings(string repository) {
    List<string> listings = [];
    foreach (Flurl.Http.FlurlCall call in _http.CallLog) {
      string url = call.Request.Url.ToString();
      if (!NamesRepository(url, repository)) {
        continue;
      }

      if (url.Contains("/info/refs", StringComparison.Ordinal)) {
        listings.Add($"{call.Request.Verb} {url}");
      } else if (url.EndsWith("/git-upload-pack", StringComparison.Ordinal)
          && call.HttpRequestMessage.Content is { } content
          && await content.ReadAsStringAsync() is { } body
          && body.Contains("command=ls-refs", StringComparison.Ordinal)
          && (body.Contains("ref-prefix refs/tags/\n", StringComparison.Ordinal)
              || body.Contains("ref-prefix refs/tags/v\n", StringComparison.Ordinal))) {
        listings.Add($"{call.Request.Verb} {url} ls-refs");
      }
    }

    return listings;
  }

  /// Whether url was requested.
  public bool Asked(string url) => _http.CallLog.Any(c => c.Request.Url.ToString() == url);

  /// The URLs of the requests that were answered 404, as no test served them.
  public IReadOnlyList<string> Unserved => [
    .. _http.CallLog
        .Where(c => c.Response?.StatusCode == (int)HttpStatusCode.NotFound)
        .Select(c => c.Request.Url.ToString()),
  ];
}
