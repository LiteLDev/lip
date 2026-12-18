using System.Globalization;
using System.IO.Abstractions;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DotNet.Globbing;
using Lip.Cli.Host;
using Lip.Cli.Modules.Catalog;
using Lip.Cli.PackageEditing;
using Lip.Sdk;
using Lip.Sdk.Ids;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Versions;
using Semver;
using Tomlyn;
using Tomlyn.Model;
using Tomlyn.Serialization;

namespace Lip.Cli.Tui.Pages.Tools;

[TomlSerializable(typeof(TomlTable))]
internal sealed partial class CliTomlContext : TomlSerializerContext;

public sealed class PackageDraftException(string message) : Exception(message);

public enum DraftProblemKind {
  Required,
  NotModulePath,
  NotVersion,
  LeadingV,
  NotHttps,
  NotVariant,
  DuplicateVariant,
  NotSide,
  NotPlatform,
  OldPlatform,
  DuplicateEnvironment,
  NotDependencyKey,
  DuplicateDependency,
  IgnoredFakeDependency,
  NotFakeDependencyRange,
  NotRange,
  NotAssetType,
  UrlsRequired,
  NotHttpsUrl,
  PlaceNotAllowed,
  SecondMcmod,
  NotPath,
  NotGlob,
  DestMustBeDirectory,
  DestMustBeFile,
  NoEntries,
  NoVariants,
}

public sealed record DraftProblem(DraftProblemKind Kind, string? Detail = null);

public sealed class PackageDraft {
  public string Id { get; set; } = "";
  public string Version { get; set; } = "";
  public string Name { get; set; } = "";
  public string Description { get; set; } = "";
  public List<string> Tags { get; set; } = [];
  public string Logo { get; set; } = "";
  public List<VariantDraft> Variants { get; set; } = [];

  public static PackageDraft New(string id = "") => new() {
    Id = id,
    Version = "0.1.0",
    Variants = [new VariantDraft { Entries = [new EntryDraft()] }],
  };

  public static PackageDraft Read(JsonObject written) {
    if (written.ContainsKey("format")
        && !(written["format"] is JsonValue f && f.TryGetValue(out long n) && n == 4)) {
      throw new PackageDraftException("format is not 4.");
    }

    PackageDraft draft = new() {
      Id = Str(written, "id", "id"),
      Version = Str(written, "version", "version"),
    };
    if (Obj(written, "info", "info") is { } info) {
      draft.Name = Str(info, "name", "info.name");
      draft.Description = Str(info, "description", "info.description");
      draft.Tags = Strs(info, "tags", "info.tags");
      draft.Logo = Str(info, "logo", "info.logo");
    }

    if (Obj(written, "variants", "variants") is { } variants) {
      foreach ((string name, JsonNode? value) in variants) {
        string path = $"variants[\"{name}\"]";
        if (value is not JsonArray entries) {
          throw new PackageDraftException($"{path} is not an array of tables.");
        }

        VariantDraft variant = new() { Name = name };
        for (int i = 0; i < entries.Count; i++) {
          variant.Entries.Add(EntryDraft.Read(entries[i], $"{path}[{i}]"));
        }

        draft.Variants.Add(variant);
      }
    }

    return draft;
  }

  public JsonObject ToJson(JsonObject? original = null) {
    JsonObject result = original?.DeepClone().AsObject() ?? [];
    result["format"] = 4;
    result["id"] = Id;
    result["version"] = Version;

    JsonObject info = result["info"] as JsonObject ?? [];
    bool emptyInfo = info.Parent is not null && info.Count == 0;
    SetText(info, "name", Name);
    SetText(info, "description", Description);
    SetList(info, "tags", Tags);
    SetText(info, "logo", Logo);
    if (info.Count == 0 && !emptyInfo) {
      result.Remove("info");
    } else if (info.Parent is null) {
      result["info"] = info;
    }

    JsonObject variants = [];
    foreach (VariantDraft variant in Variants) {
      variants[variant.Name] = new JsonArray(
          [.. variant.Entries.Select(entry => (JsonNode?)entry.ToJson(entry.Source))]);
    }

    result["variants"] = variants;
    return result;
  }

  internal static void SetText(JsonObject obj, string key, string text) {
    if (text.Length == 0) {
      obj.Remove(key);
    } else {
      obj[key] = text;
    }
  }

  internal static void SetList(JsonObject obj, string key, IEnumerable<string> items) {
    List<string> list = [.. items.Where(i => i.Length > 0)];
    if (list.Count == 0) {
      if (!(obj[key] is JsonArray { Count: 0 })) {
        obj.Remove(key);
      }

      return;
    }

    obj[key] = new JsonArray([.. list.Select(i => (JsonNode?)JsonValue.Create(i))]);
  }

