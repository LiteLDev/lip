using System.Globalization;
using System.IO.Abstractions;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Json;
using Lip.Sdk.Mcmod;

namespace Lip.Sdk.PackageFile;

/// Operations and constants of the module packagefile (prot/lip-sdk.3.scd, "packagefile";
/// prot/lip.toml.5.scd; prot/state.json.5.scd).
public static class PackageFile {
  /// The state file path relative to a workspace: .lip/state.json.
  public const string StateFileName = ".lip/state.json";

  /// The journal file path relative to a workspace: .lip/journal.
  public const string JournalFileName = ".lip/journal";

  /// The workspace lock file path relative to a workspace: .lip/lock.
  public const string LockFileName = ".lip/lock";

  /// Parses a lip.toml document with its templates rendered (prot/lip.toml.5.scd).
  public static PackageFileDocument Parse(byte[] text) {
    ArgumentNullException.ThrowIfNull(text);
    using JsonDocument doc = PackageFileParser.ParseToml(text);
    Mcmod.PackageFileDocument parsed = PackageFileParser.Parse(doc.RootElement);
    return FromInternal(parsed);
  }

  /// Reads the state file of workspace (prot/state.json.5.scd); null when none exists.
  public static StateFile? ReadState(string workspace) {
    ArgumentNullException.ThrowIfNull(workspace);
    IFileSystem fs = SdkTestHooks.FileSystemForPath(workspace);
    LockFile? lockFile = new LockStore(fs).LoadSynchronously(workspace);
    return lockFile is null ? null : FromInternalState(lockFile);
  }

