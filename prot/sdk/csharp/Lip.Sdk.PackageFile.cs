// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.PackageFile.
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: the public types and
// members that carry out what the clients of the SDK need (the lip command-line program, and the
// capabilities that the launchers LeviLauncher and LeviLauncher-Android need of all SDKs of lip),
// with every public type that their signatures reach. A public type or member of Lip.Sdk that
// these files do not declare is not part of the API (prot/lip-protocol.7.scd). What the SDK does
// is defined by the other pages of prot/; the doc comments name them.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task or ValueTask is asynchronous). Of the attributes, only those that change how the API is
// called (nullability, [Flags], [Obsolete]) are kept. A type lists its public properties and
// fields, but of its methods and constructors only those that are part of the API; a class
// none of whose constructors is part of the API lists an internal one, so that it gets no
// default one.

using Lip.Sdk.Catalog;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Json;
using Lip.Sdk.Mcmod;
using Semver;
using System.IO.Abstractions;
using System.Text.Json.Nodes;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text;

namespace Lip.Sdk.PackageFile;

// The state file, the workspace lock, the server lock and the journal (prot/state.json.5.scd,
// prot/lip-workspace.7.scd, prot/journal.5.scd).

/// <summary>
/// The state file (prot/state.json.5.scd, state.schema.json).
/// </summary>
public record LockFile {
  public int Format { get; init; }

  /// <summary>
  /// "server" or "client". lip writes "server".
  /// </summary>
  public required string Side { get; init; }

  /// <summary>
  /// A .NET runtime identifier (RID).
  /// </summary>
  public required string Platform { get; init; }

  /// <summary>
  /// In installation order. In memory, the game ("game") is the first package: one of the id
  /// VirtualGame.Id without files.
  /// </summary>
  public required List<LockedPackage> Packages { get; init; }

  /// <summary>
  /// The game of the workspace, as the state file records it; null when it has none. In memory,
  /// the game is a package among Packages as well.
  /// </summary>
  public LockedGame? Game { get; init; }
}

/// <summary>
/// The game that a state file records (prot/state.json.5.scd, game): its build
/// (prot/lip-package.7.scd, "Game versions") and its build hint: "windows" or "linux" in a
/// workspace of the server, "" in an instance.
/// </summary>
public record LockedGame {
  public required string Build { get; init; }

  public string BuildHint { get; init; }
}

/// <summary>
/// An installed package in the state file (prot/state.json.5.scd).
/// </summary>
public record LockedPackage {
  /// <summary>
  /// Its package file, as prot/lip-package.7.scd, "Resolution" read it (for a package read from a
  /// tooth.json, the one prot/lip-compatibility.7.scd, "tooth.json" derives from it for the
  /// environment of the workspace). Its "id" is the package id and its "version" the version of the
  /// package.
  /// </summary>
  public required JsonElement Manifest { get; init; }

  /// <summary>
  /// The variant of its source.
  /// </summary>
  public required string Variant { get; init; }

  /// <summary>
  /// Whether a request named it (as opposed to a dependency package).
  /// </summary>
  public required bool Explicit { get; init; }

  /// <summary>
  /// The source of the request or the key of the dependency it was resolved for; a local path
  /// as the file: URI of its absolute path.
  /// </summary>
  public required string Ref { get; init; }

  /// <summary>
  /// For a package from a remote repository, the commit its archive was at (lowercase hex);
  /// otherwise null, and omitted.
  /// </summary>
  public string? Commit { get; init; }

  /// <summary>
  /// Owned files, workspace-relative, '/'-separated and in the mods/ form.
  /// </summary>
  public required List<string> Files { get; init; }

  /// <summary>
  /// The hooks hash of the package whose hook commands the user let run (prot/lip-workspace.7.scd,
  /// "Confirming hook commands"), or null.
  /// </summary>
  public string? HooksConfirmed { get; init; }