  internal static string Str(JsonObject obj, string key, string path) => obj[key] switch {
    null when !obj.ContainsKey(key) => "",
    JsonValue v when v.TryGetValue(out string? s) => s,
    _ => throw new PackageDraftException($"{path} is not a string."),
  };

  internal static List<string> Strs(JsonObject obj, string key, string path) {
    if (!obj.ContainsKey(key)) {
      return [];
    }

    if (obj[key] is not JsonArray arr) {
      throw new PackageDraftException($"{path} is not an array of strings.");
    }

    List<string> result = [];
    for (int i = 0; i < arr.Count; i++) {
      result.Add(arr[i] is JsonValue v && v.TryGetValue(out string? s)
          ? s
          : throw new PackageDraftException($"{path}[{i}] is not a string."));
    }

    return result;
  }

  internal static JsonObject? Obj(JsonObject obj, string key, string path) =>
      !obj.ContainsKey(key) ? null
          : obj[key] as JsonObject ?? throw new PackageDraftException($"{path} is not a table.");
}

public sealed class VariantDraft {
  public string Name { get; set; } = "";
  public List<EntryDraft> Entries { get; set; } = [];
}

public sealed class EntryDraft {
  public string Side { get; set; } = "server";
  public string Platform { get; set; } = "win-x64";
  public List<DependencyDraft> Dependencies { get; set; } = [];
  public List<AssetDraft> Assets { get; set; } = [];
  public List<string> Preserve { get; set; } = [];
  public List<string> Purge { get; set; } = [];
  public List<string> PreInstall { get; set; } = [];
  public List<string> PostInstall { get; set; } = [];
  public List<string> PreUninstall { get; set; } = [];
  public List<string> PostUninstall { get; set; } = [];
  public JsonObject? Source { get; set; }

  public static readonly string[] HookNames =
      ["pre_install", "post_install", "pre_uninstall", "post_uninstall"];

  public List<string> Hook(int index) => index switch {
    0 => PreInstall,
    1 => PostInstall,
    2 => PreUninstall,
    _ => PostUninstall,
  };

  internal static EntryDraft Read(JsonNode? node, string path) {
    if (node is not JsonObject obj) {
      throw new PackageDraftException($"{path} is not a table.");
    }

    EntryDraft entry = new() {
      Side = PackageDraft.Str(obj, "side", $"{path}.side"),
      Platform = PackageDraft.Str(obj, "platform", $"{path}.platform"),
      Preserve = PackageDraft.Strs(obj, "preserve", $"{path}.preserve"),
      Purge = PackageDraft.Strs(obj, "purge", $"{path}.purge"),
      Source = obj,
    };
    if (PackageDraft.Obj(obj, "deps", $"{path}.deps") is { } deps) {
      foreach ((string key, JsonNode? value) in deps) {
        entry.Dependencies.Add(new DependencyDraft {
          Package = key,
          Range = value is JsonValue v && v.TryGetValue(out string? r)
              ? r
              : throw new PackageDraftException($"{path}.deps[\"{key}\"] is not a string."),
        });
      }
    }

    if (obj.ContainsKey("assets")) {
      if (obj["assets"] is not JsonArray assets) {
        throw new PackageDraftException($"{path}.assets is not an array of tables.");
      }

      for (int i = 0; i < assets.Count; i++) {
        entry.Assets.Add(AssetDraft.Read(assets[i], $"{path}.assets[{i}]"));
      }
    }

    if (PackageDraft.Obj(obj, "hooks", $"{path}.hooks") is { } hooks) {
      for (int i = 0; i < HookNames.Length; i++) {
        entry.Hook(i).AddRange(
            PackageDraft.Strs(hooks, HookNames[i], $"{path}.hooks.{HookNames[i]}"));
      }
    }

    return entry;
  }

  internal JsonObject ToJson(JsonObject? source) {
    JsonObject result = source?.DeepClone().AsObject() ?? [];
    result["side"] = Side;
    result["platform"] = Platform;

    JsonObject deps = [];
    foreach (DependencyDraft d in Dependencies.Where(d => d.Package.Length > 0)) {
      deps[d.Package] = d.Range;
    }

    if (deps.Count > 0 || result["deps"] is JsonObject { Count: 0 }) {
      result["deps"] = deps;
    } else {
      result.Remove("deps");
    }

    JsonArray assets = new([.. Assets.Select(a => (JsonNode?)a.ToJson(a.Source))]);
    if (assets.Count > 0 || source?["assets"] is JsonArray { Count: 0 }) {
      result["assets"] = assets;
    } else {
      result.Remove("assets");
    }

    PackageDraft.SetList(result, "preserve", Preserve);
    PackageDraft.SetList(result, "purge", Purge);

    JsonObject hooks = result["hooks"] as JsonObject ?? [];
    bool emptyHooks = hooks.Parent is not null && hooks.Count == 0;
    for (int i = 0; i < HookNames.Length; i++) {
      PackageDraft.SetList(hooks, HookNames[i], Hook(i));
    }

    if (hooks.Count > 0 || emptyHooks) {
      if (hooks.Parent is null) {
        result["hooks"] = hooks;
      }
    } else {
      result.Remove("hooks");
    }

    return result;
  }
}