  /// Initializes lip.toml in directory (prot/lip-pkg.1.scd, "lip pkg init").
  public static async Task<PackageFileDocument> InitAsync(
      string directory,
      InitOptions options,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(directory);
    ArgumentNullException.ThrowIfNull(options);
    if (!PackageIds.IsValid(options.Id)) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          $"'{options.Id}' is not a valid package id.");
    }

    try {
      IFileSystem fs = SdkTestHooks.FileSystemForPath(directory);
      await PackageFiles.InitAsync(fs, directory, options.Id, cancellationToken);
      byte[] written = await fs.File.ReadAllBytesAsync(
          fs.Path.Join(directory, PackageFormat.FileName), cancellationToken);
      return Parse(written);
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Package init was cancelled.", ex);
    }
    catch (LipException) {
      throw;
    }
    catch (Exception ex) {
      throw new LipException(ErrorCodes.PkgOperationFailed, ex.Message, ex);
    }
  }

  /// Migrates tooth.json in directory to lip.toml (prot/lip-compatibility.7.scd, "lip pkg
  /// migrate").
  public static async Task<PackageFileDocument> MigrateAsync(
      string directory,
      IAsker answer,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(directory);
    ArgumentNullException.ThrowIfNull(answer);
    try {
      IFileSystem fs = SdkTestHooks.FileSystemForPath(directory);
      IReadOnlyList<string> notes = await PackageFiles.MigrateAsync(
          fs, directory, new AskerInteraction(answer), cancellationToken);
      foreach (string note in notes) {
        answer.Note(note);
      }

      byte[] written = await fs.File.ReadAllBytesAsync(
          fs.Path.Join(directory, PackageFormat.FileName), cancellationToken);
      return Parse(written);
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Package migration was cancelled.", ex);
    }
    catch (LipException) {
      throw;
    }
    catch (Exception ex) {
      throw new LipException(ErrorCodes.PkgOperationFailed, ex.Message, ex);
    }
  }

  /// Opens a Draft editor over an existing lip.toml, or a new draft when text is null
  /// (prot/lip-tui.1.scd, "Package file").
  public static Draft Draft(byte[]? text = null) => new(text);

  internal static PackageFileDocument FromInternal(Mcmod.PackageFileDocument doc) {
    JsonElement root = doc.Json;
    Info? info = null;
    if (root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty("info", out JsonElement infoEl)
        && infoEl.ValueKind == JsonValueKind.Object) {
      string? name = infoEl.TryGetProperty("name", out JsonElement n) && n.ValueKind == JsonValueKind.String
          ? n.GetString()
          : null;
      string? desc = infoEl.TryGetProperty("description", out JsonElement d) && d.ValueKind == JsonValueKind.String
          ? d.GetString()
          : null;
      string? logo = infoEl.TryGetProperty("logo", out JsonElement l) && l.ValueKind == JsonValueKind.String
          ? l.GetString()
          : null;
      List<string> tags = [];
      if (infoEl.TryGetProperty("tags", out JsonElement t) && t.ValueKind == JsonValueKind.Array) {
        foreach (JsonElement tag in t.EnumerateArray()) {
          if (tag.ValueKind == JsonValueKind.String) {
            tags.Add(tag.GetString()!);
          }
        }
      }

      info = new Info(name, desc, tags, logo);
    }

    List<VariantEntries> variants = [];
    foreach ((string variantName, IReadOnlyList<PackageEntry> entries) in doc.Variants) {
      List<Entry> mappedEntries = [];
      foreach (PackageEntry e in entries) {
        List<Dependency> deps = [];
        if (e.Json.ValueKind == JsonValueKind.Object
            && e.Json.TryGetProperty("deps", out JsonElement depsEl)
            && depsEl.ValueKind == JsonValueKind.Object) {
          foreach (JsonProperty prop in depsEl.EnumerateObject()) {
            if (prop.Value.ValueKind == JsonValueKind.String) {
              deps.Add(new Dependency(prop.Name, prop.Value.GetString()!));
            }
          }
        }

        List<Asset> assets = [
          .. e.Assets.Select(a => new Asset(
              a.Type.ToToml(),
              a.Urls,
              a.Src,
              [.. a.Placements.Select(p => new Place(p.Src, p.Dest))])),
        ];
        List<string> preserve = [.. e.PreserveFiles.Select(g => g.Pattern)];
        List<string> purge = [.. e.RemoveFiles.Select(g => g.Pattern)];
        Hooks hooks = new(
            e.Hooks.PreInstall, e.Hooks.PostInstall, e.Hooks.PreUninstall, e.Hooks.PostUninstall);
        mappedEntries.Add(new Entry(
            e.Side.ToSpecString(), e.Platform, deps, e.Modpack, assets, preserve, purge, hooks));
      }

      variants.Add(new VariantEntries(variantName, mappedEntries));
    }

    return new PackageFileDocument(
        PackageFormat.Format, doc.Id, doc.Version.ToString(), info, variants, root.Clone());
  }

  internal static StateFile FromInternalState(LockFile lockFile) {
    LockFile disk = LockStore.ToFile(lockFile);
    StateGame? game = disk.Game is { } g ? new StateGame(g.Build, g.BuildHint) : null;
    List<StatePackage> packages = [];
    foreach (LockedPackage p in disk.Packages) {
      PackageFileDocument manifest = FromInternal(PackageFileParser.Parse(p.Manifest));
      List<Override> overrides = p.Overrides is null
          ? []
          : [.. p.Overrides.Select(o => new Override(o.Path, o.Owner, o.Backup, o.Executable))];
      packages.Add(new StatePackage(
          manifest, p.Variant, p.Explicit, p.Ref, p.Commit, p.Files, p.HooksConfirmed, overrides,
          p.Worlds));
    }

    return new StateFile(disk.Format, disk.Side, disk.Platform, game, packages);
  }

  internal static LockFile ToInternalState(StateFile state) {
    LockedGame? game = state.Game is { } g
        ? new LockedGame { Build = g.Build, BuildHint = g.BuildHint }
        : null;
    List<LockedPackage> packages = [
      .. state.Packages.Select(p => new LockedPackage {
        Manifest = p.Manifest.RawJson,
        Variant = p.Variant,
        Explicit = p.Explicit,
        Ref = p.Ref,
        Commit = p.Commit,
        Files = [.. p.Files],
        Worlds = p.Worlds is { Count: > 0 } ? [.. p.Worlds] : null,
        HooksConfirmed = p.HooksConfirmed,
        Overrides = p.Overrides.Count == 0
            ? null
            : [.. p.Overrides.Select(o => new FileOverride {
              Path = o.Path,
              Owner = o.Owner,
              Backup = o.Backup,
              Executable = o.Executable,
            })],
      }),
    ];
    LockFile file = new() {
      Format = state.Format,
      Side = state.Side,
      Platform = state.Platform,
      Game = game,
      Packages = packages,
    };
    return LockStore.FromFile(file);
  }

  private sealed class AskerInteraction(IAsker asker) : IUserInteraction {
    public Task PrintInfo(string message) {
      asker.Note(message);
      return Task.CompletedTask;
    }

    public Task PrintSuccess(string message) {
      asker.Note(message);
      return Task.CompletedTask;
    }

    public Task PrintWarning(string message) {
      asker.Note(message);
      return Task.CompletedTask;
    }

    public Task PrintError(string message) {
      asker.Note(message);
      return Task.CompletedTask;
    }

    public Task RunWithProgress(string message, Func<IProgress<double>, Task> action) =>
        action(new Progress<double>());

    public Task ReportProgress(Host.Progress progress, string message) => Task.CompletedTask;

    public Task<string> Ask(string question) {
      string? answer = asker.AskValid(question, _ => null);
      return answer is null
          ? throw new CannotAskException($"Needs {question}, but no answer was provided.")
          : Task.FromResult(answer);
    }
  }
}

