using System.Text.Json;
using Semver;

namespace Lip.Sdk.Mcmod;

/// A package with its selected entry (prot/lip-package.7.scd, "Resolution"): what a candidate
/// installs. Variant is the variant the source it was resolved for names.
internal record Package(string Id, string Variant, SemVersion Version, PackageEntry Entry) {
  /// The package file of the package (for a package read from a tooth.json, the one
  /// prot/lip-compatibility.7.scd, "tooth.json" derives from it for the environment), which the
  /// state file records.
  public required JsonElement Manifest { get; init; }

  /// The identity (prot/lip-package.7.scd, "Resolution"): the package id, followed by '#' and the
  /// variant when that is not "". Compared ignoring ASCII case.
  public string Identity => GetIdentity(Id, Variant);

  public static string GetIdentity(string id, string variant) =>
      variant == "" ? id : $"{id}#{variant}";
}