public sealed class DependencyDraft {
  public string Package { get; set; } = "";
  public string Range { get; set; } = "";

  public string Id {
    get {
      string head = Package.Split('#')[0];
      return head.StartsWith('@') || head.Contains('/') ? head : "github.com/LiteLDev/" + head;
    }
  }
}

public sealed class AssetDraft {
  public static readonly string[] Types = ["self", "zip", "mcmod", "mcpack", "mcaddon", "mcworld"];

  public static bool AllowsPlace(string type) =>
      type is not ("mcmod" or "mcpack" or "mcaddon" or "mcworld");

  public string Type { get; set; } = "self";
  public List<string> Urls { get; set; } = [];
  public List<PlaceDraft> Place { get; set; } = [];
  public string? Src { get; set; }
  public JsonObject? Source { get; set; }

  internal static AssetDraft Read(JsonNode? node, string path) {
    if (node is not JsonObject obj) {
      throw new PackageDraftException($"{path} is not a table.");
    }

    AssetDraft asset = new() {
      Type = PackageDraft.Str(obj, "type", $"{path}.type"),
      Urls = PackageDraft.Strs(obj, "urls", $"{path}.urls"),
      Src = obj.ContainsKey("src") ? PackageDraft.Str(obj, "src", $"{path}.src") : null,
      Source = obj,
    };
    if (obj.ContainsKey("place")) {
      if (obj["place"] is not JsonArray place) {
        throw new PackageDraftException($"{path}.place is not an array of tables.");
      }

      for (int i = 0; i < place.Count; i++) {
        if (place[i] is not JsonObject m) {
          throw new PackageDraftException($"{path}.place[{i}] is not a table.");
        }

        asset.Place.Add(new PlaceDraft {
          Src = PackageDraft.Str(m, "src", $"{path}.place[{i}].src"),
          Dest = PackageDraft.Str(m, "dest", $"{path}.place[{i}].dest"),
          Source = m,
        });
      }
    }

    return asset;
  }

  internal JsonObject ToJson(JsonObject? source) {
    JsonObject result = source?.DeepClone().AsObject() ?? [];
    result["type"] = Type;
    if (Type != "self" || result.ContainsKey("urls")) {
      PackageDraft.SetList(result, "urls", Urls);
    }

    if (Src is { Length: > 0 }) {
      result["src"] = Src;
    } else {
      result.Remove("src");
    }

    JsonArray place = [];
    foreach (PlaceDraft member in Place) {
      JsonObject value = member.Source?.DeepClone().AsObject() ?? [];
      value["src"] = member.Src;
      value["dest"] = member.Dest;
      place.Add((JsonNode)value);
    }

    if (place.Count > 0 || (result["place"] is JsonArray { Count: 0 } && AllowsPlace(Type))) {
      result["place"] = place;
    } else {
      result.Remove("place");
    }

    return result;
  }
}

public sealed class PlaceDraft {
  public string Src { get; set; } = "";
  public string Dest { get; set; } = "";
  public JsonObject? Source { get; set; }
}

public sealed record PackageFileText(
    string Path, string? Text, JsonObject? Written, bool Bom = false) {
  public bool Exists => Text is not null;
}

public sealed record PackageFileUpdate(string Text, bool KeepsText, bool Changed);

public static class PackageFileStore {
  public const string FileName = "lip.toml";
  private static readonly UTF8Encoding s_strictUtf8 = new(false, true);

  public static PackageFileText Read(IFileSystem fs, string directory) {
    string path = fs.Path.Join(directory, FileName);
    if (!fs.File.Exists(path)) {
      return new PackageFileText(path, null, null);
    }

    byte[] bytes = fs.File.ReadAllBytes(path);
    bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
    string text = s_strictUtf8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
    TomlTable table = TomlSerializer.Deserialize<TomlTable>(text, CliTomlContext.Default)
        ?? throw new PackageDraftException("The file is not a valid TOML document.");
    JsonObject json = ToJsonObject(table);
    return new PackageFileText(path, text, json, bom);
  }

