// The declarations of the lip SDK for C#. What they do is defined by protocol/lip-sdk.3.scd.

using System.Text.Json;

namespace Lip.Sdk;

/// <summary>
/// A parsed remote repository package spec: id, variant ("" for the default variant) and optional
/// version.
/// </summary>
public sealed record PackageSpec(string Id, string Variant, string? Version);

/// <summary>A classified key of deps: Kind is "fake", "ignored", "virtual" or "normal".</summary>
public sealed record DependencyKey(
    string Key,
    string Kind,
    bool Short,
    string Expanded,
    string? Id,
    string? Variant,
    string? BuildHint,
    string? Canonical);

/// <summary>A parsed levimc: link: Side is "server", "client" or "".</summary>
public sealed record DeepLink(
    string Action,
    string ModulePath,
    string Version,
    string Variant,
    string Side) {
  /// <summary>The package argument of the link.</summary>
  public string PackageArgument() => throw null!;

  /// <summary>
  /// Writes the link in canonical form. Throws LipException (ERR_PKG_INVALID_ARGUMENT) if the
  /// canonical link is invalid or changes the fields.
  /// </summary>
  public string Format() => throw null!;
}

/// <summary>A parsed SemVer 2.0.0 version.</summary>
public sealed record SemVer(
    long Major,
    long Minor,
    long Patch,
    IReadOnlyList<string> Prerelease,
    IReadOnlyList<string> Build);

/// <summary>
/// A build of the game: its build as listed, its release, its patch (null without one), its build
/// hint ("" from ParseGameVersion), and whether its file lists it as a preview.
/// </summary>
public sealed record GameVersion(
    string Build,
    string Release,
    string? Patch,
    string BuildHint,
    bool Preview = false) {
  /// <summary>Whether the game satisfies a game dependency range.</summary>
  public bool Satisfies(string range) => throw null!;
}

/// <summary>A parsed package file.</summary>
public sealed class PackageFile {
  internal PackageFile() => throw null!;

  public int Format { get; }

  public string Id { get; }

  public string Version { get; }

  public Info? Info { get; }

  public IReadOnlyList<VariantEntries> Variants { get; }

  /// <summary>Serializes the package file back to TOML bytes.</summary>
  public byte[] Serialize() => throw null!;

  /// <summary>Selects the entry of variant for side and platform; null when none matches.</summary>
  public Entry? SelectEntry(string variant, string side, string platform) => throw null!;
}

/// <summary>Human-readable metadata of a package file.</summary>
public sealed record Info(
    string? Name,
    string? Description,
    IReadOnlyList<string> Tags,
    string? Logo);

/// <summary>A variant name and its entries.</summary>
public sealed record VariantEntries(string Name, IReadOnlyList<Entry> Entries);

/// <summary>One entry of a variant.</summary>
public sealed record Entry(
    string Side,
    string Platform,
    IReadOnlyList<Dependency> Deps,
    bool Modpack,
    IReadOnlyList<Asset> Assets,
    IReadOnlyList<string> Preserve,
    IReadOnlyList<string> Purge,
    Hooks Hooks);

/// <summary>A dependency key and version range.</summary>
public sealed record Dependency(string Key, string Range);

/// <summary>An asset of an entry.</summary>
public sealed record Asset(
    string Type,
    IReadOnlyList<string> Urls,
    string? Src,
    IReadOnlyList<Place> Place);

/// <summary>One placement mapping of an asset.</summary>
public sealed record Place(string Src, string Dest);

/// <summary>Hook commands of an entry.</summary>
public sealed record Hooks(
    IReadOnlyList<string> PreInstall,
    IReadOnlyList<string> PostInstall,
    IReadOnlyList<string> PreUninstall,
    IReadOnlyList<string> PostUninstall);

/// <summary>The state file .lip/state.json of a workspace.</summary>
public sealed record StateFile(
    int Format,
    string Side,
    string Platform,
    StateGame? Game,
    IReadOnlyList<StatePackage> Packages);

/// <summary>The game recorded in a state file: BuildHint is "", "windows" or "linux".</summary>
public sealed record StateGame(string Build, string BuildHint);

/// <summary>An installed package recorded in a state file.</summary>
public sealed record StatePackage(
    PackageFile Manifest,
    string Variant,
    bool Explicit,
    string Ref,
    string? Commit,
    IReadOnlyList<string> Files,
    string? HooksConfirmed,
    IReadOnlyList<OverriddenFile> Overrides,
    IReadOnlyDictionary<string, JsonElement>? AssetData = null);

/// <summary>A file of another installed package overridden by a package.</summary>
public sealed record OverriddenFile(string Path, string Owner, string Backup, bool Executable);

/// <summary>Options for LipClient.InitPackageAsync.</summary>
public sealed record InitOptions(string Id);

/// <summary>User prompt interface for LipClient.MigratePackageAsync.</summary>
public interface IAsker {
  string? AskValid(string question, Func<string, string?> validate);

  void Note(string note);
}

/// <summary>Options for InstallAsync, UpdateAsync, UninstallAsync and SetupAsync.</summary>
public sealed record OperationOptions(
    bool DryRun = false,
    bool IgnoreScripts = false,
    bool NoDependencies = false);

/// <summary>
/// One planned package or game change: Action is "install", "uninstall", "replace" or "mark".
/// </summary>
public sealed record PlannedPackage(
    string Identity,
    string Version,
    string Action,
    bool FromToothJson,
    GameVersion? Game = null);

/// <summary>
/// Request for LipClient.PlanSetupAsync and LipClient.SetupAsync: Build is "", "windows" or "linux".
/// </summary>
public sealed record SetupRequest(
    string? Game,
    string Build,
    bool Loader,
    string? LoaderVersion,
    IReadOnlyList<string> ExtraRequests);

/// <summary>
/// Plan returned by LipClient.PlanSetupAsync: Packages are the planned changes and LeftOut are
/// identities of incompatible kept packages that would be uninstalled.
/// </summary>
public sealed record SetupPlan(
    IReadOnlyList<PlannedPackage> Packages,
    IReadOnlyList<string> LeftOut);

/// <summary>
/// Installed packages split into explicit and implicit "&lt;identity&gt;@&lt;version&gt;" lists.
/// </summary>
public sealed record InstalledList(
    IReadOnlyList<string> Explicit,
    IReadOnlyList<string> Implicit);

/// <summary>An installed package from the state file.</summary>
public sealed record InstalledPackage(
    string Identity,
    string Id,
    string Variant,
    string Version,
    string? Name,
    string? Description,
    string? Logo,
    IReadOnlyList<string> Tags,
    bool Explicit,
    string Ref,
    IReadOnlyList<string> Files,
    IReadOnlyDictionary<string, JsonElement>? AssetData = null);

/// <summary>A local content package read by LipClient.ReadLocalAsync.</summary>
public sealed record LocalPackage(
    string Id,
    string Version,
    string Name,
    string Type,
    byte[] Manifest);
