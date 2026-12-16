using System.Text.Json;
using System.Text.Json.Serialization;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod.Install;
using Lip.Sdk.Sources;

namespace Lip.Sdk.Mcmod;

/// An asset of a candidate (prot/lip-workspace.7.scd, "Installing and uninstalling" step 2),
/// opened on first use: the archive of the package for "self", otherwise downloaded.
public sealed class AssetHandle {
  private readonly Lazy<Task<ISource>> _open;

  private AssetHandle(AssetType type, Func<Task<ISource>> open, bool downloaded = false) {
    Type = type;
    Downloaded = downloaded;
    _open = new(open);
  }

  public AssetType Type { get; }

  /// Whether the asset is downloaded from its URLs, rather than read from the archive of the
  /// package.
  public bool Downloaded { get; }

  /// The archive of the package itself. A package read from a local package file has none
  /// (prot/lip-workspace.7.scd, "Installing and uninstalling" step 2).
  public static AssetHandle Self(ArchiveHandle archive) =>
      new(AssetType.Self, () => archive.PackageFile is string file
          ? Task.FromException<ISource>(new ArchiveUnavailableException(
              $"The package is read from the package file {file} alone, so it has no files of"
              + " its own for a \"self\" asset. Install it from a ZIP file or a folder that"
              + " holds its files and its lip.toml instead."))
          : Task.FromResult(archive.Source));

  /// An embedded asset (prot/lip.toml.5.scd, "Keys"): the file src of the archive of the
  /// package, read as a ZIP archive (prot/lip-workspace.7.scd, "Installing and uninstalling"
  /// step 2). A package read from a local package file has no archive to read it from.
  public static AssetHandle Embedded(ArchiveHandle archive, EntryAsset asset) =>
      new(asset.Type, () => OpenEmbedded(archive, asset));

  private static async Task<ISource> OpenEmbedded(ArchiveHandle archive, EntryAsset asset) {
    string src = asset.Src!;
    string type = asset.Type.ToToml();
    if (archive.PackageFile is string file) {
      throw new ArchiveUnavailableException(
          $"The package is read from the package file {file} alone, so it has no file '{src}'"
          + $" for its asset of type \"{type}\". Install it from a ZIP file or a folder that"
          + " holds its files and its lip.toml instead.");
    }

    if (!archive.Source.Keys.Contains(src)) {
      throw new ArchiveUnavailableException(
          $"The package has no file '{src}' for its asset of type \"{type}\". This is a problem"
          + " of the package; report it to its author.");
    }

    byte[] content;
    try {
      await using Stream stream = await archive.Source.OpenRead(src);
      using MemoryStream memory = new();
      await stream.CopyToAsync(memory);
      content = memory.ToArray();
    }
    catch (Exception ex) when (ex is IOException or InvalidDataException) {
      throw new ArchiveUnavailableException(
          $"Could not read the file '{src}' of the package for its asset of type \"{type}\".",
          ex);
    }

    using (MemoryStream memory = new(content, writable: false)) {
      ZipValidator.Validate(memory, $"The file '{src}' of the package");
    }

    return new ZipSource(content, $"the file '{src}' of the package");
  }

  /// An asset downloaded from the first of its URLs that can be obtained.
  public static AssetHandle Download(IArchiveProvider provider, EntryAsset asset) =>
      new(asset.Type, () => provider.OpenAsset(asset.Urls), downloaded: true);

  /// The files of the asset. Throws ArchiveUnavailableException when it cannot be obtained.
  public Task<ISource> Open() => _open.Value;
}