  /// <summary>
  /// Files of other installed packages that this package overrode, backed up under .lip/overrides/
  /// (prot/state.json.5.scd). Null or empty when the package overrode no files.
  /// </summary>
  public List<FileOverride>? Overrides { get; init; }

  /// <summary>
  /// The package id, the "id" of the manifest.
  /// </summary>
  public string Id => throw null!;

  /// <summary>
  /// The version, the "version" of the manifest.
  /// </summary>
  public string Version => throw null!;

  /// <summary>
  /// The identity (prot/lip-package.7.scd, "Resolution").
  /// </summary>
  public string Identity => throw null!;
}

/// <summary>
/// One file of another installed package that a package overrode (prot/state.json.5.scd).
/// </summary>
public record FileOverride {
  /// <summary>
  /// Workspace-relative, '/'-separated path of the overridden file.
  /// </summary>
  public required string Path { get; init; }

  /// <summary>
  /// Identity of the package that owned the file before the override.
  /// </summary>
  public required string Owner { get; init; }

  /// <summary>
  /// 64 lowercase hexadecimal digits: SHA-256 of the saved copy in .lip/overrides/&lt;backup&gt;.
  /// </summary>
  public required string Backup { get; init; }

  /// <summary>
  /// Whether the saved copy had mode 0755 off Windows.
  /// </summary>
  public bool Executable { get; init; }
}

/// <summary>
/// Reads and writes the state file (prot/state.json.5.scd, state.schema.json), called the
/// lock in the code. It is a JSON file (prot/lip-protocol.7.scd), read and written through JsonFile.
///
/// The state file lives inside the workspace, in &lt;root&gt;/.lip/state.json, so that it
/// follows the workspace when the workspace is moved, renamed or copied. Next to it in .lip are
/// the workspace lock (WorkspaceMutex) and the journal (WorkspaceTransaction). A workspace without
/// the state file has no installed packages, unless it has a tooth_lock.json
/// (ToothLockMigration), which the first state file written replaces (CommitStaged).
/// </summary>
public partial class LockStore(IFileSystem fs) {
  /// <summary>
  /// The directory of lip's own files in the workspace root, and the files in it.
  /// </summary>
  public const string LipDirectory = ".lip";

  public const string FileName = "state.json";

  public const string StagedFileName = "state.json.tmp";

  public const string MutexFileName = "lock";

  public const string ServerLockFileName = "server.lock";

  public const string JournalFileName = "journal";

  public const string OverridesDirectory = "overrides";

  /// <summary>
  /// Returns null when none exists. Throws LockFormatException when the lock exists but cannot
  /// be read. A state file of linux-x64 is read as LinuxWorkspace reads it, which throws a
  /// LipException of the code ERR_PKG_INVALID_STATE when it cannot.
  /// </summary>
  public Task<LockFile?> Load(string workspaceRoot) => throw null!;
}

/// <summary>
/// The server lock (prot/lip-workspace.7.scd, "Server lock"), held by the process that runs the
/// server of a workspace for as long as lip run runs it, so that at most one server of the
/// workspace runs. It is the file &lt;root&gt;/.lip/server.lock, opened without sharing, as the
/// workspace lock is (WorkspaceMutex).
/// </summary>
public sealed class ServerLock : IDisposable {
  // No public constructor.
  internal ServerLock() => throw null!;

  /// <summary>
  /// Whether a process, this one included, holds the server lock of a workspace: whether its
  /// server runs. Takes no lock and creates no file; the lock file is open for a moment only,
  /// which Acquire waits out. False when that cannot be told, such as without a lock file.
  /// </summary>
  public static bool IsHeld(IFileSystem fs, string workspaceRoot) => throw null!;

  public void Dispose() => throw null!;
}

/// <summary>
/// Thrown when another process is changing the same workspace.
/// </summary>
public class WorkspaceBusyException : LipException {
  // No public constructor.
  internal WorkspaceBusyException() => throw null!;
}

