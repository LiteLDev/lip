using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Cli.Internal;
using Lip.Sdk;

namespace Lip.Cli.PackageEditing;

/// Factory helper for opening a lip.toml Draft editor (protocol/lip-tui.1.scd, "Package file").
public static class PackageDraftFactory {
  public static Draft Open(byte[]? text = null) => new(text);
}

/// Editor of a package file (protocol/lip-tui.1.scd, "Package file").
public sealed class Draft {
  private const string KeySentinelValue = "lip draft key";
  private static readonly byte[] s_bom = [0xEF, 0xBB, 0xBF];
  private static readonly UTF8Encoding s_strictUtf8 = new(false, true);

  private string? _text;
  private readonly bool _bom;
  private JsonObject? _written;
  private JsonObject _current;

  internal Draft(byte[]? text) {
    if (text is null) {
      _current = PackageDraft.New().ToJson();
      return;
    }

    _bom = text.Length >= 3 && text[0] == s_bom[0] && text[1] == s_bom[1] && text[2] == s_bom[2];
    try {
      _text = s_strictUtf8.GetString(text, _bom ? 3 : 0, text.Length - (_bom ? 3 : 0));
      using JsonDocument doc = TomlJson.Parse(_text);
      _written = JsonNode.Parse(doc.RootElement.GetRawText())!.AsObject();
      _current = _written.DeepClone().AsObject();
    }
    catch (DecoderFallbackException ex) {
      throw new LipException(ErrorCodes.TomlParse, "The file is not valid UTF-8 text.", ex);
    }
    catch (LipException) {
      throw;
    }
    catch (Exception ex) {
      throw new LipException(ErrorCodes.TomlParse, ex.Message, ex);
    }
  }

  public IReadOnlyList<Issue> Check() {
    List<Issue> issues = [];
    PackageDraft draft;
    try {
      draft = PackageDraft.Read(_current);
    }
    catch (PackageDraftException ex) {
      return [new Issue("", ex.Message)];
    }

    Add(issues, PackageDraftChecks.Id(draft.Id), "id");
    Add(issues, PackageDraftChecks.Version(draft.Version), "version");
    Add(issues, PackageDraftChecks.Logo(draft.Logo), "info", "logo");
    if (draft.Variants.Count == 0) {
      Add(issues, new DraftProblem(DraftProblemKind.NoVariants), "variants");
    }

    List<string> names = [.. draft.Variants.Select(v => v.Name)];
    foreach (VariantDraft variant in draft.Variants) {
      Add(issues, PackageDraftChecks.VariantName(variant.Name, names), "variants", variant.Name);
      if (variant.Entries.Count == 0) {
        Add(issues, new DraftProblem(DraftProblemKind.NoEntries), "variants", variant.Name);
      }

      for (int e = 0; e < variant.Entries.Count; e++) {
        EntryDraft entry = variant.Entries[e];
        string[] at = ["variants", variant.Name, e.ToString(CultureInfo.InvariantCulture)];
        Add(issues, PackageDraftChecks.Side(entry.Side), [.. at, "side"]);
        Add(issues, PackageDraftChecks.Platform(entry, variant.Entries), [.. at, "platform"]);
        bool modpack = false;
        foreach (DependencyDraft dep in entry.Dependencies) {
          modpack |= dep.Package == CliDepKinds.Modpack;
          DraftProblem? keyProblem = PackageDraftChecks.DependencyKey(dep, entry.Dependencies);
          Add(issues, keyProblem ?? PackageDraftChecks.DependencyRange(dep), [.. at, "deps", dep.Package]);
        }

        for (int i = 0; i < entry.Preserve.Count; i++) {
          Add(issues, PackageDraftChecks.Glob(entry.Preserve[i]), [.. at, "preserve", i.ToString(CultureInfo.InvariantCulture)]);
        }

        for (int i = 0; i < entry.Purge.Count; i++) {
          Add(issues, PackageDraftChecks.Glob(entry.Purge[i]), [.. at, "purge", i.ToString(CultureInfo.InvariantCulture)]);
        }

        for (int a = 0; a < entry.Assets.Count; a++) {
          AssetDraft asset = entry.Assets[a];
          string[] inAsset = [.. at, "assets", a.ToString(CultureInfo.InvariantCulture)];
          Add(issues, PackageDraftChecks.AssetType(asset.Type), [.. inAsset, "type"]);
          Add(issues, PackageDraftChecks.Urls(asset), [.. inAsset, "urls"]);
          for (int u = 0; u < asset.Urls.Count; u++) {
            Add(issues, PackageDraftChecks.Url(asset.Urls[u]), [.. inAsset, "urls", u.ToString(CultureInfo.InvariantCulture)]);
          }

          Add(issues, PackageDraftChecks.Mcmod(asset, entry.Assets, modpack), [.. inAsset, "type"]);
          Add(issues, PackageDraftChecks.PlaceAllowed(asset), [.. inAsset, "place"]);
          for (int p = 0; p < asset.Place.Count; p++) {
            PlaceDraft place = asset.Place[p];
            Add(issues, PackageDraftChecks.Src(place), [.. inAsset, "place", p.ToString(CultureInfo.InvariantCulture), "src"]);
            Add(issues, PackageDraftChecks.Dest(place), [.. inAsset, "place", p.ToString(CultureInfo.InvariantCulture), "dest"]);
          }
        }
      }
    }

    if (issues.Count == 0 && PackageDraftChecks.Document(_current) is { } documentError) {
      issues.Add(new Issue("", documentError));
    }

    return issues;
  }