/// A candidate (prot/lip-package.7.scd, "Resolution"): a package with its selected entry, the
/// archive it is in, the source it was resolved for, and the assets of its entry, in order.
public record Candidate(
    Package Package,
    ArchiveHandle Archive,
    Ref Source,
    IReadOnlyList<AssetHandle> Assets) {
  private Task<IReadOnlyList<ModManifest>>? _modManifests;

  /// The mod manifest of a mod (prot/lip-package.7.scd, "Resolution"): the manifest.json at the
  /// root of the archive of its first asset of type "mcmod"; null for a package that is not a
  /// mod. Obtains that asset. Throws McmodInstallException when the asset cannot be obtained or the
  /// mod manifest is missing or invalid.
  public async Task<ModManifest?> GetModManifest() =>
      (await GetModManifests()).FirstOrDefault();

  /// The mod manifests of the assets of type "mcmod" of a mod, in order (the entry of a modpack
  /// may have several, prot/lip.toml.5.scd, "Keys"); none for a package that is not a mod. Obtains
  /// those assets. Throws McmodInstallException when one cannot be obtained, when a mod manifest is
  /// missing or invalid, or when two have the same mod name.
  public Task<IReadOnlyList<ModManifest>> GetModManifests() =>
      _modManifests ??= LoadModManifests();

  private async Task<IReadOnlyList<ModManifest>> LoadModManifests() {
    List<ModManifest> manifests = [];
    for (int index = 0; index < Package.Entry.Assets.Count; index++) {
      if (Package.Entry.Assets[index].Type != AssetType.Mcmod) {
        continue;
      }

      ModManifest manifest = await LoadModManifest(index);
      if (manifests.FirstOrDefault(m => PackageNames.AreEqual(m.Name, manifest.Name))
          is { } other) {
        throw new McmodInstallException(
            $"Cannot install {InternalPackages.Display(Package.Identity)} {Package.Version}: its"
            + " assets of type \"mcmod\""
            + $" {other.Asset} and {index} are mods of the same mod name '{manifest.Name}', which"
            + " would share one mod directory. This is a problem of the package; report it to its"
            + " author.");
      }

      manifests.Add(manifest);
    }

    return manifests;
  }

  private async Task<ModManifest> LoadModManifest(int index) {
    string name = Package.Identity;
    string label = $"{InternalPackages.Display(name)} {Package.Version}";
    string manifestFile = PackageFormat.ModManifestFileName;
    RunTrace.Write("install", $"Reading the mod name of {name}@{Package.Version} from the"
        + $" {manifestFile} of its asset of type mcmod ({index}).");
    ISource source;
    try {
      source = await Assets[index].Open();
    }
    catch (ArchiveUnavailableException ex) {
      throw new AssetUnavailableException(
          $"Cannot install {label}: lip could not obtain its asset of type \"mcmod\" ({index}) to"
          + $" read the mod name from its {manifestFile}.",
          ex,
          this);
    }

    try {
      if (!source.Keys.Contains(manifestFile)) {
        throw new McmodInstallException(
            $"Cannot install {label}: its asset of type \"mcmod\" has no {manifestFile} at the"
            + " root of its archive, so lip cannot tell the mod name. This is a problem of the"
            + " package; report it to its author.");
      }

      await using Stream stream = await source.OpenRead(manifestFile);
      using MemoryStream memory = new();
      await stream.CopyToAsync(memory);
      using JsonDocument json = PackageFileParser.ParseJson(memory.ToArray(), manifestFile);
      if (ModManifest.ReadName(json.RootElement, out string found) is not string modName) {
        throw new McmodInstallException(
            $"Cannot install {label}: the {manifestFile} of its asset of type \"mcmod\" must be a"
            + " JSON object"
            + " whose \"name\" is the mod name (letters, digits, '.', '_' and '-', starting with"
            + $" a letter or digit), but it is {found}. This is a problem of the package; report"
            + " it to its author.");
      }

      RunTrace.Write("install", $"The mod name of {name} is '{modName}'.");
      return new ModManifest(modName) { Asset = index };
    }
    catch (Exception ex) when (ex is ArchiveUnavailableException or FormatException
        or IOException or InvalidDataException) {
      // The asset was obtained, but its files cannot be read.
      // The resolver keeps this exception, so the reason reaches the user as its cause.
      throw new McmodInstallException(
          $"Cannot install {label}: lip could not read the {manifestFile} of its asset of type"
          + " \"mcmod\" to tell the mod name.",
          ex);
    }
  }

  /// The candidate of a package in an archive, whose assets are downloaded when first needed.
  public static Candidate Create(
      Package package, ArchiveHandle archive, Ref source, IArchiveProvider provider) => new(
          package,
          archive,
          source,
          [
            .. package.Entry.Assets.Select(a => a.Type == AssetType.Self
                ? AssetHandle.Self(archive)
                : a.Src is not null
                ? AssetHandle.Embedded(archive, a)
                : AssetHandle.Download(provider, a)),
          ]);
}

/// The manifest.json at the root of an mcmod asset of a mod (prot/lip-package.7.scd,
/// "Resolution"), of which lip reads only the mod name, its "name"; Asset is the index of that
/// asset in its entry.
public record ModManifest(string Name) {
  public int Asset { get; init; }

  /// The mod name of the value of a manifest.json: its "name" when it is a JSON object whose
  /// "name" is a mod name; otherwise null, and found says what it is instead, such as "an object
  /// without \"name\"".
  public static string? ReadName(JsonElement root, out string found) {
    found = root.ValueKind != JsonValueKind.Object
        ? $"a JSON {Kind(root)}"
        : !root.TryGetProperty("name", out JsonElement value)
            ? "an object without \"name\""
            : value.ValueKind != JsonValueKind.String
                ? $"an object whose \"name\" is a {Kind(value)}"
                : $"an object whose \"name\" is \"{value.GetString()}\"";
    return root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty("name", out JsonElement name)
        && name.ValueKind == JsonValueKind.String
        && PackageNames.IsValid(name.GetString()!)
            ? name.GetString()!
            : null;
  }