// Creating package files.

/// <summary>
/// Creating package files: lip pkg init (prot/lip-pkg.1.scd, "lip pkg init") and lip pkg migrate
/// (prot/lip-compatibility.7.scd, "lip pkg migrate").
/// </summary>
public static class PackageFiles {
  /// <summary>
  /// The package file that lip pkg init writes for a package id: exactly { "format": 4, "id": id,
  /// "version": "0.1.0", "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } }.
  /// </summary>
  public static JsonObject InitDocument(string id) => throw null!;

  /// <summary>
  /// Fails, with a LipException of the code ERR_PKG_INVALID_ARGUMENT, when lip pkg init cannot write lip.toml in directory
  /// because a file or a directory of that name exists there.
  /// </summary>
  public static void CheckInit(IFileSystem fs, string directory) => throw null!;

  /// <summary>
  /// Writes the lip.toml of lip pkg init (InitDocument) in directory for a package id, which the
  /// caller has checked to be one (prot/lip-package.7.scd, "Package ids"). Fails as CheckInit
  /// does, and with IOException when lip.toml is created meanwhile: lip.toml is never replaced.
  /// </summary>
  public static Task InitAsync(
      IFileSystem fs, string directory, string id, CancellationToken cancellationToken = default)
      => throw null!;

  /// <summary>
  /// Migrates the tooth.json of format 1, 2 or 3 in directory to a lip.toml, then deletes the
  /// tooth.json (prot/lip-compatibility.7.scd, "lip pkg migrate"), asking ui for what the
  /// tooth.json does not tell. A dependency on github.com/LiteLDev/bds[#v] is written as one on
  /// github.com/LiteLDev/minecraft[#v] (prot/lip-package.7.scd, "Dependency kinds"). Returns the
  /// notes of what was dropped or converted with another meaning, in English. cancellationToken is
  /// honoured before the migration starts; once it has, it runs to its end.
  /// </summary>
  public static Task<IReadOnlyList<string>> MigrateAsync(
      IFileSystem fs,
      string directory,
      IUserInteraction ui,
      CancellationToken cancellationToken = default) => throw null!;
}

// The editor of lip.toml: drafts and their checks.

/// <summary>
/// An asset of an entry.
/// </summary>
public sealed class AssetDraft {
  /// <summary>
  /// The types of assets, in the order of prot/lip.toml.5.scd.
  /// </summary>
  public static readonly string[] Types;

  /// <summary>
  /// Whether an asset of the type may have place: "self" and "zip".
  /// </summary>
  public static bool AllowsPlace(string type) => throw null!;

  public string Type { get; set; }

  public List<string> Urls { get; set; }

  public List<PlaceDraft> Place { get; set; }

  /// <summary>
  /// The src of an embedded asset (prot/lip.toml.5.scd, "Keys"): the file of the archive of the
  /// package that the asset is; null when the asset has none.
  /// </summary>
  public string? Src { get; set; }

  /// <summary>
  /// The asset as it was read; null for a new one.
  /// </summary>
  public JsonObject? Source { get; set; }
}

/// <summary>
/// The checks of a dependency that read the network: whether its package exists, has its
/// variant, and has a version in its range.
/// </summary>
public static class DependencyChecks {
  public static RemoteCheck Check(DependencyDraft dependency, PackageLookup lookup) => throw null!;

  /// <summary>
  /// The variant of the key of a dependency: what follows its '#', or "".
  /// </summary>
  public static string Variant(string key) => throw null!;
}

/// <summary>
/// A dependency: the key, "&lt;package id&gt;" or "&lt;package id&gt;#&lt;variant&gt;", and the range.
/// </summary>
public sealed class DependencyDraft {
  public string Package { get; set; }

  public string Range { get; set; }

