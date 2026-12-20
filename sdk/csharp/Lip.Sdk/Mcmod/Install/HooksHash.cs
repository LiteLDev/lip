using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Lip.Sdk.Mcmod.Install;

/// The hooks hash of a package (protocol/lip-workspace.7.scd, "Confirming hook commands"): the
/// SHA-256 of the RFC 8785 (JCS) text of its four members of hooks, each an array of strings.
internal static class HooksHash {
  /// The lowercase hexadecimal hooks hash of the hooks of an entry.
  public static string Of(Hooks hooks) {
    // JCS sorts the members by their names in UTF-16 code units.
    (string Name, IReadOnlyList<string> Commands)[] members = [
      ("post_install", hooks.PostInstall),
      ("post_uninstall", hooks.PostUninstall),
      ("pre_install", hooks.PreInstall),
      ("pre_uninstall", hooks.PreUninstall),
    ];
    StringBuilder text = new("{");
    for (int i = 0; i < members.Length; i++) {
      if (i > 0) {
        text.Append(',');
      }

      AppendString(text, members[i].Name);
      text.Append(":[");
      for (int j = 0; j < members[i].Commands.Count; j++) {
        if (j > 0) {
          text.Append(',');
        }

        AppendString(text, members[i].Commands[j]);
      }

      text.Append(']');
    }

    text.Append('}');
    return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
  }

  /// Whether the hooks have a hook command.
  public static bool HasCommands(Hooks hooks) =>
      hooks.PreInstall.Count + hooks.PostInstall.Count + hooks.PreUninstall.Count
          + hooks.PostUninstall.Count > 0;

  /// A JSON string as JCS writes it: only '"', '\' and the control characters are escaped, with
  /// the short escapes where JSON has them.
  private static void AppendString(StringBuilder text, string value) {
    text.Append('"');
    foreach (char c in value) {
      switch (c) {
        case '"': text.Append("\\\""); break;
        case '\\': text.Append("\\\\"); break;
        case '\b': text.Append("\\b"); break;
        case '\f': text.Append("\\f"); break;
        case '\n': text.Append("\\n"); break;
        case '\r': text.Append("\\r"); break;
        case '\t': text.Append("\\t"); break;
        default:
          if (c < 0x20) {
            text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
          } else {
            text.Append(c);
          }

          break;
      }
    }

    text.Append('"');
  }
}
