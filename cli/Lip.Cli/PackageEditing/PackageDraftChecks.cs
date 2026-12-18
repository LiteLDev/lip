using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Lip.Cli.Internal;
using Lip.Sdk;
using Lip.Sdk.Ids;
using Lip.Sdk.PackageFile;
using Semver;

namespace Lip.Cli.PackageEditing;

internal enum DraftProblemKind {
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

internal sealed record DraftProblem(DraftProblemKind Kind, string? Detail = null);

internal static partial class PackageDraftChecks {
  public static bool IsTemplate(string text) => text.Contains("{{", StringComparison.Ordinal);

  public static DraftProblem? Id(string id) {
    if (id.Length == 0) {
      return new DraftProblem(DraftProblemKind.Required);
    }

    if (IsTemplate(id)) {
      return null;
    }

    return Ids.IsValidId(id) ? null : new DraftProblem(DraftProblemKind.NotModulePath);
  }

  public static DraftProblem? Version(string version) {
    if (version.Length == 0) {
      return new DraftProblem(DraftProblemKind.Required);
    }

    if (IsTemplate(version)) {
      return null;
    }

    if (SemVersion.TryParse(version, SemVersionStyles.Strict, out _)) {
      return null;
    }

    return version.StartsWith('v') && SemVersion.TryParse(version[1..], SemVersionStyles.Strict, out _)
        ? new DraftProblem(DraftProblemKind.LeadingV, version[1..])
        : new DraftProblem(DraftProblemKind.NotVersion);
  }

  public static DraftProblem? Logo(string logo) =>
      logo.Length == 0 || IsTemplate(logo) || logo.StartsWith("https://", StringComparison.Ordinal)
          ? null
          : new DraftProblem(DraftProblemKind.NotHttps);

  public static DraftProblem? VariantName(string name, IEnumerable<string> all) {
    if (name.Length > 0 && !Ids.IsValidVariant(name)) {
      return new DraftProblem(DraftProblemKind.NotVariant);
    }

    return all.Count(other => other == name) > 1
        ? new DraftProblem(DraftProblemKind.DuplicateVariant)
        : null;
  }

  public static DraftProblem? Side(string side) =>
      IsTemplate(side) || side is "server" or "client"
          ? null
          : new DraftProblem(DraftProblemKind.NotSide);

  public static DraftProblem? Platform(EntryDraft entry, IEnumerable<EntryDraft> variant) {
    if (entry.Platform.Length == 0) {
      return new DraftProblem(DraftProblemKind.Required);
    }

    if (IsTemplate(entry.Platform)) {
      return null;
    }

    if (entry.Platform is "server" or "client") {
      return new DraftProblem(DraftProblemKind.OldPlatform);
    }

    if (!PlatformRegex().IsMatch(entry.Platform)) {
      return new DraftProblem(DraftProblemKind.NotPlatform);
    }

    return variant.Count(other => other.Side == entry.Side && other.Platform == entry.Platform) > 1
        ? new DraftProblem(DraftProblemKind.DuplicateEnvironment)
        : null;
  }

  public static DraftProblem? DependencyKey(DependencyDraft dependency, IEnumerable<DependencyDraft> entry) {
    if (dependency.Package.Length == 0) {
      return new DraftProblem(DraftProblemKind.Required);
    }

    DependencyKey classified;
    try {
      classified = Ids.ClassifyDependency(
          dependency.Package,
          dependency.Package is CliDepKinds.Modpack or CliDepKinds.Library ? "*" : "*");
    }
    catch (LipException ex) {
      return new DraftProblem(DraftProblemKind.NotDependencyKey, ex.Message);
    }

    if (classified.Kind == "ignored") {
      return new DraftProblem(DraftProblemKind.IgnoredFakeDependency);
    }

    if (classified.Kind == "fake") {
      return entry.Count(other => other.Package == dependency.Package) > 1
          ? new DraftProblem(DraftProblemKind.DuplicateDependency)
          : null;
    }

    string key = CliDepKinds.ExpandShorthand(dependency.Package);
    return entry.Count(other => !CliDepKinds.IsFake(other.Package)
        && CliPackageNames.AreEqual(CliDepKinds.ExpandShorthand(other.Package), key)) > 1
        ? new DraftProblem(DraftProblemKind.DuplicateDependency)
        : null;
  }