  /// <summary>
  /// The package id of the key, without its variant: a name without '/' stands for a
  /// repository of LiteLDev (prot/lip.toml.5.scd, "Keys").
  /// </summary>
  public string Id => throw null!;
}

/// <summary>
/// A problem of a value: its kind, and what the interface adds to it, such as the reason of a
/// library, in English, or the value it names.
/// </summary>
public sealed record DraftProblem(DraftProblemKind Kind, string? Detail = null);

/// <summary>
/// What is wrong with a value of a draft (prot/lip.toml.5.scd); the interface says it in its
/// language.
/// </summary>
public enum DraftProblemKind {
  /// <summary>
  /// The value is required and empty.
  /// </summary>
  Required,
  /// <summary>
  /// The package id is not a Go module path; Detail says why.
  /// </summary>
  NotModulePath,
  /// <summary>
  /// The version is not a SemVer version.
  /// </summary>
  NotVersion,
  /// <summary>
  /// The version starts with "v", which a version does not.
  /// </summary>
  LeadingV,
  /// <summary>
  /// The logo does not start with "https://".
  /// </summary>
  NotHttps,
  /// <summary>
  /// The name of a variant is not "" and does not match ^[a-z0-9_]+(/[a-z0-9_]+)?$.
  /// </summary>
  NotVariant,
  /// <summary>
  /// Another variant has the same name.
  /// </summary>
  DuplicateVariant,
  /// <summary>
  /// The side is not "server" or "client".
  /// </summary>
  NotSide,
  /// <summary>
  /// The platform is not a runtime identifier.
  /// </summary>
  NotPlatform,
  /// <summary>
  /// The platform is "server" or "client": the keys of lip before v0.40.
  /// </summary>
  OldPlatform,
  /// <summary>
  /// Another entry of the variant has the same side and platform.
  /// </summary>
  DuplicateEnvironment,
  /// <summary>
  /// The key of a dependency is not "&lt;package id&gt;" or "&lt;package id&gt;#&lt;variant&gt;"; Detail says
  /// why when it can.
  /// </summary>
  NotDependencyKey,
  /// <summary>
  /// Another dependency of the entry names the same package.
  /// </summary>
  DuplicateDependency,
  /// <summary>
  /// The key starts with "@" but is not a defined fake dependency ("@modpack" or "@library"):
  /// lip ignores it (prot/lip-package.7.scd, "Dependency kinds"). A notice, not a problem:
  /// HasProblems does not count it.
  /// </summary>
  IgnoredFakeDependency,
  /// <summary>
  /// The value of a defined fake dependency, "@modpack" or "@library", is not "*".
  /// </summary>
  NotFakeDependencyRange,
  /// <summary>
  /// The range is not a range; Detail is Semver's reason.
  /// </summary>
  NotRange,
  /// <summary>
  /// The type of an asset is not one of AssetDraft.Types.
  /// </summary>
  NotAssetType,
  /// <summary>
  /// An asset of a type other than "self" has no URL.
  /// </summary>
  UrlsRequired,
  /// <summary>
  /// A URL does not start with "https://".
  /// </summary>
  NotHttpsUrl,
  /// <summary>
  /// An asset of a type other than "self" and "zip" has place.
  /// </summary>
  PlaceNotAllowed,
  /// <summary>
  /// The entry has another asset of type "mcmod".
  /// </summary>
  SecondMcmod,
  /// <summary>
  /// A src or a dest is not a path; Detail is the rule it breaks.
  /// </summary>
  NotPath,
  /// <summary>
  /// A glob is not valid; Detail says why.
  /// </summary>
  NotGlob,
  /// <summary>
  /// The dest must be "" or end with "/", for a glob or a directory src.
  /// </summary>
  DestMustBeDirectory,
  /// <summary>
  /// The dest must name a file, for a file src.
  /// </summary>
  DestMustBeFile,
  /// <summary>
  /// The variant has no entry.
  /// </summary>
  NoEntries,
  /// <summary>
  /// The package file has no variant.
  /// </summary>
  NoVariants
}

