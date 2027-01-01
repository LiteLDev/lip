using System.Text.RegularExpressions;
using Lip.Sdk.Internal.Ids;

namespace Lip.Sdk.Internal.Entities;

internal partial record PackageId {
  public PackageId(string path, string variant) {
    Path = Golang.Module.CheckPath(path) is Exception error
        ? throw new FormatException(
            $"'{path}' is not a valid package path: it must be a Go module path, e.g. "
            + "github.com/owner/repo.", error)
        : path;
    Variant = IsValidVariant(variant)
        ? variant
        : throw new FormatException(VariantError(variant));
  }

  private PackageId(string fakeKey) {
    Path = fakeKey;
    Variant = string.Empty;
  }

  public string Path { get; init; }

  public string Variant { get; init; }

  /// Whether this is a defined fake dependency marker ("@modpack" or "@library").
  public bool IsFake => DependencyKinds.IsDefinedFake(Path);

  /// Creates a PackageId representing a defined fake dependency ("@modpack" or "@library").
  public static PackageId Fake(string key) =>
      DependencyKinds.IsDefinedFake(key)
          ? new PackageId(key)
          : throw new FormatException($"'{key}' is not a defined fake dependency.");

  public override string ToString() => $"{Path}{(Variant != string.Empty ? "#" : string.Empty)}{Variant}";

  public static bool IsValidVariant(string variant) => VariantRegex().IsMatch(variant);

  /// Why a string is not a variant label, in words for the user.
  public static string VariantError(string variant) =>
      $"'{variant}' is not a valid variant label: it must be empty, or one or two words of "
      + "lowercase letters, digits and '_' separated by '/', e.g. client.";

  public static PackageId Parse(string s) {
    Match match = SelfRegex().Match(s);
    if (!match.Success) {
      throw new FormatException(
          $"'{s}' is not a valid package identity: it must be a package path, optionally "
          + "followed by '#' and a variant label, e.g. github.com/owner/repo#client.");
    }

    string path = match.Groups["path"].Value;
    string variant = match.Groups["label"].Value;

    return new PackageId(path, variant);
  }

  [GeneratedRegex(@"^(?<path>[^#]+)(?:#(?<label>[^#]*))?$")]
  private static partial Regex SelfRegex();

  [GeneratedRegex(@"^([a-z0-9_]+(/[a-z0-9_]+)?)?$")]
  private static partial Regex VariantRegex();
}
