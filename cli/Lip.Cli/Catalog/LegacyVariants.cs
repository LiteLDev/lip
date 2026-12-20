using Lip.Cli.Internal;
using Lip.Sdk.Ids;

namespace Lip.Cli.Modules.Catalog;

/// The variant a launcher asks the package engine for (LegacyVariants.InstallVariant): Variant,
/// and whether to ask for the variant installed instead when the release has no variant
/// Variant (Fallback).
internal sealed record VariantRequest(string Variant, bool Fallback);

/// Legacy client variants (protocol/lip-catalog.7.scd, "Legacy client variants"). A release read
/// from a tooth.json (format 3 and older) keeps its server build in the variant "" and its
/// client build in "client", or in "client_&lt;y&gt;" next to "&lt;y&gt;"; a release read from
/// a lip.toml (format 4) has both builds in "" (or "&lt;y&gt;"). The catalogue folds them, and
/// the SDK reads them as the catalogue gives them. Installing such a release, a launcher asks
/// for its legacy client variant (InstallVariant); a launcher never shows one
/// (DisplayIdentity).
internal static class LegacyVariants {
  private const string _client = "client";

  /// The variant a legacy client variant stands for ("client" is "", "client_&lt;y&gt;" is
  /// "&lt;y&gt;", y one or more characters); null for any other name.
  public static string? Base(string name) =>
      name == _client ? ""
      : name.StartsWith(_client + "_", StringComparison.Ordinal) && name.Length > _client.Length + 1
          ? name[(_client.Length + 1)..]
      : null;

  /// The legacy client variant of a variant ("" is "client", "&lt;y&gt;" is
  /// "client_&lt;y&gt;").
  public static string Legacy(string variant) =>
      variant.Length == 0 ? _client : $"{_client}_{variant}";

  /// A variant name as a launcher shows it: a legacy client variant as its base, any other name
  /// as it is.
  public static string FoldName(string name) => Base(name) ?? name;

  /// Whether two variant names are the same variant once legacy client variants are folded,
  /// ASCII case ignored.
  public static bool Same(string a, string b) =>
      string.Equals(FoldName(a), FoldName(b), StringComparison.OrdinalIgnoreCase);

  /// An identity ("&lt;id&gt;[#&lt;variant&gt;]") as a launcher shows it: without a leading
  /// levimc.internal/, "&lt;id&gt;#client" as "&lt;id&gt;", "&lt;id&gt;#client_&lt;y&gt;" as
  /// "&lt;id&gt;#&lt;y&gt;". The identity itself is never rewritten, and the result is never a
  /// key to look a package up by.
  public static string DisplayIdentity(string identity) {
    string shown = Ids.DisplayId(identity);
    int hash = shown.IndexOf('#');
    if (hash < 0 || Base(shown[(hash + 1)..]) is not { } folded) {
      return shown;
    }

    return folded.Length == 0 ? shown[..hash] : $"{shown[..hash]}#{folded}";
  }

  /// A message as a launcher shows it: every levimc.internal/ left out.
  public static string DisplayText(string message) =>
      message.Replace("levimc.internal/", "", StringComparison.OrdinalIgnoreCase);

  /// The variant a launcher asks for when it installs variant of the version version of the
  /// file detail (protocol/lip-catalog.7.scd, "Legacy client variants"): for a version that is not
  /// of format 4, its legacy client variant, falling back to variant when the release has no
  /// such variant; unless the version has a variant of that name, or variant is itself a legacy
  /// client variant. A version that detail does not have (or no detail) is asked for as named,
  /// and so is one of format 4.
  public static VariantRequest InstallVariant(CatalogDetail? detail, string version, string variant) {
    ArgumentNullException.ThrowIfNull(variant);
    string want = VersionOrder.NormalizeSemverInput(version);
    if (Base(variant) is not null || detail is null || want.Length == 0) {
      return new VariantRequest(variant, false);
    }

    string legacy = Legacy(variant);
    foreach (CatalogVersion v in detail.Versions) {
      if (!string.Equals(
          VersionOrder.NormalizeSemverInput(v.Version), want, StringComparison.OrdinalIgnoreCase)) {
        continue;
      }

      // A client variant that the catalogue did not fold is a variant of its own.
      return v.Format == 4 || v.VariantNames.Contains(legacy, StringComparer.Ordinal)
          ? new VariantRequest(variant, false)
          : new VariantRequest(legacy, true);
    }

    return new VariantRequest(variant, false);
  }
}