/// <summary>
/// An entry of a variant (prot/lip.toml.5.scd, "Keys").
/// </summary>
public sealed class EntryDraft {
  public string Side { get; set; }

  public string Platform { get; set; }

  public List<DependencyDraft> Dependencies { get; set; }

  public List<AssetDraft> Assets { get; set; }

  public List<string> Preserve { get; set; }

  public List<string> Purge { get; set; }

  public List<string> PreInstall { get; set; }

  public List<string> PostInstall { get; set; }

  public List<string> PreUninstall { get; set; }

  public List<string> PostUninstall { get; set; }

  /// <summary>
  /// The entry as it was read, whose other keys ToJson keeps; null for a new entry.
  /// </summary>
  public JsonObject? Source { get; set; }

  /// <summary>
  /// The names of the hooks, in the order of prot/lip.toml.5.scd.
  /// </summary>
  public static readonly string[] HookNames;

  /// <summary>
  /// The commands of a hook, by its index in HookNames.
  /// </summary>
  public List<string> Hook(int index) => throw null!;
}

/// <summary>
/// What is expected when the package of a draft is installed in a workspace with a game version
/// and a LeviLamina version, as the catalogue tells: for the package itself, and for each of
/// its dependencies. Only the dependencies of the package are looked at, not theirs; lip install
/// decides.
/// </summary>
public static class InstallPrediction {
  /// <summary>
  /// The side and the platform that the interface installs for (prot/lip.1.scd,
  /// "Environment").
  /// </summary>
  public const string Side = "server";

  /// <summary>
  /// The entry of a variant of the draft that would be installed: that for the server on
  /// win-x64, or null.
  /// </summary>
  public static EntryDraft? Entry(PackageDraft draft, string variant) => throw null!;

  /// <summary>
  /// The package of the draft itself, in the variant.
  /// </summary>
  public static Prediction Self(PackageDraft draft, string variant) => throw null!;

  /// <summary>
  /// A dependency, with what was found out about its package, and about LeviLamina.
  /// </summary>
  public static Prediction Dependency(
      DependencyDraft dependency,
      SemVersion game,
      SemVersion? loader,
      PackageLookup lookup,
      PackageLookup? loaderLookup = null) => throw null!;
}

/// <summary>
/// What the user edits of a package file (prot/lip.toml.5.scd, "Keys"), as written: each
/// string is the template as written, not its rendering. Every text is what the user typed;
/// an empty optional text stands for a key that is not written.
///
/// A draft read from a lip.toml (Read) keeps the value it was read from, so that ToJson changes
/// only what the draft changed: keys that the draft has no field for keep their values.
/// </summary>
public sealed class PackageDraft {
  public string Id { get; set; }

  public string Version { get; set; }

  public string Name { get; set; }

  public string Description { get; set; }

  public List<string> Tags { get; set; }

  public string Logo { get; set; }

  public List<VariantDraft> Variants { get; set; }

  /// <summary>
  /// What lip pkg init writes (prot/lip-pkg.1.scd), with the id given: the version 0.1.0 and
  /// one entry of the default variant for the server on win-x64.
  /// </summary>
  public static PackageDraft New(string id = "") => throw null!;

  /// <summary>
  /// The draft of a lip.toml as written (TomlJson.Parse). Throws PackageDraftException when a
  /// key that the draft has a field for holds a value of another type.
  /// </summary>
  public static PackageDraft Read(JsonObject written) => throw null!;

  /// <summary>
  /// The lip.toml as written with the values of the draft: original, when given, with the keys
  /// of the draft set to its values, and those that it leaves empty removed, every other key
  /// kept as it is; format is 4. original is not changed.
  /// </summary>
  public JsonObject ToJson(JsonObject? original = null) => throw null!;
}