  public void Set(string key, string? value) {
    List<string> path = Segments(key);
    JsonNode? parsed = null;
    if (value is not null) {
      if (value.Contains('\n') || value.Contains('\r')) {
        throw Invalid($"'{value}' is not a TOML value.");
      }

      try {
        using JsonDocument doc = TomlJson.Parse("v = " + value);
        JsonObject? obj = JsonNode.Parse(doc.RootElement.GetRawText()) as JsonObject;
        if (obj is null || obj.Count != 1 || !obj.ContainsKey("v")) {
          throw Invalid($"'{value}' is not a TOML value.");
        }

        parsed = obj["v"]?.DeepClone();
      }
      catch (LipException) {
        throw Invalid($"'{value}' is not a TOML value.");
      }
    }

    JsonObject changed = _current.DeepClone().AsObject();
    JsonNode node = changed;
    for (int i = 0; i < path.Count - 1; i++) {
      JsonNode? next = Child(node, path[i], key);
      if (next is null) {
        if (value is null) {
          return;
        }

        next = IsIndex(path[i + 1]) ? new JsonArray() : new JsonObject();
        Put(node, path[i], next, key);
      }

      node = next;
    }

    string last = path[^1];
    JsonNode? old = Child(node, last, key);
    if (value is not null) {
      Put(node, last, parsed, key);
    } else if (node is JsonObject obj) {
      obj.Remove(last);
    } else if (old is not null && node is JsonArray array) {
      array.RemoveAt(int.Parse(last, CultureInfo.InvariantCulture));
    }

    _current = changed;
  }

  public byte[] Save() {
    string saved;
    if (_text is not null && _written is not null && JsonNode.DeepEquals(_written, _current)) {
      saved = _text;
    } else {
      string? patched = _text is null || _written is null
          ? null
          : TomlPatcher.Patch(_text, _written, _current);
      saved = patched ?? TomlJson.Serialize(_current);
    }

    _text = saved;
    _written = _current.DeepClone().AsObject();
    byte[] body = Encoding.UTF8.GetBytes(saved);
    if (!_bom) {
      return body;
    }

    byte[] outBytes = new byte[s_bom.Length + body.Length];
    s_bom.CopyTo(outBytes, 0);
    body.CopyTo(outBytes, s_bom.Length);
    return outBytes;
  }