  public static PackageFileUpdate Update(PackageFileText file, PackageDraft draft) {
    JsonObject next = draft.ToJson(file.Written);
    if (file.Text is not null && file.Written is not null && JsonNode.DeepEquals(file.Written, next)) {
      return new PackageFileUpdate(file.Text, KeepsText: true, Changed: false);
    }

    if (file.Text is not null && file.Written is not null) {
      Draft d = PackageDraftFactory.Open(Encoding.UTF8.GetBytes(file.Text));
      ApplyDiff(d, "", file.Written, next);
      string patched = Encoding.UTF8.GetString(d.Save());
      string fresh = SerializeToml(next);
      return new PackageFileUpdate(patched, KeepsText: patched != fresh, Changed: true);
    }

    string serialized = SerializeToml(next);
    return new PackageFileUpdate(serialized, KeepsText: !file.Exists, Changed: true);
  }

  private static void ApplyDiff(Draft draft, string prefix, JsonObject before, JsonObject after) {
    foreach ((string key, _) in before) {
      if (!after.ContainsKey(key)) {
        string k = prefix.Length == 0 ? QuoteKey(key) : $"{prefix}.{QuoteKey(key)}";
        draft.Set(k, null);
      }
    }

    foreach ((string key, JsonNode? nextVal) in after) {
      string k = prefix.Length == 0 ? QuoteKey(key) : $"{prefix}.{QuoteKey(key)}";
      if (nextVal is null) {
        if (before.ContainsKey(key)) {
          draft.Set(k, null);
        }

        continue;
      }

      JsonNode? prevVal = before[key];
      if (prevVal is not null && JsonNode.DeepEquals(prevVal, nextVal)) {
        continue;
      }

      if (prevVal is JsonObject prevObj && nextVal is JsonObject nextObj) {
        ApplyDiff(draft, k, prevObj, nextObj);
      } else {
        draft.Set(k, ToTomlValue(nextVal));
      }
    }
  }

  public static bool Unchanged(IFileSystem fs, PackageFileText file) {
    if (!fs.File.Exists(file.Path)) {
      return !file.Exists;
    }

    if (!file.Exists) {
      return false;
    }

    byte[] bytes = fs.File.ReadAllBytes(file.Path);
    bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
    string text = s_strictUtf8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
    return text == file.Text && bom == file.Bom;
  }

  public static void Write(IFileSystem fs, PackageFileText file, string text) {
    byte[] body = Encoding.UTF8.GetBytes(text);
    byte[] outBytes = file.Bom ? [0xEF, 0xBB, 0xBF, .. body] : body;
    string temp = file.Path + ".tmp";
    fs.File.WriteAllBytes(temp, outBytes);
    try {
      fs.File.Move(temp, file.Path, overwrite: true);
    }
    catch {
      try {
        fs.File.Delete(temp);
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      }

      throw;
    }
  }

  public static string QuoteKey(string key) =>
      key.Length > 0 && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')
          ? key
          : JsonValue.Create(key).ToJsonString();

  public static string Inline(JsonNode node) => node.ToJsonString();

  internal static string SerializeToml(JsonObject root) {
    Draft d = PackageDraftFactory.Open();
    d.Set("format", "4");
    ApplyObject(d, "", root);
    return Encoding.UTF8.GetString(d.Save());
  }

  private static void ApplyObject(Draft draft, string prefix, JsonObject obj) {
    foreach ((string key, JsonNode? value) in obj) {
      string k = prefix.Length == 0 ? QuoteKey(key) : $"{prefix}.{QuoteKey(key)}";
      if (value is null) {
        continue;
      }

      if (value is JsonObject sub && sub.Count > 0) {
        ApplyObject(draft, k, sub);
      } else {
        draft.Set(k, ToTomlValue(value));
      }
    }
  }

  private static string ToTomlValue(JsonNode node) => node switch {
    JsonValue v => v.ToJsonString(),
    JsonArray a => "[" + string.Join(", ", a.Where(x => x is not null).Select(x => ToTomlValue(x!))) + "]",
    JsonObject o => "{ " + string.Join(", ", o.Where(kv => kv.Value is not null)
        .Select(kv => $"{QuoteKey(kv.Key)} = {ToTomlValue(kv.Value!)}")) + " }",
    _ => "\"\"",
  };

  private static JsonObject ToJsonObject(TomlTable table) {
    JsonObject obj = [];
    foreach ((string k, object v) in table) {
      obj[k] = ToJsonNode(v);
    }

    return obj;
  }

