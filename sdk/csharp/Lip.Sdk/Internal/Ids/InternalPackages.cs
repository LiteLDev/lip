using System.Text;
using Lip.Sdk.Internal.Mcmod;

namespace Lip.Sdk.Internal.Ids;

/// The internal packages (protocol/lip-package.7.scd, "Internal packages"): the package ids below
/// levimc.internal, which lip and the launchers define themselves and which come from no
/// repository; among them the content packages, levimc.internal/&lt;type&gt;/&lt;key&gt;.
internal static class InternalPackages {
  /// The first element of the id of every internal package.
  public const string Domain = "levimc.internal";

  /// What the ids of internal packages start with, and what is left out where one is shown.
  public const string Prefix = Domain + "/";

  /// The types of content packages, the second element of their ids, each the type of their
  /// asset.
  private static readonly AssetType[] _contentTypes =
      [AssetType.Mcmod, AssetType.Mcpack, AssetType.Mcaddon, AssetType.Mcworld];

  /// Windows reserves these names, which no element of a package id may be.
  private static readonly string[] _reservedNames = [
    "con", "prn", "aux", "nul",
    "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
    "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9",
  ];

  /// Whether a package id (or an identity, or a location) is that of an internal package.
  public static bool IsInternal(string id) =>
      id.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

  /// The type of the content package of an id (or an identity, or a location), or null when it
  /// is no content package: levimc.internal/&lt;type&gt;/&lt;key&gt;.
  public static AssetType? ContentType(string id) {
    if (!IsInternal(id)) {
      return null;
    }

    string[] elements = id.Split('#')[0].Split('/');
    if (elements.Length != 3 || elements[2].Length == 0) {
      return null;
    }

    foreach (AssetType type in _contentTypes) {
      if (elements[1].Equals(type.ToToml(), StringComparison.OrdinalIgnoreCase)) {
        return type;
      }
    }

    return null;
  }

  /// Whether a package id (or an identity, or a location) is that of a content package.
  public static bool IsContent(string id) => ContentType(id) is not null;

  /// Whether a source is a remote repository of a content package, which no archive and no
  /// network has: only what is installed.
  public static bool IsContent(Ref source) =>
      source.Kind == RefKind.Spec && IsContent(source.Target);

  /// The id of the content package of a type and a key.
  public static string ContentId(AssetType type, string key) => $"{Prefix}{type.ToToml()}/{key}";

  /// A package id, an identity, or text that starts with one (such as "&lt;identity&gt;@&lt;
  /// version&gt;"), as it is shown: without a leading levimc.internal/ (protocol/lip.1.scd,
  /// "Output").
  public static string Display(string text) =>
      IsInternal(text) && text.Length > Prefix.Length ? text[Prefix.Length..] : text;

  /// The slug of a string (protocol/lip-package.7.scd, "Content packages"): lowercase a-z and 0-9,
  /// each run of other characters one '-', without leading and trailing '-'; "content" when that
  /// is empty; followed by '-' when it would not be an element of a valid package id.
  public static string Slug(string text) {
    StringBuilder slug = new();
    foreach (char c in text) {
      char lower = char.IsAsciiLetterUpper(c) ? (char)(c | 0x20) : c;
      if (lower is (>= 'a' and <= 'z') or (>= '0' and <= '9')) {
        slug.Append(lower);
      } else if (slug.Length > 0 && slug[^1] != '-') {
        slug.Append('-');
      }
    }

    string result = slug.ToString().Trim('-');
    if (result.Length == 0) {
      return "content";
    }

    bool majorVersion = result.Length > 1 && result[0] == 'v' && result[1..].All(char.IsAsciiDigit);
    return majorVersion || _reservedNames.Contains(result) ? result + "-" : result;
  }
}