  private static void Add(List<Issue> issues, DraftProblem? problem, params string[] path) {
    if (problem is null || problem.Kind == DraftProblemKind.IgnoredFakeDependency) {
      return;
    }

    string message = problem.Kind switch {
      DraftProblemKind.Required => "A value is required.",
      DraftProblemKind.NotModulePath => "This is not a package id.",
      DraftProblemKind.NotVersion => "This is not a SemVer version.",
      DraftProblemKind.LeadingV => "A version does not start with \"v\".",
      DraftProblemKind.NotHttps => "The logo must start with \"https://\".",
      DraftProblemKind.NotVariant => "A variant name is \"\" or matches ^[a-z0-9_]+(/[a-z0-9_]+)?$.",
      DraftProblemKind.DuplicateVariant => "Another variant has this name.",
      DraftProblemKind.NotSide => "The side is \"server\" or \"client\".",
      DraftProblemKind.NotPlatform => "This is not a runtime identifier.",
      DraftProblemKind.OldPlatform => "\"server\" and \"client\" are sides, not platforms.",
      DraftProblemKind.DuplicateEnvironment => "Another entry of the variant has this side and platform.",
      DraftProblemKind.NotDependencyKey => "This is not a dependency key.",
      DraftProblemKind.DuplicateDependency => "Another dependency of the entry names this package.",
      DraftProblemKind.NotFakeDependencyRange => "The value of this key is \"*\".",
      DraftProblemKind.NotRange => "This is not a version range.",
      DraftProblemKind.NotAssetType => $"The type is one of {string.Join(", ", AssetDraft.Types)}.",
      DraftProblemKind.UrlsRequired => "An asset of this type needs a URL.",
      DraftProblemKind.NotHttpsUrl => "A URL must start with \"https://\".",
      DraftProblemKind.PlaceNotAllowed => "Only an asset of type \"self\" or \"zip\" has place.",
      DraftProblemKind.SecondMcmod => "The entry has another asset of type \"mcmod\".",
      DraftProblemKind.NotPath => "This is not a relative path.",
      DraftProblemKind.NotGlob => "This is not a glob.",
      DraftProblemKind.DestMustBeDirectory => "The dest must be \"\" or end with \"/\".",
      DraftProblemKind.DestMustBeFile => "The dest must name a file.",
      DraftProblemKind.NoEntries => "The variant has no entry.",
      DraftProblemKind.NoVariants => "The package file has no variant.",
      _ => "Invalid value.",
    };
    if (problem.Detail is { Length: > 0 } detail) {
      message += " " + detail;
    }

    issues.Add(new Issue(FormatTomlPath(path), message));
  }

  private static string FormatTomlPath(IReadOnlyList<string> segments) =>
      string.Join('.', segments.Select(s =>
          s.Length > 0 && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')
              ? s
              : "\"" + s.Replace("\\", "\\\\", StringComparison.Ordinal)
                  .Replace("\"", "\\\"", StringComparison.Ordinal) + "\""));

  private static List<string> Segments(string key) {
    if (string.IsNullOrEmpty(key) || key.Contains('\n') || key.Contains('\r')) {
      throw Invalid($"'{key}' is not a key.");
    }

    JsonNode? node;
    try {
      using JsonDocument doc = TomlJson.Parse($"{key} = \"{KeySentinelValue}\"");
      node = JsonNode.Parse(doc.RootElement.GetRawText());
    }
    catch (LipException) {
      throw Invalid($"'{key}' is not a key.");
    }

    List<string> path = [];
    while (node is JsonObject obj && obj.Count == 1) {
      KeyValuePair<string, JsonNode?> member = obj.First();
      path.Add(member.Key);
      node = member.Value;
    }

    if (path.Count == 0 || node is not JsonValue val || !val.TryGetValue(out string? s)
        || s != KeySentinelValue) {
      throw Invalid($"'{key}' is not a key.");
    }

    return path;
  }

  private static bool IsIndex(string segment) =>
      segment.Length is > 0 and <= 9 && segment.All(char.IsAsciiDigit);

  private static JsonNode? Child(JsonNode node, string segment, string key) {
    if (node is JsonObject obj) {
      return obj.TryGetPropertyValue(segment, out JsonNode? value) ? value : null;
    }

    if (node is not JsonArray array || !IsIndex(segment)) {
      throw Invalid($"'{key}' goes through a value that has no '{segment}'.");
    }

    int index = int.Parse(segment, CultureInfo.InvariantCulture);
    return index < array.Count ? array[index] : null;
  }

  private static void Put(JsonNode node, string segment, JsonNode? value, string key) {
    if (node is JsonObject obj) {
      obj[segment] = value;
      return;
    }

    if (node is not JsonArray array || !IsIndex(segment)) {
      throw Invalid($"'{key}' goes through a value that has no '{segment}'.");
    }

    int index = int.Parse(segment, CultureInfo.InvariantCulture);
    if (index < array.Count) {
      array[index] = value;
    } else if (index == array.Count) {
      array.Add(value);
    } else {
      throw Invalid($"'{key}' names element {index} of an array of {array.Count}.");
    }
  }

  private static LipException Invalid(string message) =>
      new(ErrorCodes.PkgInvalidArgument, message);
}

/// A validation issue reported by Draft.Check (protocol/lip-tui.1.scd, "Package file").
public sealed record Issue(string Key, string Message);