  private static string Kind(JsonElement element) => element.ValueKind switch {
    JsonValueKind.Array => "array",
    JsonValueKind.String => "string",
    JsonValueKind.Number => "number",
    JsonValueKind.True or JsonValueKind.False => "boolean",
    JsonValueKind.Null => "null",
    _ => "object",
  };
}

/// Resolve(source, range, environment) (prot/lip-package.7.scd, "Resolution").
public interface IResolver {
  /// The candidate sequence, produced lazily: archives (e.g. older tags of a remote repository)
  /// are opened only when the caller asks for more candidates. Diagnostics, which explain every
  /// path that produced no candidate, are reported through onDiagnostic as they arise.
  public IAsyncEnumerable<Candidate> ResolveLazy(
      Ref source,
      IVersionConstraint? range,
      LipEnvironment environment,
      Action<string>? onDiagnostic = null);
}

/// A request (prot/lip-workspace.7.scd, "Terms"): a source and a range.
public record PackageRequest(Ref Ref, IVersionConstraint? Range);

/// Thrown when no package set satisfies the requests (prot/lip-workspace.7.scd, "Valid states").
/// Reasons: why, one line each, organized by which package needs what. Hints: what the user can
/// do about it, in plain sentences.
public class DependencyResolutionException(
    string message,
    Exception? innerException = null,
    IReadOnlyList<string>? reasons = null,
    IReadOnlyList<string>? hints = null) : Exception(message, innerException) {
  public IReadOnlyList<string> Reasons { get; } = reasons ?? [];

  public IReadOnlyList<string> Hints { get; } = hints ?? [];
}

/// A solved package set: S in installation order; for every member (by index into Order) the
/// members satisfying its dependencies; and for every request the member satisfying it.
/// Notes: for every member (by index into Order), why it is not the newest version its
/// requirement accepts, or null.
public record SolvedGraph(
    IReadOnlyList<Candidate> Order,
    IReadOnlyList<IReadOnlyList<int>> Dependencies,
    IReadOnlyList<int> RequestSatisfiers,
    IReadOnlyList<string?>? Notes = null);

/// How packages and sources are named in messages: as a package argument names them
/// (prot/lip.1.scd, "Package arguments"), so a package of github.com/LiteLDev is named without
/// that prefix, and with the casing of the source it was resolved for; an internal package
/// without levimc.internal/ (prot/lip.1.scd, "Output").
public static class PackageDisplay {
  /// The name of a candidate, without its version.
  public static string Name(Candidate candidate) =>
      Name(candidate.Package.Id, candidate.Package.Variant, candidate.Source);

  /// The name of an installed package, without its version.
  public static string Name(LockedPackage package) =>
      Name(package.Id, package.Variant,
          Ref.TryParse(package.Source, out Ref? source, out _) ? source : null);

  /// The name of a package of an id and variant resolved for a source: the location of the
  /// source when it is the remote repository of the package id, which keeps its casing.
  private static string Name(string id, string variant, Ref? source) {
    if (source is not { Kind: RefKind.Spec } || !PackageNames.AreEqual(source.Target, id)) {
      return InternalPackages.Display(Package.GetIdentity(id, variant));
    }

    return PackageArguments.Abbreviate(source.Target)
        + (variant.Length == 0 ? "" : $"#{variant}");
  }

  /// The name of a candidate with its version, such as "LeviLamina 1.0.0".
  public static string NameAndVersion(Candidate candidate) =>
      $"{Name(candidate)} {candidate.Package.Version}";

  /// A source as a package argument names it, with its variant and ref.
  public static string Name(Ref source) {
    if (source.Kind != RefKind.Spec) {
      return source.ToString();
    }

    return PackageArguments.Abbreviate(source.Target)
        + (source.Variant.Length == 0 ? "" : $"#{source.Variant}")
        + (source.GitRef is null ? "" : $"@{source.GitRef}");
  }

  /// Where to report a problem of a package to its author: the issues page of its repository,
  /// when its source is a remote repository on github.com; otherwise null.
  public static string? IssuesUrl(Candidate candidate) {
    if (candidate.Source.Kind != RefKind.Spec) {
      return null;
    }

    string[] segments = candidate.Source.Target.Split('/');
    return segments.Length >= 3
        && segments[0].Equals("github.com", StringComparison.OrdinalIgnoreCase)
            ? $"https://github.com/{segments[1]}/{segments[2]}/issues"
            : null;
  }
}

