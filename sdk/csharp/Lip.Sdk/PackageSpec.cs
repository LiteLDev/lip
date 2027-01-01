namespace Lip.Sdk;

/// A parsed remote repository package spec: id, variant ("" for the default variant) and
/// optional version (protocol/lip-sdk.3.scd, "Lip").
public sealed record PackageSpec(string Id, string Variant, string? Version);

/// A classified key of deps (protocol/lip-sdk.3.scd, "Dependency kinds"): Kind is "fake", "ignored",
/// "virtual" or "normal".
public sealed record DependencyKey(
    string Key,
    string Kind,
    bool Short,
    string Expanded,
    string? Id,
    string? Variant,
    string? BuildHint,
    string? Canonical);

/// A parsed levimc: link (protocol/lip-uri.7.scd): Side is "server", "client" or "".
public sealed record DeepLink(
    string Action,
    string ModulePath,
    string Version,
    string Variant,
    string Side) {
  /// The package argument of the link (protocol/lip-uri.7.scd, "Opening a link").
  public string PackageArgument() =>
      ModulePath
      + (Variant.Length == 0 ? "" : "#" + Variant)
      + (Version.Length == 0 ? "" : "@" + Version);

  /// Writes the link in canonical form (protocol/lip-uri.7.scd, "Writing a link"). Throws
  /// LipException (ERR_PKG_INVALID_ARGUMENT) if that is invalid or changes the fields.
  public string Format() {
    try {
      return LipUri.Format(
          ModulePath,
          Version.Length == 0 ? null : Version,
          Variant,
          Side.Length == 0 ? null : Side);
    }
    catch (ArgumentException ex) {
      throw new LipException(ErrorCodes.PkgInvalidArgument, ex.Message, ex);
    }
  }
}