/// A parsed package file (prot/lip.toml.5.scd; spelled PackageFileDocument so class PackageFile
/// holds the module operations).
public sealed class PackageFileDocument {
  internal PackageFileDocument(
      int format,
      string id,
      string version,
      Info? info,
      IReadOnlyList<VariantEntries> variants,
      JsonElement rawJson) {
    Format = format;
    Id = id;
    Version = version;
    Info = info;
    Variants = variants;
    RawJson = rawJson;
  }

  internal JsonElement RawJson { get; }

  public int Format { get; }

  public string Id { get; }

  public string Version { get; }

  public Info? Info { get; }

  public IReadOnlyList<VariantEntries> Variants { get; }

  /// Serializes the package file back to TOML bytes.
  public byte[] Serialize() {
    JsonNode? node = JsonNode.Parse(RawJson.GetRawText());
    string toml = TomlJson.Serialize(node!.AsObject());
    return Encoding.UTF8.GetBytes(toml);
  }

  /// Selects the entry of variant for side and platform (prot/lip-package.7.scd, "Resolution",
  /// step 2); null when none matches.
  public Entry? SelectEntry(string variant, string side, string platform) {
    ArgumentNullException.ThrowIfNull(variant);
    ArgumentNullException.ThrowIfNull(side);
    ArgumentNullException.ThrowIfNull(platform);
    VariantEntries? found = Variants.FirstOrDefault(v => v.Name == variant);
    return found?.Entries.FirstOrDefault(e => e.Side == side && e.Platform == platform);
  }
}

/// Human-readable metadata of a package file (prot/lip.toml.5.scd, "Keys").
public sealed record Info(
    string? Name,
    string? Description,
    IReadOnlyList<string> Tags,
    string? Logo);

/// A variant name and its entries (prot/lip.toml.5.scd, "Keys").
public sealed record VariantEntries(string Name, IReadOnlyList<Entry> Entries);

/// One entry of a variant (prot/lip.toml.5.scd, "Keys").
public sealed record Entry(
    string Side,
    string Platform,
    IReadOnlyList<Dependency> Deps,
    bool Modpack,
    IReadOnlyList<Asset> Assets,
    IReadOnlyList<string> Preserve,
    IReadOnlyList<string> Purge,
    Hooks Hooks);

/// A dependency key and version range (prot/lip.toml.5.scd, "Keys").
public sealed record Dependency(string Key, string Range);

/// An asset of an entry (prot/lip.toml.5.scd, "Keys").
public sealed record Asset(
    string Type,
    IReadOnlyList<string> Urls,
    string? Src,
    IReadOnlyList<Place> Place);

/// One placement mapping of an asset (prot/lip.toml.5.scd, "Places").
public sealed record Place(string Src, string Dest);

/// Hook commands of an entry (prot/lip.toml.5.scd, "Keys").
public sealed record Hooks(
    IReadOnlyList<string> PreInstall,
    IReadOnlyList<string> PostInstall,
    IReadOnlyList<string> PreUninstall,
    IReadOnlyList<string> PostUninstall);

/// The state file .lip/state.json of a workspace (prot/state.json.5.scd).
public sealed record StateFile(
    int Format,
    string Side,
    string Platform,
    StateGame? Game,
    IReadOnlyList<StatePackage> Packages);

/// The game recorded in a state file (prot/state.json.5.scd, game): BuildHint is "", "windows"
/// or "linux".
public sealed record StateGame(string Build, string BuildHint);

/// An installed package recorded in a state file (prot/state.json.5.scd).
public sealed record StatePackage(
    PackageFileDocument Manifest,
    string Variant,
    bool Explicit,
    string Ref,
    string? Commit,
    IReadOnlyList<string> Files,
    string? HooksConfirmed,
    IReadOnlyList<Override> Overrides,
    IReadOnlyList<string>? Worlds = null);

/// A file of another installed package overridden by a package (prot/state.json.5.scd).
public sealed record Override(string Path, string Owner, string Backup, bool Executable);

/// Options for PackageFile.InitAsync (prot/lip-pkg.1.scd, "lip pkg init").
public sealed record InitOptions(string Id);

/// User prompt interface for PackageFile.MigrateAsync (prot/lip-compatibility.7.scd, "lip pkg
/// migrate").
public interface IAsker {
  string? AskValid(string question, Func<string, string?> validate);

  void Note(string note);
}

/// Editor of a package file (prot/lip-tui.1.scd, "Package file").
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
          modpack |= dep.Package == DependencyKinds.Modpack;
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

/// A validation issue reported by Draft.Check (prot/lip-sdk.3.scd, "packagefile").
public sealed record Issue(string Key, string Message);