  private static JsonNode? ToJsonNode(object? value) => value switch {
    null => null,
    TomlTable t => ToJsonObject(t),
    TomlTableArray ta => new JsonArray([.. ta.Select(t => (JsonNode?)ToJsonObject(t))]),
    TomlArray a => new JsonArray([.. a.Select(ToJsonNode)]),
    string s => JsonValue.Create(s),
    bool b => JsonValue.Create(b),
    long l => JsonValue.Create(l),
    int i => JsonValue.Create(i),
    double d => JsonValue.Create(d),
    _ => JsonValue.Create(value.ToString()),
  };
}

public static partial class PackageDraftChecks {
  public static bool IsTemplate(string text) => text.Contains("{{", StringComparison.Ordinal);

  public static DraftProblem? Id(string id) =>
      id.Length == 0 ? new DraftProblem(DraftProblemKind.Required)
      : IsTemplate(id) ? null
      : Ids.IsValidId(id) ? null
      : new DraftProblem(DraftProblemKind.NotModulePath);

  public static DraftProblem? Version(string version) {
    if (version.Length == 0) {
      return new DraftProblem(DraftProblemKind.Required);
    }

    if (IsTemplate(version)) {
      return null;
    }

    if (version.Length > 1 && version[0] is 'v' or 'V' && Versions.Parse(version[1..]) is not null) {
      return new DraftProblem(DraftProblemKind.LeadingV, version[1..]);
    }

    return Versions.Parse(version) is not null ? null : new DraftProblem(DraftProblemKind.NotVersion);
  }

  public static DraftProblem? Logo(string logo) =>
      logo.Length == 0 || IsTemplate(logo) || logo.StartsWith("https://", StringComparison.Ordinal)
          ? null
          : new DraftProblem(DraftProblemKind.NotHttps);

  public static DraftProblem? VariantName(string name, IEnumerable<string> all) {
    if (!IsTemplate(name) && !Ids.IsValidVariant(name)) {
      return new DraftProblem(DraftProblemKind.NotVariant);
    }

    return all.Count(v => v == name) > 1
        ? new DraftProblem(DraftProblemKind.DuplicateVariant)
        : null;
  }

  public static DraftProblem? Side(string side) =>
      side.Length == 0 ? new DraftProblem(DraftProblemKind.Required)
      : IsTemplate(side) || side is "server" or "client" ? null
      : new DraftProblem(DraftProblemKind.NotSide);

  public static DraftProblem? Platform(EntryDraft entry, IReadOnlyList<EntryDraft> entries) {
    if (entry.Platform.Length == 0) {
      return new DraftProblem(DraftProblemKind.Required);
    }

    if (IsTemplate(entry.Platform)) {
      return null;
    }

    if (entry.Platform is "server" or "client") {
      return new DraftProblem(DraftProblemKind.OldPlatform);
    }

    if (!RidRegex().IsMatch(entry.Platform)) {
      return new DraftProblem(DraftProblemKind.NotPlatform);
    }

    return entries.Count(e => e.Side == entry.Side && e.Platform == entry.Platform) > 1
        ? new DraftProblem(DraftProblemKind.DuplicateEnvironment)
        : null;
  }

  public static DraftProblem? DependencyKey(
      DependencyDraft dep, IReadOnlyList<DependencyDraft> all) {
    if (dep.Package.Length == 0) {
      return new DraftProblem(DraftProblemKind.Required);
    }

    if (IsTemplate(dep.Package)) {
      return null;
    }

    if (dep.Package.StartsWith('@')) {
      return dep.Package is "@modpack" or "@library"
          ? null
          : new DraftProblem(DraftProblemKind.IgnoredFakeDependency);
    }

    try {
      DependencyKey classified = Ids.ClassifyDependency(dep.Package, "*");
      if (all.Count(d => !d.Package.StartsWith('@')
          && Ids.PackageKey(d.Package) == Ids.PackageKey(dep.Package)) > 1) {
        return new DraftProblem(DraftProblemKind.DuplicateDependency);
      }

      _ = classified;
      return null;
    }
    catch (LipException ex) {
      return new DraftProblem(DraftProblemKind.NotDependencyKey, ex.Message);
    }
  }

  public static DraftProblem? DependencyRange(DependencyDraft dep) {
    if (dep.Package.StartsWith('@')) {
      return dep.Package is "@modpack" or "@library" && dep.Range != "*"
          ? new DraftProblem(DraftProblemKind.NotFakeDependencyRange)
          : null;
    }

    return Range(dep.Range);
  }

  public static DraftProblem? Range(string range) =>
      range.Length == 0 ? new DraftProblem(DraftProblemKind.Required)
      : IsTemplate(range) ? null
      : SemVersionRange.TryParse(range, out _) ? null
      : new DraftProblem(DraftProblemKind.NotRange);

