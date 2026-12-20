using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Json;
using Lip.Sdk.Mcmod.Compat;

namespace Lip.Sdk.Mcmod;

/// The file that the package file of an installed package was read from (protocol/lip-workspace.7.scd,
/// "Role variants", rule 4).
internal enum PackageOrigin {
  /// Not known without reading the archive of the package.
  Unknown,

  /// A package file (lip.toml).
  PackageFile,

  /// A tooth.json.
  ToothJson,

  /// The archive of the package cannot be read: the package is read as it is written.
  Unreadable,
}

/// Role variants of the workspaces of the client (protocol/lip-workspace.7.scd, "Workspaces of the
/// client", "Role variants"; protocol/state.json.5.scd, "The origin of a package file"), which the
/// engine applies with EngineOptions.LegacyRoleVariants in a workspace of the client only.
///
/// A package read from a tooth.json keeps its client build in its variant "client" (or
/// "client_&lt;y&gt;" beside "&lt;y&gt;"), a role variant; a later release of the same package read
/// from a lip.toml keeps it in "" (or "&lt;y&gt;"). With the option on:
///
/// 1. A dependency on "X#client" of a package read from a tooth.json names, among the releases of
///    X read from a lip.toml, the candidates of "X" (Resolver, GraphSolver), which have the
///    identity and the source "X".
/// 2. A tooth.json "X#client" and a lip.toml "X" are two builds of one package: no operation
///    installs both unless both were installed before (GraphSolver).
/// 3. A request whose candidate is the other build of an installed package replaces it in place
///    (McmodService).
/// 4. The state file records with each package that the operation installs the file its package
///    file was read from (MarkerKey); without that, the shape of the package file, or else its
///    archive, tells.
internal static class RoleVariants {
  /// The member of the manifest of a package in the state file that names the file its package
  /// file was read from (protocol/state.json.5.scd, "The origin of a package file").
  public const string MarkerKey = "x-levilauncher-read-from";

  /// The role variant of the default variant.
  public const string Client = "client";

  /// Whether a variant is a role variant: "client" or "client_&lt;y&gt;" with a variant name y.
  public static bool IsRole(string variant) => Canonical(variant) != variant;

  /// The variant that rule 1 looks up for a role variant ("client" → "", "client_&lt;y&gt;" →
  /// "&lt;y&gt;"); any other variant is itself.
  public static string Canonical(string variant) =>
      variant == Client ? ""
      : variant.StartsWith(Client + "_", StringComparison.Ordinal)
          && Ref.IsValidVariant(variant[(Client.Length + 1)..])
          ? variant[(Client.Length + 1)..]
      : variant;

  /// The role variant of a variant: "" → "client", "&lt;y&gt;" → "client_&lt;y&gt;".
  public static string RoleOf(string variant) => variant == "" ? Client : $"{Client}_{variant}";

  /// The name of the file that a package file was read from, as MarkerKey names it.
  public static string FileName(bool fromToothJson) =>
      fromToothJson ? ToothCompat.ToothFileName : PackageFormat.FileName;

  /// The origin that the manifest of an installed package records (MarkerKey), or Unknown.
  public static PackageOrigin Recorded(JsonElement manifest) =>
      manifest.ValueKind == JsonValueKind.Object
      && manifest.TryGetProperty(MarkerKey, out JsonElement value)
          ? value.ValueKind == JsonValueKind.String
              && value.GetString() == ToothCompat.ToothFileName
              ? PackageOrigin.ToothJson
              : PackageOrigin.PackageFile
          : PackageOrigin.Unknown;

  /// Whether the manifest of an installed package records that it was read from a tooth.json.
  public static bool RecordsToothJson(JsonElement manifest) =>
      Recorded(manifest) == PackageOrigin.ToothJson;

  /// The manifest with MarkerKey naming the file it was read from, replacing any value of it.
  public static JsonElement Marked(JsonElement manifest, bool fromToothJson) {
    if (manifest.ValueKind != JsonValueKind.Object) {
      return manifest;
    }

    string file = FileName(fromToothJson);
    if (manifest.TryGetProperty(MarkerKey, out JsonElement value)
        && value.ValueKind == JsonValueKind.String && value.GetString() == file) {
      return manifest;
    }

    JsonObject json = JsonNode.Parse(manifest.GetRawText())!.AsObject();
    json[MarkerKey] = file;
    return JsonSerializer.SerializeToElement(json, LipJsonContext.Default.JsonNode);
  }

  /// The origin of an installed package told without reading its archive (rule 4): the one its
  /// manifest records; otherwise a package file when the manifest is not shaped like a package
  /// file derived from a tooth.json for the environment (another top-level key than format, id,
  /// version, info and variants, a variant without exactly one entry, an entry of another side or
  /// platform, or an asset of type "mcmod"); otherwise Unknown.
  public static PackageOrigin Known(JsonElement manifest, LipEnvironment environment) {
    if (Recorded(manifest) is var recorded and not PackageOrigin.Unknown) {
      return recorded;
    }

    if (manifest.ValueKind != JsonValueKind.Object) {
      return PackageOrigin.PackageFile;
    }

    foreach (JsonProperty member in manifest.EnumerateObject()) {
      if (member.Name is not (PackageFormat.FormatKey or "id" or "version" or "info"
          or "variants")) {
        return PackageOrigin.PackageFile;
      }
    }

    PackageFileDocument document;
    try {
      document = PackageFileParser.Parse(manifest);
    }
    catch (PackageFormatException) {
      return PackageOrigin.PackageFile;
    }

    foreach (IReadOnlyList<PackageEntry> entries in document.Variants.Values) {
      if (entries.Count != 1 || !entries[0].Contains(environment)
          || entries[0].Assets.Any(a => !a.IsBuiltIn)) {
        return PackageOrigin.PackageFile;
      }
    }

    return PackageOrigin.Unknown;
  }

  /// Whether an entry of the package file of a manifest depends on a role variant.
  public static bool DependsOnRole(JsonElement manifest) {
    try {
      return PackageFileParser.Parse(manifest).Variants.Values.Any(
          entries => entries.Any(e => e.Dependencies.Any(d => IsRole(d.Source.Variant))));
    }
    catch (PackageFormatException) {
      return false;
    }
  }

  /// The key that tells two builds of one package (rule 2): the folded "X" for a role variant
  /// "X#client" read from a tooth.json, and for a package "X" without a role variant read from a
  /// package file; null otherwise.
  public static string? BuildKey(string id, string variant, bool fromToothJson) =>
      (fromToothJson, IsRole(variant)) switch {
        (true, true) => PackageNames.Fold(Package.GetIdentity(id, Canonical(variant))),
        (false, false) => PackageNames.Fold(Package.GetIdentity(id, variant)),
        _ => null,
      };
}

/// The origin of an installed package, read when first needed (rule 4 of "Role variants"); the
/// candidate of an installed package carries it.
internal sealed class LazyOrigin(Func<Task<PackageOrigin>> read, bool readsArchive) {
  private readonly Lazy<Task<PackageOrigin>> _value = new(read);

  /// An origin known already, without reading the archive.
  public static LazyOrigin Of(PackageOrigin origin) {
    LazyOrigin known = new(() => Task.FromResult(origin), readsArchive: false);
    _ = known.Get();
    return known;
  }

  /// Whether the origin is read from the archive of the package.
  public bool ReadsArchive { get; } = readsArchive;

  public Task<PackageOrigin> Get() => _value.Value;

  /// The origin when it has been read, or null.
  public PackageOrigin? Known =>
      _value.IsValueCreated && _value.Value.IsCompletedSuccessfully ? _value.Value.Result : null;
}
