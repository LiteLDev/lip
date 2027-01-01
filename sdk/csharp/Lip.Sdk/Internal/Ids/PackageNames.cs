using System.Text.RegularExpressions;

namespace Lip.Sdk.Internal.Ids;

/// Comparing package ids, identities and mod names (protocol/lip-package.7.scd, "Terms").
internal static partial class PackageNames {
  public static bool AreEqual(string a, string b) => Fold(a) == Fold(b);

  /// Lowercases ASCII letters only: package ids, identities and mod names are compared ASCII
  /// case-insensitively (protocol/lip-package.7.scd, "Terms").
  public static string Fold(string name) => string.Create(name.Length, name, (span, s) => {
    for (int i = 0; i < s.Length; i++) {
      span[i] = char.IsAsciiLetterUpper(s[i]) ? (char)(s[i] | 0x20) : s[i];
    }
  });

  /// Whether a name is a mod name: ^[A-Za-z0-9][A-Za-z0-9._-]*$ (protocol/lip-package.7.scd,
  /// "Resolution").
  public static bool IsValid(string name) => ValidName().IsMatch(name);

  [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]*\z")]
  private static partial Regex ValidName();
}