  public static DraftProblem? AssetType(string type) =>
      type.Length == 0 ? new DraftProblem(DraftProblemKind.Required)
      : AssetDraft.Types.Contains(type) ? null
      : new DraftProblem(DraftProblemKind.NotAssetType);

  public static DraftProblem? Urls(AssetDraft asset) =>
      asset.Type != "self" && string.IsNullOrEmpty(asset.Src)
      && !asset.Urls.Any(u => u.Length > 0)
          ? new DraftProblem(DraftProblemKind.UrlsRequired)
          : null;

  public static DraftProblem? Url(string url) =>
      url.Length == 0 || IsTemplate(url) || url.StartsWith("https://", StringComparison.Ordinal)
          ? null
          : new DraftProblem(DraftProblemKind.NotHttpsUrl);

  public static DraftProblem? Mcmod(AssetDraft asset, IReadOnlyList<AssetDraft> all, bool modpack) =>
      !modpack && asset.Type == "mcmod" && all.Count(a => a.Type == "mcmod") > 1
          ? new DraftProblem(DraftProblemKind.SecondMcmod)
          : null;

  public static DraftProblem? PlaceAllowed(AssetDraft asset) =>
      asset.Place.Count > 0 && !AssetDraft.AllowsPlace(asset.Type)
          ? new DraftProblem(DraftProblemKind.PlaceNotAllowed)
          : null;

  public static DraftProblem? Src(PlaceDraft place) {
    if (IsTemplate(place.Src)) {
      return null;
    }

    if (place.Src.StartsWith('/') || place.Src.Contains('\\') || place.Src.Split('/').Contains("..")) {
      return new DraftProblem(DraftProblemKind.NotPath, "relative path without '..'");
    }

    return null;
  }

  public static DraftProblem? Dest(PlaceDraft place) {
    if (IsTemplate(place.Dest) || IsTemplate(place.Src)) {
      return null;
    }

    if (place.Dest.StartsWith('/') || place.Dest.Contains('\\') || place.Dest.Split('/').Contains("..")) {
      return new DraftProblem(DraftProblemKind.NotPath, "relative path without '..'");
    }

    bool dirSrc = place.Src.Length == 0 || place.Src.EndsWith('/')
        || place.Src.IndexOfAny(['*', '?', '[']) >= 0;
    if (dirSrc && place.Dest.Length > 0 && !place.Dest.EndsWith('/')) {
      return new DraftProblem(DraftProblemKind.DestMustBeDirectory);
    }

    if (!dirSrc && (place.Dest.Length == 0 || place.Dest.EndsWith('/'))) {
      return new DraftProblem(DraftProblemKind.DestMustBeFile);
    }

    return null;
  }

  public static DraftProblem? Glob(string glob) {
    if (glob.Length == 0 || IsTemplate(glob)) {
      return null;
    }

    try {
      _ = DotNet.Globbing.Glob.Parse(glob);
      return null;
    }
    catch (Exception ex) {
      return new DraftProblem(DraftProblemKind.NotGlob, ex.Message);
    }
  }

  public static bool HasProblems(PackageDraft draft) {
    if (Id(draft.Id) is not null || Version(draft.Version) is not null
        || Logo(draft.Logo) is not null || draft.Variants.Count == 0) {
      return true;
    }

    List<string> names = [.. draft.Variants.Select(v => v.Name)];
    foreach (VariantDraft v in draft.Variants) {
      if (VariantName(v.Name, names) is not null || v.Entries.Count == 0) {
        return true;
      }

      foreach (EntryDraft e in v.Entries) {
        if (Side(e.Side) is not null || Platform(e, v.Entries) is not null) {
          return true;
        }

        bool modpack = e.Dependencies.Any(d => d.Package == "@modpack");
        foreach (DependencyDraft d in e.Dependencies) {
          DraftProblem? k = DependencyKey(d, e.Dependencies);
          if ((k is not null && k.Kind != DraftProblemKind.IgnoredFakeDependency)
              || DependencyRange(d) is not null) {
            return true;
          }
        }

        if (e.Preserve.Any(g => Glob(g) is not null) || e.Purge.Any(g => Glob(g) is not null)) {
          return true;
        }

        foreach (AssetDraft a in e.Assets) {
          if (AssetType(a.Type) is not null || Urls(a) is not null
              || a.Urls.Any(u => Url(u) is not null) || Mcmod(a, e.Assets, modpack) is not null
              || PlaceAllowed(a) is not null
              || a.Place.Any(p => Src(p) is not null || Dest(p) is not null)) {
            return true;
          }
        }
      }
    }

    return false;
  }

  public static string? Document(JsonObject json) {
    try {
      string toml = PackageFileStore.SerializeToml(json);
      _ = PackageFile.Parse(Encoding.UTF8.GetBytes(toml));
      return null;
    }
    catch (LipException ex) {
      return ex.Message;
    }
  }

