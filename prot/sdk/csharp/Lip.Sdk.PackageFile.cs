// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.PackageFile (prot/lip-sdk.3.scd, "packagefile").
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: every item of
// prot/lip-sdk.3.scd is declared here, and no public item outside it is part of the API
// (prot/lip-protocol.7.scd). What each operation does is defined by the pages of prot/ named in
// the doc comments.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task is asynchronous). A class none of whose constructors is part of the API lists an internal
// one, so that it gets no default one.

namespace Lip.Sdk.PackageFile;

/// <summary>
/// Operations and constants of the module packagefile (prot/lip-sdk.3.scd, "packagefile";
/// prot/lip.toml.5.scd; prot/state.json.5.scd).
/// </summary>
public static class PackageFile {
  /// <summary>
  /// The state file path relative to a workspace: .lip/state.json.
  /// </summary>
  public const string StateFileName = ".lip/state.json";

  /// <summary>
  /// The journal file path relative to a workspace: .lip/journal.
  /// </summary>
  public const string JournalFileName = ".lip/journal";

  /// <summary>
  /// The workspace lock file path relative to a workspace: .lip/lock.
  /// </summary>
  public const string LockFileName = ".lip/lock";

  /// <summary>
  /// Parses a lip.toml document with its templates rendered (prot/lip.toml.5.scd).
  /// </summary>
  public static PackageFileDocument Parse(byte[] text) => throw null!;

  /// <summary>
  /// Reads the state file of workspace (prot/state.json.5.scd); null when none exists.
  /// </summary>
  public static StateFile? ReadState(string workspace) => throw null!;

  /// <summary>
  /// Initializes lip.toml in directory (prot/lip-pkg.1.scd, "lip pkg init").
  /// </summary>
  public static Task<PackageFileDocument> InitAsync(
      string directory,
      InitOptions options,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Migrates tooth.json in directory to lip.toml (prot/lip-compatibility.7.scd, "lip pkg
  /// migrate").
  /// </summary>
  public static Task<PackageFileDocument> MigrateAsync(
      string directory,
      IAsker answer,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Opens a Draft editor over an existing lip.toml, or a new draft when text is null
  /// (prot/lip-tui.1.scd, "Package file").
  /// </summary>
  public static Draft Draft(byte[]? text = null) => throw null!;
}

/// <summary>
/// A parsed package file (prot/lip.toml.5.scd; spelled PackageFileDocument so class PackageFile
/// holds the module operations).
/// </summary>
public sealed class PackageFileDocument {
  internal PackageFileDocument() => throw null!;

  public int Format { get; }

  public string Id { get; }

  public string Version { get; }

  public Info? Info { get; }

  public IReadOnlyList<VariantEntries> Variants { get; }

  /// <summary>
  /// Serializes the package file back to TOML bytes.
  /// </summary>
  public byte[] Serialize() => throw null!;

  /// <summary>
  /// Selects the entry of variant for side and platform (prot/lip-package.7.scd, "Resolution",
  /// step 2); null when none matches.
  /// </summary>
  public Entry? SelectEntry(string variant, string side, string platform) => throw null!;
}

/// <summary>
/// Human-readable metadata of a package file (prot/lip.toml.5.scd, "Keys").
/// </summary>
public sealed record Info(
    string? Name,
    string? Description,
    IReadOnlyList<string> Tags,
    string? Logo);

/// <summary>
/// A variant name and its entries (prot/lip.toml.5.scd, "Keys").
/// </summary>
public sealed record VariantEntries(string Name, IReadOnlyList<Entry> Entries);

/// <summary>
/// One entry of a variant (prot/lip.toml.5.scd, "Keys").
/// </summary>
public sealed record Entry(
    string Side,
    string Platform,
    IReadOnlyList<Dependency> Deps,
    bool Modpack,
    IReadOnlyList<Asset> Assets,
    IReadOnlyList<string> Preserve,
    IReadOnlyList<string> Purge,
    Hooks Hooks);

/// <summary>
/// A dependency key and version range (prot/lip.toml.5.scd, "Keys").
/// </summary>
public sealed record Dependency(string Key, string Range);

/// <summary>
/// An asset of an entry (prot/lip.toml.5.scd, "Keys").
/// </summary>
public sealed record Asset(
    string Type,
    IReadOnlyList<string> Urls,
    string? Src,
    IReadOnlyList<Place> Place);

/// <summary>
/// One placement mapping of an asset (prot/lip.toml.5.scd, "Places").
/// </summary>
public sealed record Place(string Src, string Dest);

/// <summary>
/// Hook commands of an entry (prot/lip.toml.5.scd, "Keys").
/// </summary>
public sealed record Hooks(
    IReadOnlyList<string> PreInstall,
    IReadOnlyList<string> PostInstall,
    IReadOnlyList<string> PreUninstall,
    IReadOnlyList<string> PostUninstall);

/// <summary>
/// The state file .lip/state.json of a workspace (prot/state.json.5.scd).
/// </summary>
public sealed record StateFile(
    int Format,
    string Side,
    string Platform,
    StateGame? Game,
    IReadOnlyList<StatePackage> Packages);

/// <summary>
/// The game recorded in a state file (prot/state.json.5.scd, game): BuildHint is "", "windows"
/// or "linux".
/// </summary>
public sealed record StateGame(string Build, string BuildHint);

/// <summary>
/// An installed package recorded in a state file (prot/state.json.5.scd).
/// </summary>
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

/// <summary>
/// A file of another installed package overridden by a package (prot/state.json.5.scd).
/// </summary>
public sealed record Override(string Path, string Owner, string Backup, bool Executable);

/// <summary>
/// Options for PackageFile.InitAsync (prot/lip-pkg.1.scd, "lip pkg init").
/// </summary>
public sealed record InitOptions(string Id);

/// <summary>
/// User prompt interface for PackageFile.MigrateAsync (prot/lip-compatibility.7.scd, "lip pkg
/// migrate").
/// </summary>
public interface IAsker {
  string? AskValid(string question, Func<string, string?> validate);

  void Note(string note);
}

/// <summary>
/// Editor of a package file (prot/lip-tui.1.scd, "Package file").
/// </summary>
public sealed class Draft {
  internal Draft() => throw null!;

  public IReadOnlyList<Issue> Check() => throw null!;

  public void Set(string key, string? value) => throw null!;

  public byte[] Save() => throw null!;
}

/// <summary>
/// A validation issue reported by Draft.Check (prot/lip-sdk.3.scd, "packagefile").
/// </summary>
public sealed record Issue(string Key, string Message);