  public static DraftProblem? DependencyRange(DependencyDraft dependency) =>
      dependency.Package.StartsWith('@')
          ? dependency.Package is CliDepKinds.Modpack or CliDepKinds.Library
              ? dependency.Range == CliDepKinds.FakeRange
                  ? null
                  : new DraftProblem(DraftProblemKind.NotFakeDependencyRange)
              : null
          : Range(dependency.Range);

  public static DraftProblem? Range(string range) {
    if (range.Length == 0) {
      return new DraftProblem(DraftProblemKind.Required);
    }

    if (IsTemplate(range)) {
      return null;
    }

    try {
      _ = SemVersionRange.Parse(range);
      return null;
    }
    catch (FormatException ex) {
      return new DraftProblem(DraftProblemKind.NotRange, ex.Message);
    }
  }

  public static DraftProblem? AssetType(string type) =>
      AssetDraft.Types.Contains(type) || IsTemplate(type)
          ? null
          : new DraftProblem(DraftProblemKind.NotAssetType);

  public static DraftProblem? Urls(AssetDraft asset) =>
      asset.Type != "self" && AssetDraft.Types.Contains(asset.Type)
          && !asset.Urls.Any(url => url.Length > 0)
          && !(asset.Src is { Length: > 0 } && asset.Type != "zip")
          ? new DraftProblem(DraftProblemKind.UrlsRequired)
          : null;

  public static DraftProblem? Url(string url) =>
      url.Length == 0 || IsTemplate(url) || url.StartsWith("https://", StringComparison.Ordinal)
          ? null
          : new DraftProblem(DraftProblemKind.NotHttpsUrl);

  public static DraftProblem? Mcmod(
      AssetDraft asset, IEnumerable<AssetDraft> entry, bool modpack = false) =>
      !modpack && asset.Type == "mcmod"
      && entry.TakeWhile(other => other != asset).Any(o => o.Type == "mcmod")
          ? new DraftProblem(DraftProblemKind.SecondMcmod)
          : null;

  public static DraftProblem? PlaceAllowed(AssetDraft asset) =>
      !AssetDraft.AllowsPlace(asset.Type) && asset.Place.Count > 0
          ? new DraftProblem(DraftProblemKind.PlaceNotAllowed)
          : null;

  public static DraftProblem? Src(PlaceDraft place) {
    if (IsTemplate(place.Src)) {
      return null;
    }

    if (PathRule(place.Src) is { } rule) {
      return new DraftProblem(DraftProblemKind.NotPath, rule);
    }

    if (HasGlobMetacharacters(place.Src) && ValidateGlob(place.Src) is { } globError) {
      return new DraftProblem(DraftProblemKind.NotGlob, globError);
    }

    return null;
  }

  public static DraftProblem? Dest(PlaceDraft place) {
    if (IsTemplate(place.Dest) || IsTemplate(place.Src)) {
      return null;
    }

    if (PathRule(place.Dest) is { } rule) {
      return new DraftProblem(DraftProblemKind.NotPath, rule);
    }

    bool directory = place.Dest.Length == 0 || place.Dest.EndsWith('/');
    bool directorySrc = HasGlobMetacharacters(place.Src)
        || place.Src.Length == 0 || place.Src.EndsWith('/');
    return directorySrc && !directory ? new DraftProblem(DraftProblemKind.DestMustBeDirectory)
        : !directorySrc && directory ? new DraftProblem(DraftProblemKind.DestMustBeFile)
        : null;
  }