  [GeneratedRegex(@"^[a-z0-9]+(-[a-z0-9]+)*\z")]
  private static partial Regex RidRegex();
}

public enum RangePreset {
  Patch,
  Minor,
  Exact,
  AtLeast,
  Any,
}

public static class RangePresets {
  public static IReadOnlyList<RangePreset> All { get; } = [
    RangePreset.Patch,
    RangePreset.Minor,
    RangePreset.Exact,
    RangePreset.AtLeast,
    RangePreset.Any,
  ];

  public static string Of(RangePreset preset, SemVersion v) => preset switch {
    RangePreset.Patch => $"~{v}",
    RangePreset.Minor => $"^{v}",
    RangePreset.Exact => v.ToString(),
    RangePreset.AtLeast => $">={v}",
    _ => "*",
  };

  public static RangePreset? Match(string range, SemVersion version) {
    string trimmed = range.Trim();
    foreach (RangePreset preset in All) {
      if (Of(preset, version) == trimmed) {
        return preset;
      }
    }

    return null;
  }

  public static SemVersion? Start(string range) {
    string s = range.Trim().TrimStart('~', '^', '>', '<', '=');
    int space = s.IndexOf(' ');
    if (space >= 0) {
      s = s[..space];
    }

    return SemVersion.TryParse(s, SemVersionStyles.Strict, out SemVersion? v) ? v : null;
  }
}

public sealed record PackageLookup(
    IReadOnlyList<SemVersion> Versions,
    Detail? Detail = null,
    string? Error = null) {
  public static PackageLookup Of(IEnumerable<SemVersion> versions) =>
      new([.. versions.OrderDescending(SemVersion.PrecedenceComparer)]);

  public static PackageLookup Of(Detail detail) {
    List<SemVersion> versions = [];
    foreach (DetailVersion v in detail.Versions) {
      if (SemVersion.TryParse(v.Version, SemVersionStyles.Strict, out SemVersion? sv)) {
        versions.Add(sv);
      }
    }

    return new([.. versions.OrderDescending(SemVersion.PrecedenceComparer)], detail);
  }

  public static PackageLookup Failed(string error) => new([], null, error);

  public IReadOnlyList<SemVersion> VersionsOf(string variant) {
    if (Detail is null) {
      return Versions;
    }

    List<SemVersion> list = [];
    foreach (DetailVersion v in Detail.Versions) {
      if (Catalog.OfferedVariants(v, "server", "").Contains(variant)
          && SemVersion.TryParse(v.Version, SemVersionStyles.Strict, out SemVersion? sv)) {
        list.Add(sv);
      }
    }

    return list;
  }
}

public enum RemoteStatus { Valid, Invalid, Unknown }

public enum RemoteReason { NewestInRange, NoVersionInRange, NotFound, NoVariant, CannotCheck }

public sealed record RemoteCheck(RemoteStatus Status, RemoteReason Reason, string? Detail = null);

public static class DependencyChecks {
  public static string Variant(string key) {
    int hash = key.IndexOf('#');
    return hash < 0 ? "" : key[(hash + 1)..];
  }

  public static RemoteCheck Check(DependencyDraft dep, PackageLookup lookup) {
    if (lookup.Error is { } error) {
      return new RemoteCheck(RemoteStatus.Unknown, RemoteReason.CannotCheck, error);
    }

    if (lookup.Versions.Count == 0) {
      return new RemoteCheck(RemoteStatus.Invalid, RemoteReason.NotFound);
    }

    string variant = Variant(dep.Package);
    IReadOnlyList<SemVersion> versions = lookup.VersionsOf(variant);
    if (versions.Count == 0 && lookup.Detail is not null) {
      return new RemoteCheck(RemoteStatus.Invalid, RemoteReason.NoVariant, variant);
    }

    if (!SemVersionRange.TryParse(dep.Range, out SemVersionRange? range)) {
      return new RemoteCheck(RemoteStatus.Invalid, RemoteReason.NoVersionInRange);
    }

    SemVersion? hit = versions.FirstOrDefault(v => range!.Contains(v));
    return hit is not null
        ? new RemoteCheck(RemoteStatus.Valid, RemoteReason.NewestInRange, hit.ToString())
        : new RemoteCheck(
            RemoteStatus.Invalid, RemoteReason.NoVersionInRange, versions.FirstOrDefault()?.ToString());
  }
}

public enum PredictionOutcome { Installs, Fails, Unknown }

