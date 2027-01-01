using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Internal.Json;

namespace Lip.Sdk;

/// A parsed package file (protocol/lip.toml.5.scd).
public sealed class PackageFile {
  internal PackageFile(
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

  /// Selects the entry of variant for side and platform (protocol/lip-package.7.scd, "Resolution",
  /// step 2); null when none matches.
  public Entry? SelectEntry(string variant, string side, string platform) {
    ArgumentNullException.ThrowIfNull(variant);
    ArgumentNullException.ThrowIfNull(side);
    ArgumentNullException.ThrowIfNull(platform);
    VariantEntries? found = Variants.FirstOrDefault(v => v.Name == variant);
    return found?.Entries.FirstOrDefault(e => e.Side == side && e.Platform == platform);
  }
}

/// Human-readable metadata of a package file (protocol/lip.toml.5.scd, "Keys").
public sealed record Info(
    string? Name,
    string? Description,
    IReadOnlyList<string> Tags,
    string? Logo);

/// A variant name and its entries (protocol/lip.toml.5.scd, "Keys").
public sealed record VariantEntries(string Name, IReadOnlyList<Entry> Entries);

/// One entry of a variant (protocol/lip.toml.5.scd, "Keys").
public sealed record Entry(
    string Side,
    string Platform,
    IReadOnlyList<Dependency> Deps,
    bool Modpack,
    IReadOnlyList<Asset> Assets,
    IReadOnlyList<string> Preserve,
    IReadOnlyList<string> Purge,
    Hooks Hooks);

/// A dependency key and version range (protocol/lip.toml.5.scd, "Keys").
public sealed record Dependency(string Key, string Range);

/// An asset of an entry (protocol/lip.toml.5.scd, "Keys").
public sealed record Asset(
    string Type,
    IReadOnlyList<string> Urls,
    string? Src,
    IReadOnlyList<Place> Place);

/// One placement mapping of an asset (protocol/lip.toml.5.scd, "Places").
public sealed record Place(string Src, string Dest);

/// Hook commands of an entry (protocol/lip.toml.5.scd, "Keys").
public sealed record Hooks(
    IReadOnlyList<string> PreInstall,
    IReadOnlyList<string> PostInstall,
    IReadOnlyList<string> PreUninstall,
    IReadOnlyList<string> PostUninstall);

/// Options for LipClient.InitPackageAsync (protocol/lip-pkg.1.scd, "lip pkg init").
public sealed record InitOptions(string Id);

/// User prompt interface for LipClient.MigratePackageAsync (protocol/lip-compatibility.7.scd, "lip pkg
/// migrate").
public interface IAsker {
  string? AskValid(string question, Func<string, string?> validate);

  void Note(string note);
}