  public static DraftProblem? Glob(string glob) {
    if (glob.Length == 0 || IsTemplate(glob)) {
      return null;
    }

    return ValidateGlob(glob) is { } error ? new DraftProblem(DraftProblemKind.NotGlob, error) : null;
  }

  private static bool HasGlobMetacharacters(string pattern) =>
      pattern.IndexOfAny(['*', '?', '[']) >= 0;

  private static string? ValidateGlob(string pattern) {
    if (pattern.Length == 0) {
      return "Glob must not be empty.";
    }

    if (pattern.StartsWith('/')) {
      return "Glob must not start with '/'.";
    }

    if (pattern.Contains("//", StringComparison.Ordinal)) {
      return "Glob must not contain '//'.";
    }

    if (pattern.Contains('\\')) {
      return "Glob must not contain '\\'.";
    }

    // Validate bracket expressions.
    for (int i = 0; i < pattern.Length; i++) {
      if (pattern[i] != '[') {
        continue;
      }

      int start = i + 1;
      if (start < pattern.Length && pattern[start] == '!') {
        start++;
      }

      if (start < pattern.Length && pattern[start] == ']') {
        start++;
      }

      int end = pattern.IndexOf(']', start);
      if (end < 0) {
        return "Unclosed '[' in glob.";
      }

      if (i + 1 < pattern.Length && pattern[i + 1] == '^') {
        return "Use '[!...]' rather than '[^...]' for negated bracket expressions.";
      }

      i = end;
    }

    return null;
  }

  private static string? PathRule(string path) => path switch {
    _ when path.StartsWith('/') => "/…",
    _ when DriveLetterRegex().IsMatch(path) => "C:",
    _ when path.Contains("//", StringComparison.Ordinal) => "//",
    _ when path.Contains('\\') => "\\",
    _ when path.Split('/').Contains("..") => "..",
    _ => null,
  };

  public static bool HasProblems(PackageDraft draft) {
    if (Id(draft.Id) is not null || Version(draft.Version) is not null
        || Logo(draft.Logo) is not null) {
      return true;
    }

    if (draft.Variants.Count == 0) {
      return true;
    }

    List<string> names = [.. draft.Variants.Select(v => v.Name)];
    foreach (VariantDraft variant in draft.Variants) {
      if (VariantName(variant.Name, names) is not null || variant.Entries.Count == 0) {
        return true;
      }

      foreach (EntryDraft entry in variant.Entries) {
        if (Side(entry.Side) is not null || Platform(entry, variant.Entries) is not null
            || entry.Dependencies.Any(d =>
                DependencyKey(d, entry.Dependencies)
                    is { Kind: not DraftProblemKind.IgnoredFakeDependency }
                || DependencyRange(d) is not null)
            || entry.Preserve.Concat(entry.Purge).Any(g => Glob(g) is not null)) {
          return true;
        }

        foreach (AssetDraft asset in entry.Assets) {
          if (AssetType(asset.Type) is not null || Urls(asset) is not null
              || asset.Urls.Any(u => Url(u) is not null) || Mcmod(asset, entry.Assets) is not null
              || PlaceAllowed(asset) is not null
              || asset.Place.Any(p => Src(p) is not null || Dest(p) is not null)) {
            return true;
          }
        }
      }
    }

    return false;
  }

  public static string? Document(JsonObject written) {
    try {
      byte[] bytes = TomlJson.SerializeToUtf8Bytes(
          System.Text.Json.JsonDocument.Parse(written.ToJsonString()).RootElement);
      _ = PackageFile.Parse(bytes);
      return null;
    }
    catch (LipException ex) {
      return ex.InnerException is { } inner && ex.Message.EndsWith(':')
          ? $"{ex.Message} {inner.Message}"
          : ex.Message;
    }
  }

  [GeneratedRegex(@"^[A-Za-z0-9_]+(?:[.-][A-Za-z0-9_]+)*\z")]
  private static partial Regex PlatformRegex();

  [GeneratedRegex(@"^[A-Za-z]:")]
  private static partial Regex DriveLetterRegex();
}