public record InstallContext(
    string WorkspaceRoot,
    LipEnvironment Environment,
    LockFile Lock,
    bool DryRun,
    IReadOnlySet<string>? OverridableOwners = null);

/// The state file (prot/state.json.5.scd, state.schema.json).
public record LockFile {
  [JsonPropertyName(PackageFormat.FormatKey)]
  public int Format { get; init; } = PackageFormat.Format;

  /// "server" or "client". lip writes "server".
  [JsonPropertyName("side")]
  public required string Side { get; init; }

  /// A .NET runtime identifier (RID).
  [JsonPropertyName("platform")]
  public required string Platform { get; init; }

  /// In installation order. In memory, the game, when the workspace has one, is among them as
  /// well, as a package without files whose id is VirtualGame.Id (LockStore.FromFile); the file
  /// holds it in Game only (LockStore.ToFile).
  [JsonPropertyName("packages")]
  public required List<LockedPackage> Packages { get; init; }

  /// The game of the workspace (prot/lip-package.7.scd, "The game"), as the file holds it; null
  /// when it has none. In memory, the game the package of the game among Packages was read
  /// from, kept as it is while that package names one of its game versions.
  [JsonPropertyName("game")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public LockedGame? Game { get; init; }
}

/// The game that the state file records (prot/state.json.5.scd, game): its build
/// (prot/lip-package.7.scd, "Game versions") and its build hint: "windows" or "linux" in a
/// workspace of the server, "" in an instance.
public record LockedGame {
  [JsonPropertyName("build")]
  public required string Build { get; init; }

  [JsonPropertyName("build_hint")]
  public string BuildHint { get; init; } = "";
}

/// An installed package in the state file (prot/state.json.5.scd).
public record LockedPackage {
  /// Its package file, as prot/lip-package.7.scd, "Resolution" read it (for a package read from a
  /// tooth.json, the one prot/lip-compatibility.7.scd, "tooth.json" derives from it for the
  /// environment of the workspace). Its "id" is the package id and its "version" the version of the
  /// package.
  [JsonPropertyName("manifest")]
  public required JsonElement Manifest { get; init; }

  /// The variant of its source.
  [JsonPropertyName("variant")]
  public required string Variant { get; init; }

  /// Whether a request named it (as opposed to a dependency package).
  [JsonPropertyName("explicit")]
  public required bool Explicit { get; init; }

  /// The source of the request or the key of the dependency it was resolved for; a local path
  /// as the file: URI of its absolute path.
  [JsonPropertyName("ref")]
  public required string Source { get; init; }

  /// For a package from a remote repository, the commit its archive was at (lowercase hex);
  /// otherwise null, and omitted.
  [JsonPropertyName("commit")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public string? Commit { get; init; }

  /// Owned files, workspace-relative, '/'-separated and in the mods/ form.
  [JsonPropertyName("files")]
  public required List<string> Files { get; init; }

  /// The hooks hash of the package whose hook commands the user let run (prot/lip-workspace.7.scd,
  /// "Confirming hook commands"), or null.
  [JsonPropertyName("hooks_confirmed")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public string? HooksConfirmed { get; init; }

  /// Files of other installed packages that this package overrode, backed up under .lip/overrides/
  /// (prot/state.json.5.scd). Null or empty when the package overrode no files.
  [JsonPropertyName("overrides")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public List<FileOverride>? Overrides { get; init; }

  /// The package id, the "id" of the manifest.
  [JsonIgnore]
  public string Id => StringMember("id");

  /// The version, the "version" of the manifest.
  [JsonIgnore]
  public string Version => StringMember("version");

  /// The identity (prot/lip-package.7.scd, "Resolution").
  [JsonIgnore]
  public string Identity => Package.GetIdentity(Id, Variant);

  private string StringMember(string name) =>
      Manifest.ValueKind == JsonValueKind.Object
      && Manifest.TryGetProperty(name, out JsonElement value)
      && value.ValueKind == JsonValueKind.String
          ? value.GetString()!
          : "";
}

/// One file of another installed package that a package overrode (prot/state.json.5.scd).
public record FileOverride {
  /// Workspace-relative, '/'-separated path of the overridden file.
  [JsonPropertyName("path")]
  public required string Path { get; init; }

  /// Identity of the package that owned the file before the override.
  [JsonPropertyName("owner")]
  public required string Owner { get; init; }

  /// 64 lowercase hexadecimal digits: SHA-256 of the saved copy in .lip/overrides/&lt;backup&gt;.
  [JsonPropertyName("backup")]
  public required string Backup { get; init; }

  /// Whether the saved copy had mode 0755 off Windows.
  [JsonPropertyName("executable")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
  public bool Executable { get; init; }
}