/// <summary>
/// The checks of the values of a draft that need no network, each as prot/lip.toml.5.scd and
/// lip.schema.toml state it: null when the value is valid. A value that holds a template
/// ({{ … }}) is checked once it is rendered, by Document.
/// </summary>
public static partial class PackageDraftChecks {
  public static DraftProblem? Id(string id) => throw null!;

  public static DraftProblem? Version(string version) => throw null!;

  public static DraftProblem? Logo(string logo) => throw null!;

  /// <summary>
  /// The name of a variant, among the names of every variant of the draft.
  /// </summary>
  public static DraftProblem? VariantName(string name, IEnumerable<string> all) => throw null!;

  public static DraftProblem? Side(string side) => throw null!;

  /// <summary>
  /// The platform of an entry, among the entries of its variant.
  /// </summary>
  public static DraftProblem? Platform(
      EntryDraft entry,
      IEnumerable<EntryDraft> variant) => throw null!;

  /// <summary>
  /// The key of a dependency, among the dependencies of its entry.
  /// </summary>
  public static DraftProblem? DependencyKey(
      DependencyDraft dependency,
      IEnumerable<DependencyDraft> entry) => throw null!;

  /// <summary>
  /// The range of a dependency: "*" for the virtual dependency "@modpack", otherwise a range.
  /// </summary>
  public static DraftProblem? DependencyRange(DependencyDraft dependency) => throw null!;

  public static DraftProblem? Range(string range) => throw null!;

  public static DraftProblem? AssetType(string type) => throw null!;

  /// <summary>
  /// The URLs of an asset as a whole: whether it has one when it needs one. An embedded asset,
  /// one with a src (prot/lip.toml.5.scd, "Keys"), needs none.
  /// </summary>
  public static DraftProblem? Urls(AssetDraft asset) => throw null!;

  public static DraftProblem? Url(string url) => throw null!;

  /// <summary>
  /// The type of an asset among the assets of its entry: at most one is "mcmod", unless the
  /// entry is that of a modpack (prot/lip.toml.5.scd, "Keys").
  /// </summary>
  public static DraftProblem? Mcmod(
      AssetDraft asset,
      IEnumerable<AssetDraft> entry,
      bool modpack = false) => throw null!;

  /// <summary>
  /// Place in an asset of its type.
  /// </summary>
  public static DraftProblem? PlaceAllowed(AssetDraft asset) => throw null!;

  /// <summary>
  /// The src of a member of place (prot/lip.toml.5.scd, "Places").
  /// </summary>
  public static DraftProblem? Src(PlaceDraft place) => throw null!;

  /// <summary>
  /// The dest of a member of place, which depends on the form of its src.
  /// </summary>
  public static DraftProblem? Dest(PlaceDraft place) => throw null!;

  /// <summary>
  /// A glob of preserve or purge (prot/lip.toml.5.scd, "Globs"). An empty one is left out.
  /// </summary>
  public static DraftProblem? Glob(string glob) => throw null!;

  /// <summary>
  /// Every problem of a draft that the checks above find, for a draft that is to be saved.
  /// </summary>
  public static bool HasProblems(PackageDraft draft) => throw null!;

  /// <summary>
  /// Why the package file as written is not valid, with its templates rendered
  /// (PackageFileParser), as lip says it; null when it is valid.
  /// </summary>
  public static string? Document(JsonObject written) => throw null!;
}

/// <summary>
/// Thrown when a lip.toml cannot be edited as a PackageDraft: a key of prot/lip.toml.5.scd
/// holds a value of another type than the one it must have, which the editor has no field for.
/// </summary>
public sealed class PackageDraftException : LipException {
  // No public constructor.
  internal PackageDraftException() => throw null!;
}

