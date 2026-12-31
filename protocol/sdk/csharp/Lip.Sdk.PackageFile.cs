// The declarations of the lip SDK for C#. What they do is defined by protocol/lip-sdk.3.scd.

using System.Text.Json;

namespace Lip.Sdk.PackageFile;

/// <summary>Operations and constants of the module packagefile.</summary>
public static class PackageFile {
  /// <summary>The state file path relative to a workspace: .lip/state.json.</summary>
  public const string StateFileName = ".lip/state.json";

  /// <summary>The journal file path relative to a workspace: .lip/journal.</summary>
  public const string JournalFileName = ".lip/journal";

  /// <summary>The workspace lock file path relative to a workspace: .lip/lock.</summary>
  public const string LockFileName = ".lip/lock";

  /// <summary>Parses a lip.toml document with its templates rendered.</summary>
  public static PackageFileDocument Parse(byte[] text) => throw null!;

  /// <summary>Reads the state file of workspace; null when none exists.</summary>
  public static StateFile? ReadState(string workspace) => throw null!;

  /// <summary>Initializes lip.toml in directory.</summary>
  public static Task<PackageFileDocument> InitAsync(
      string directory,
      InitOptions options,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>Migrates tooth.json in directory to lip.toml.</summary>
  public static Task<PackageFileDocument> MigrateAsync(
      string directory,
      IAsker answer,
      CancellationToken cancellationToken = default) => throw null!;
}

/// <summary>A parsed package file.</summary>
public sealed class PackageFileDocument {
  internal PackageFileDocument() => throw null!;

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
    PackageFileDocument Manifest,
    string Variant,
    bool Explicit,
    string Ref,
    string? Commit,
    IReadOnlyList<string> Files,
    string? HooksConfirmed,
    IReadOnlyList<Override> Overrides,
    IReadOnlyDictionary<string, JsonElement>? AssetData = null);

/// <summary>A file of another installed package overridden by a package.</summary>
public sealed record Override(string Path, string Owner, string Backup, bool Executable);

/// <summary>Options for PackageFile.InitAsync.</summary>
public sealed record InitOptions(string Id);

/// <summary>User prompt interface for PackageFile.MigrateAsync.</summary>
public interface IAsker {
  string? AskValid(string question, Func<string, string?> validate);

  void Note(string note);
}
