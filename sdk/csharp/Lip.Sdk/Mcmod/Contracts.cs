using System.Text.Json;
using System.Text.Json.Serialization;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod.Install;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Sources;

namespace Lip.Sdk.Mcmod;

/// An asset of a candidate (prot/lip-workspace.7.scd, "Installing and uninstalling" step 2),
/// opened on first use: the archive of the package for "self", otherwise downloaded.
internal sealed class AssetHandle {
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
internal record Candidate(
    Package Package,
    ArchiveHandle Archive,
    Ref Source,
    IReadOnlyList<AssetHandle> Assets) {
  private Task<IReadOnlyList<ModManifest>>? _modManifests;

  /// Whether the package file of the package was read from a tooth.json
  /// (prot/lip-compatibility.7.scd, "tooth.json"); for an installed package, as far as it is
  /// known without reading its archive (Origin tells the rest).
  public bool FromToothJson { get; init; }

  /// Whether the candidate is an installed package as the state file records it.
  internal bool Installed { get; init; }

  /// For an installed package with role variants (RoleVariants), the file its package file was
  /// read from, read when first needed; null otherwise.
  internal LazyOrigin? Origin { get; init; }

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
    catch (Exception ex) when (ex is ArchiveUnavailableException or PackageFormatException
        or FormatException or IOException or InvalidDataException) {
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
internal record ModManifest(string Name) {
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
internal interface IResolver {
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
internal record PackageRequest(Ref Ref, IVersionConstraint? Range);

/// Thrown when no package set satisfies the requests (prot/lip-workspace.7.scd, "Valid states").
/// Reasons: why, one line each, organized by which package needs what. Hints: what the user can
/// do about it, in plain sentences.
internal class DependencyResolutionException(
    string message,
    Exception? innerException = null,
    IReadOnlyList<string>? reasons = null,
    IReadOnlyList<string>? hints = null,
    bool roleBuildClash = false)
    : LipException(
        roleBuildClash ? ErrorCodes.PkgRoleBuildClash : ErrorCodes.PkgUnresolved,
        message,
        innerException) {
  public IReadOnlyList<string> Reasons { get; } = reasons ?? [];

  public IReadOnlyList<string> Hints { get; } = hints ?? [];

  /// Whether no package set was found only because a tooth.json "X#client" and a lip.toml "X",
  /// two builds of one package, were not both chosen (prot/lip-workspace.7.scd, "Role variants",
  /// rule 2): dropping the build that blocked the other lets it be chosen.
  public bool RoleBuildClash { get; init; } = roleBuildClash;
}

/// A solved package set: S in installation order; for every member (by index into Order) the
/// members satisfying its dependencies; and for every request the member satisfying it.
/// Notes: for every member (by index into Order), why it is not the newest version its
/// requirement accepts, or null.
internal record SolvedGraph(
    IReadOnlyList<Candidate> Order,
    IReadOnlyList<IReadOnlyList<int>> Dependencies,
    IReadOnlyList<int> RequestSatisfiers,
    IReadOnlyList<string?>? Notes = null);

/// How packages and sources are named in messages: as a package argument names them
/// (prot/lip.1.scd, "Package arguments"), so a package of github.com/LiteLDev is named without
/// that prefix, and with the casing of the source it was resolved for; an internal package
/// without levimc.internal/ (prot/lip.1.scd, "Output").
internal static class PackageDisplay {
  /// The name of a candidate, without its version.
  public static string Name(Candidate candidate) =>
      Name(candidate.Package.Id, candidate.Package.Variant, candidate.Source);

  /// The name of an installed package, without its version.
  public static string Name(LockedPackage package) =>
      Name(package.Id, package.Variant,
          Ref.TryParse(package.Ref, out Ref? source, out _) ? source : null);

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

internal record InstallContext(
    string WorkspaceRoot,
    LipEnvironment Environment,
    LockFile Lock,
    bool DryRun,
    IReadOnlySet<string>? OverridableOwners = null) {
  /// The directories of Bedrock content of the workspace (Engine.EngineOptions.BedrockLayout).
  public Engine.BedrockLayout Bedrock { get; init; } = Engine.BedrockLayout.Server;
}