/// <summary>
/// Reads and writes the lip.toml of a directory for the editor.
/// </summary>
public static class PackageFileStore {
  /// <summary>
  /// Reads the lip.toml of a directory; one that does not exist has no text. Throws
  /// TomlFormatException when it is not a TOML file that represents a JSON object, and
  /// IOException when it cannot be read.
  /// </summary>
  public static PackageFileText Read(IFileSystem fs, string directory) => throw null!;

  /// <summary>
  /// The text to write for a draft: for a file that exists, its text changed as little as it
  /// can be (TomlPatcher), or written whole when it cannot be; otherwise written whole.
  /// </summary>
  public static PackageFileUpdate Update(PackageFileText file, PackageDraft draft) => throw null!;

  /// <summary>
  /// Whether the file is still as it was read: false when it was changed, created or deleted
  /// since.
  /// </summary>
  public static bool Unchanged(IFileSystem fs, PackageFileText file) => throw null!;

  /// <summary>
  /// Writes the text to the file atomically (prot/lip-protocol.7.scd, "Files"): to a file next to it
  /// that then replaces it. A byte order mark that the file had is kept.
  /// </summary>
  public static void Write(IFileSystem fs, PackageFileText file, string text) => throw null!;
}

/// <summary>
/// A lip.toml as the editor read it: its path, and, when it exists, its text and its value as
/// written (TomlJson), templates not rendered.
/// </summary>
public sealed record PackageFileText(
    string Path,
    string? Text,
    JsonObject? Written,
    bool Bom = false) {
  public bool Exists => throw null!;
}

/// <summary>
/// What the editor writes to lip.toml: the text, and whether it keeps the text of the file that
/// was read, its comments among it, where the values did not change.
/// </summary>
public sealed record PackageFileUpdate(string Text, bool KeepsText, bool Changed);

/// <summary>
/// What the editor found out about a package on the network: its file of the catalogue
/// (prot/lip-tui.1.scd, "Catalogue") when the catalogue lists it, otherwise the versions of
/// its version tags, or of the server; or why it could not find out.
/// </summary>
public sealed record PackageLookup(
    CatalogDetail? Detail,
    IReadOnlyList<SemVersion> Versions,
    string? Error = null) {
  public static PackageLookup Of(CatalogDetail detail) => throw null!;

  public static PackageLookup Of(IEnumerable<SemVersion> versions) => throw null!;

  public static PackageLookup Failed(string error) => throw null!;

  /// <summary>
  /// The versions of the package that have the variant, from highest to lowest.
  /// </summary>
  public IReadOnlyList<SemVersion> VersionsOf(string variant) => throw null!;
}

/// <summary>
/// A member of place: src and dest.
/// </summary>
public sealed class PlaceDraft {
  public string Src { get; set; }

  public string Dest { get; set; }

  /// <summary>
  /// The member as it was read; null for a new one.
  /// </summary>
  public JsonObject? Source { get; set; }
}

/// <summary>
/// What is expected of a package when it is installed: Package names it.
/// </summary>
public sealed record Prediction(
    string Package,
    PredictionOutcome Outcome,
    PredictionReason Reason,
    string? Detail = null);

/// <summary>
/// How the installation of a package is expected to go.
/// </summary>
public enum PredictionOutcome {
  Installs,
  Fails,
  /// <summary>
  /// What the catalogue says is not enough to tell.
  /// </summary>
  Unknown
}

