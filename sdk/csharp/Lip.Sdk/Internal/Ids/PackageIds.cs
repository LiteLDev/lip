namespace Lip.Sdk.Internal.Ids;

/// Package ids (protocol/lip-package.7.scd, "Package ids") and package specs
/// (id[#variant][@version]).
internal static class PackageIds {
  /// Whether a string is a package id.
  public static bool IsValid(string id) => Check(id) is null;

  /// Why a string is not a package id, or null when it is one.
  public static string? Check(string id) {
    ArgumentNullException.ThrowIfNull(id);
    return Golang.Module.CheckPath(id)?.Message;
  }

  /// The identity of a package of an id in a variant: the id, followed by '#' and the variant
  /// when that is not "".
  public static string Identity(string id, string variant) =>
      variant.Length == 0 ? id : $"{id}#{variant}";

  /// A package spec, id[#variant][@version], split into its parts: the version is null without
  /// '@', the variant "" without '#'. The id is not checked.
  public static (string Id, string Variant, string? Version) ParseSpec(string spec) {
    ArgumentNullException.ThrowIfNull(spec);
    int at = spec.IndexOf('@');
    string? version = at < 0 ? null : spec[(at + 1)..];
    string location = at < 0 ? spec : spec[..at];
    int hash = location.IndexOf('#');
    return hash < 0
        ? (location, "", version)
        : (location[..hash], location[(hash + 1)..], version);
  }

  /// The package spec of an id, a variant and a version: the reverse of ParseSpec.
  public static string FormatSpec(string id, string variant, string? version) =>
      Identity(id, variant) + (version is null ? "" : $"@{version}");
}