public enum PredictionReason {
  HasEntry,
  NoEntry,
  GameInRange,
  GameOutOfRange,
  LoaderInRange,
  LoaderOutOfRange,
  NoLoader,
  LoaderNotForGame,
  WouldInstall,
  NoVersionInRange,
  NoVersionFits,
  CompatibilityUnknown,
  CannotCheck,
}

public sealed record Prediction(
    string Package, PredictionOutcome Outcome, PredictionReason Reason, string? Detail = null);

public static class InstallPrediction {
  public static EntryDraft? Entry(PackageDraft draft, string variant) =>
      draft.Variants.FirstOrDefault(v => v.Name == variant)?.Entries
          .FirstOrDefault(e => e.Side == "server" && e.Platform == GameSetup.ServerPlatform);

  public static Prediction Self(PackageDraft draft, string variant) {
    string id = string.IsNullOrEmpty(draft.Id) ? "(this package)" : draft.Id;
    return Entry(draft, variant) is not null
        ? new Prediction(id, PredictionOutcome.Installs, PredictionReason.HasEntry)
        : new Prediction(id, PredictionOutcome.Fails, PredictionReason.NoEntry);
  }

  public static Prediction Dependency(
      DependencyDraft dep, SemVersion game, SemVersion? loader, PackageLookup lookup) {
    if (GameSetup.IsGameId(dep.Id)) {
      GameVersion gv = Versions.ParseGame(game.ToString())
          ?? new GameVersion(
              game.ToString(),
              $"{game.Major}.{game.Minor}.{game.Patch}",
              game.IsPrerelease ? game.ToString() : null,
              "windows");
      return Versions.GameSatisfies(gv, dep.Range)
          ? new Prediction(dep.Package, PredictionOutcome.Installs, PredictionReason.GameInRange, dep.Range)
          : new Prediction(dep.Package, PredictionOutcome.Fails, PredictionReason.GameOutOfRange, dep.Range);
    }

    if (GameSetup.IsLoaderRepository(dep.Id)) {
      if (loader is null) {
        return new Prediction(dep.Package, PredictionOutcome.Fails, PredictionReason.NoLoader);
      }

      if (!Versions.Satisfies(loader.ToString(), dep.Range)) {
        return new Prediction(
            dep.Package, PredictionOutcome.Fails, PredictionReason.LoaderOutOfRange, dep.Range);
      }

      if (lookup.Detail is { } detail) {
        DetailVersion? ver = detail.Versions.FirstOrDefault(
            v => string.Equals(v.Version, loader.ToString(), StringComparison.Ordinal));
        if (ver is not null) {
          GameVersion gvLoader = Versions.ParseGame(game.ToString())
              ?? new GameVersion(
                  game.ToString(),
                  $"{game.Major}.{game.Minor}.{game.Patch}",
                  game.IsPrerelease ? game.ToString() : null,
                  "windows");
          if (!Catalog.Fits(ver, "", gvLoader, null)) {
            return new Prediction(
                dep.Package, PredictionOutcome.Fails, PredictionReason.LoaderNotForGame);
          }
        }
      }

      return new Prediction(
          dep.Package, PredictionOutcome.Installs, PredictionReason.LoaderInRange, dep.Range);
    }

    if (lookup.Error is { } error) {
      return new Prediction(dep.Package, PredictionOutcome.Unknown, PredictionReason.CannotCheck, error);
    }

    string variant = DependencyChecks.Variant(dep.Package);
    IReadOnlyList<SemVersion> versions = lookup.VersionsOf(variant);
    List<SemVersion> inRange = [.. versions.Where(v => Versions.Satisfies(v.ToString(), dep.Range))];
    if (inRange.Count == 0) {
      return new Prediction(dep.Package, PredictionOutcome.Fails, PredictionReason.NoVersionInRange);
    }

    if (lookup.Detail is null) {
      return new Prediction(
          dep.Package, PredictionOutcome.Unknown, PredictionReason.CompatibilityUnknown,
          inRange[0].ToString());
    }

    GameVersion gv2 = Versions.ParseGame(game.ToString())
        ?? new GameVersion(
            game.ToString(),
            $"{game.Major}.{game.Minor}.{game.Patch}",
            game.IsPrerelease ? game.ToString() : null,
            "windows");
    foreach (SemVersion candidate in inRange) {
      DetailVersion? dv = lookup.Detail.Versions.FirstOrDefault(v => v.Version == candidate.ToString());
      if (dv is not null && Catalog.Fits(dv, variant, gv2, loader?.ToString())) {
        return new Prediction(
            dep.Package, PredictionOutcome.Installs, PredictionReason.WouldInstall,
            candidate.ToString());
      }
    }

    return new Prediction(
        dep.Package, PredictionOutcome.Fails, PredictionReason.NoVersionFits, inRange[0].ToString());
  }
}