/// <summary>
/// Why the installation of a package is expected to go as it does.
/// </summary>
public enum PredictionReason {
  /// <summary>
  /// The package has an entry for the server on win-x64 in the variant.
  /// </summary>
  HasEntry,
  /// <summary>
  /// The package has no entry for the server on win-x64 in the variant.
  /// </summary>
  NoEntry,
  /// <summary>
  /// The game version chosen is in the range Detail.
  /// </summary>
  GameInRange,
  /// <summary>
  /// The game version chosen is not in the range Detail.
  /// </summary>
  GameOutOfRange,
  /// <summary>
  /// The LeviLamina version chosen is in the range Detail.
  /// </summary>
  LoaderInRange,
  /// <summary>
  /// The LeviLamina version chosen is not in the range Detail.
  /// </summary>
  LoaderOutOfRange,
  /// <summary>
  /// No LeviLamina is chosen, and the package depends on it.
  /// </summary>
  NoLoader,
  /// <summary>
  /// The LeviLamina version chosen is not for the game version chosen.
  /// </summary>
  LoaderNotForGame,
  /// <summary>
  /// The version Detail would be installed.
  /// </summary>
  WouldInstall,
  /// <summary>
  /// No version is in the range.
  /// </summary>
  NoVersionInRange,
  /// <summary>
  /// No version in the range fits the game and the LeviLamina chosen; Detail is the highest
  /// version in the range.
  /// </summary>
  NoVersionFits,
  /// <summary>
  /// The version Detail is in the range, but the catalogue does not list the package, so
  /// whether it fits is not known.
  /// </summary>
  CompatibilityUnknown,
  /// <summary>
  /// What the package is could not be found out; Detail says why.
  /// </summary>
  CannotCheck
}

/// <summary>
/// The ranges that the editor offers for a dependency on a version that the user chose, each a
/// range (prot/lip-package.7.scd, "Terms").
/// </summary>
public enum RangePreset {
  /// <summary>
  /// Every version from the one chosen up to the next minor version: its patch versions that
  /// are not lower than it, as ~ means: ~1.4.2. What the editor recommends.
  /// </summary>
  Patch,
  /// <summary>
  /// Every version from the one chosen up to the next major version, as ^ means: ^1.4.2.
  /// </summary>
  Minor,
  /// <summary>
  /// The version chosen or any higher one: &gt;=1.4.2.
  /// </summary>
  AtLeast,
  /// <summary>
  /// The version chosen only: 1.4.2.
  /// </summary>
  Exact,
  /// <summary>
  /// Any version: *.
  /// </summary>
  Any
}

public static class RangePresets {
  /// <summary>
  /// The presets in the order the editor offers them, the recommended one first.
  /// </summary>
  public static IReadOnlyList<RangePreset> All { get; }

  /// <summary>
  /// The range of a preset for a version.
  /// </summary>
  public static string Of(RangePreset preset, SemVersion version) => throw null!;

  /// <summary>
  /// The preset that gives a range for a version, or null when none does.
  /// </summary>
  public static RangePreset? Match(string range, SemVersion version) => throw null!;

  /// <summary>
  /// The version that a range starts at, when it is one that a preset gives: what the editor
  /// takes as the version chosen for a dependency that was read.
  /// </summary>
  public static SemVersion? Start(string range) => throw null!;
}

public sealed record RemoteCheck(RemoteStatus Status, RemoteReason Reason, string? Detail = null);

/// <summary>
/// What a check of a dependency found.
/// </summary>
public enum RemoteReason {
  /// <summary>
  /// The highest version in the range is Detail.
  /// </summary>
  NewestInRange,
  /// <summary>
  /// No version is in the range; Detail is the highest version, when there is one.
  /// </summary>
  NoVersionInRange,
  /// <summary>
  /// The package has no version, or no repository: it cannot be found.
  /// </summary>
  NotFound,
  /// <summary>
  /// The package has no variant Detail.
  /// </summary>
  NoVariant,
  /// <summary>
  /// The check could not be made; Detail says why.
  /// </summary>
  CannotCheck
}

/// <summary>
/// How a check that reads the network came out.
/// </summary>
public enum RemoteStatus {
  Valid,
  Invalid,
  /// <summary>
  /// The check could not be made, such as when the network cannot be reached.
  /// </summary>
  Unknown
}

/// <summary>
/// A variant: its name, "" for the default variant, and its entries.
/// </summary>
public sealed class VariantDraft {
  public string Name { get; set; }

  public List<EntryDraft> Entries { get; set; }
}
