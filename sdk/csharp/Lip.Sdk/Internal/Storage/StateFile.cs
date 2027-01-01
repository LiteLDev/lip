using System.Text.Json;
using System.Text.Json.Serialization;
using Lip.Sdk.Internal.Mcmod;

namespace Lip.Sdk.Internal.Storage;

/// The state file (protocol/state.json.5.scd, state.schema.json).
internal record LockFile {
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

  /// The game of the workspace (protocol/lip-package.7.scd, "The game"), as the file holds it; null
  /// when it has none. In memory, the game the package of the game among Packages was read
  /// from, kept as it is while that package names one of its game versions.
  [JsonPropertyName("game")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public LockedGame? Game { get; init; }
}

/// The game that the state file records (protocol/state.json.5.scd, game): its build
/// (protocol/lip-package.7.scd, "Game versions") and its build hint: "windows" or "linux" in a
/// workspace of the server, "" in an instance.
internal record LockedGame {
  [JsonPropertyName("build")]
  public required string Build { get; init; }

  [JsonPropertyName("build_hint")]
  public string BuildHint { get; init; } = "";
}

/// An installed package in the state file (protocol/state.json.5.scd).
internal record LockedPackage {
  /// Its package file, as protocol/lip-package.7.scd, "Resolution" read it (for a package read from a
  /// tooth.json, the one protocol/lip-compatibility.7.scd, "tooth.json" derives from it for the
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
  public required string Ref { get; init; }

  /// For a package from a remote repository, the commit its archive was at (lowercase hex);
  /// otherwise null, and omitted.
  [JsonPropertyName("commit")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public string? Commit { get; init; }

  /// Owned files, workspace-relative, '/'-separated and in the mods/ form.
  [JsonPropertyName("files")]
  public required List<string> Files { get; init; }

  /// Opaque per-asset-type state persisted by host IAssetHandler (protocol/state.json.5.scd).
  [JsonPropertyName("asset_data")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public Dictionary<string, JsonElement>? AssetData { get; init; }

  /// The hooks hash of the package whose hook commands the user let run (protocol/lip-workspace.7.scd,
  /// "Confirming hook commands"), or null.
  [JsonPropertyName("hooks_confirmed")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public string? HooksConfirmed { get; init; }

  /// Files of other installed packages that this package overrode, backed up under .lip/overrides/
  /// (protocol/state.json.5.scd). Null or empty when the package overrode no files.
  [JsonPropertyName("overrides")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public List<FileOverride>? Overrides { get; init; }

  /// The package id, the "id" of the manifest.
  [JsonIgnore]
  public string Id => StringMember("id");

  /// The version, the "version" of the manifest.
  [JsonIgnore]
  public string Version => StringMember("version");

  /// The identity (protocol/lip-package.7.scd, "Resolution").
  [JsonIgnore]
  public string Identity => Package.GetIdentity(Id, Variant);

  private string StringMember(string name) =>
      Manifest.ValueKind == JsonValueKind.Object
      && Manifest.TryGetProperty(name, out JsonElement value)
      && value.ValueKind == JsonValueKind.String
          ? value.GetString()!
          : "";
}

/// One file of another installed package that a package overrode (protocol/state.json.5.scd).
internal record FileOverride {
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
