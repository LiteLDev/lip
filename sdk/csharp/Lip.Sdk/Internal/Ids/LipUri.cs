using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Lip.Sdk.Internal.Mcmod;
using Semver;

namespace Lip.Sdk.Internal.Ids;

/// A levimc: link (protocol/lip-uri.7.scd): a link, such as one of a web page, that asks the
/// interface to install a remote repository. Parsing one installs nothing: it only says which
/// package the link names, which the user is then asked to confirm.
internal sealed partial record LipUri {
  /// The scheme of the links, without the ':'.
  public const string Scheme = "levimc";

  /// The only action: install a package.
  public const string InstallAction = "install";

  /// The longest link that is read; a longer one is invalid.
  public const int MaxLength = 2048;

  private static readonly UTF8Encoding _strictUtf8 = new(false, true);

  /// The side of a link of the server, which lip installs itself.
  public const string ServerSide = "server";

  /// The side of a link of the client, which lip hands to LeviLauncher.
  public const string ClientSide = "client";

  private LipUri(string action, string modulePath, string? version, string variant, string? side) {
    Action = action;
    ModulePath = modulePath;
    Version = version;
    Variant = variant;
    Side = side;
  }

  /// The action, in lowercase: "install".
  public string Action { get; }

  /// The module path of the remote repository, decoded, its case as the link writes it.
  public string ModulePath { get; }

  /// The SemVer version to install, or null for the latest one.
  public string? Version { get; }

  /// The variant, or "" for the default variant.
  public string Variant { get; }

  /// The side that the link names, "server" or "client", or null when it names none, which is
  /// the side of the program that reads it: for lip, the server.
  public string? Side { get; }

  /// Whether the link is for the client, which lip does not install (protocol/lip-uri.7.scd,
  /// "Opening a link of the client").
  public bool IsForClient => Side == ClientSide;

  /// The package argument that lip install is given for the link (protocol/lip.1.scd, "Package
  /// arguments"): the module path, "#" and the variant unless it is the default, and "@" and
  /// the version when the link names one.
  public string PackageArgument =>
      ModulePath + (Variant == "" ? "" : "#" + Variant) + (Version is null ? "" : "@" + Version);

  /// The canonical form of the link (protocol/lip-uri.7.scd, "Writing a link"), which reads back as
  /// this link.
  public override string ToString() => Format(ModulePath, Version, Variant, Side);

  /// The canonical form of the link that names a module path, a version (null for none), a
  /// variant ("" for the default variant) and a side (null for none) (protocol/lip-uri.7.scd,
  /// "Writing a link"): "levimc://install/", the module path as it is, then the parameters
  /// variant, version and side that it names, in this order, their values percent-encoded.
  /// Reading a link does not depend on the order of its parameters.
  /// Throws ArgumentException when the result is not a valid link that reads back as them.
  public static string Format(
      string modulePath, string? version = null, string variant = "", string? side = null) {
    List<string> parameters = [];
    if (variant != "") {
      parameters.Add("variant=" + Encode(variant));
    }

    if (version is not null) {
      parameters.Add("version=" + Encode(version));
    }

    if (side is not null) {
      parameters.Add("side=" + Encode(side));
    }

    string link = $"{Scheme}://{InstallAction}/{modulePath}"
        + (parameters.Count == 0 ? "" : "?" + string.Join('&', parameters));
    if (!TryParse(link, out LipUri? read, out string? error)) {
      throw new ArgumentException($"The link '{link}' is not valid: {error}.");
    }

    if (read.ModulePath != modulePath || read.Version != version || read.Variant != variant
        || read.Side != side) {
      throw new ArgumentException(
          $"The link '{link}' does not name the module path '{modulePath}' as it is.",
          nameof(modulePath));
    }

    return link;
  }

  /// The option that names a link on the command line: --uri &lt;link&gt;.
  public const string UriFlag = "--uri";

  /// Whether an argument is meant as a levimc: link, valid or not: it starts with the scheme
  /// and ':', ASCII case ignored, as it is given.
  public static bool IsDeepLink(string argument) =>
      argument.Length > Scheme.Length
      && argument.StartsWith(Scheme + ":", StringComparison.OrdinalIgnoreCase);

  /// Whether an argument is --uri or --uri=&lt;link&gt;, the option name compared ASCII
  /// case-insensitively.
  public static bool IsUriFlag(string argument) =>
      argument.Equals(UriFlag, StringComparison.OrdinalIgnoreCase)
      || (argument.Length > UriFlag.Length
          && argument.StartsWith(UriFlag + "=", StringComparison.OrdinalIgnoreCase));

  /// The link of a command line, or null when it has none: the argument after --uri ("" when
  /// none follows), the value of --uri=&lt;link&gt;, or else the first argument that is a
  /// levimc: link. The link is returned as it is given, so that Parse rejects one with white
  /// space around it (protocol/lip-uri.7.scd, "Reading a link").
  public static string? FromArgs(IReadOnlyList<string> args) {
    ArgumentNullException.ThrowIfNull(args);
    for (int i = 0; i < args.Count; i++) {
      if (args[i].Equals(UriFlag, StringComparison.OrdinalIgnoreCase)) {
        return i + 1 < args.Count ? args[i + 1] : "";
      }

      if (IsUriFlag(args[i])) {
        return args[i][(UriFlag.Length + 1)..];
      }
    }

    return args.FirstOrDefault(IsDeepLink);
  }

  public static LipUri Parse(string s) =>
      TryParse(s, out LipUri? uri, out string? error)
          ? uri
          : throw new FormatException($"The link '{s}' is not valid: {error}.");

  /// Parses a link; false with why, in English, when it is not a valid levimc: link.
  public static bool TryParse(
      string s,
      [NotNullWhen(true)] out LipUri? result,
      [NotNullWhen(false)] out string? error) {
    result = null;
    if (s.Length > MaxLength) {
      error = $"it is longer than {MaxLength} characters";
      return false;
    }

    if (!UriTextRegex().IsMatch(s)) {
      error = "it has characters that a URI does not allow (they must be percent-encoded)";
      return false;
    }

    string prefix = Scheme + "://";
    if (!s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) {
      error = $"it does not start with '{prefix}'";
      return false;
    }

    // The fragment is not read.
    string rest = s[prefix.Length..];
    int hash = rest.IndexOf('#');
    if (hash >= 0) {
      rest = rest[..hash];
    }

    string query = "";
    int question = rest.IndexOf('?');
    if (question >= 0) {
      query = rest[(question + 1)..];
      rest = rest[..question];
    }

    int slash = rest.IndexOf('/');
    string authority = slash < 0 ? rest : rest[..slash];
    string path = slash < 0 ? "" : rest[(slash + 1)..];
    string action = authority.ToLowerInvariant();
    if (action != InstallAction) {
      error = authority == ""
          ? $"it names no action, such as {Scheme}://install/github.com/owner/repo"
          : $"'{authority}' is not an action of lip; the only one is '{InstallAction}'";
      return false;
    }

    // One '/' at the end is allowed, as a browser may add one.
    if (path.EndsWith('/')) {
      path = path[..^1];
    }

    if (path == "") {
      error = $"it names no package, as in {Scheme}://install/github.com/owner/repo";
      return false;
    }

    if (Decode(path) is not string modulePath) {
      error = "its path is not percent-encoded UTF-8";
      return false;
    }

    if (Golang.Module.CheckPath(modulePath) is Exception ex) {
      string reason = ex.InnerException?.Message ?? ex.Message;
      error = $"'{modulePath}' is not the path of a remote repository: {reason}; a remote"
          + " repository is written like github.com/owner/repo";
      return false;
    }

    string? version = null;
    string variant = "";
    string? side = null;
    bool versionSeen = false;
    bool variantSeen = false;
    bool sideSeen = false;
    foreach (string parameter in query.Split('&')) {
      if (parameter == "") {
        continue;
      }

      int equals = parameter.IndexOf('=');
      string? name = Decode(equals < 0 ? parameter : parameter[..equals]);
      string? value = Decode(equals < 0 ? "" : parameter[(equals + 1)..]);
      if (name is null || value is null) {
        error = "its query is not percent-encoded UTF-8";
        return false;
      }

      switch (name) {
        case "version":
          if (versionSeen) {
            error = "it gives the version more than once";
            return false;
          }

          versionSeen = true;
          if (value == "") {
            break;
          }

          if (!SemVersion.TryParse(value, SemVersionStyles.Strict, out _)) {
            error = value.Length > 1 && value[0] is 'v' or 'V'
                && SemVersion.TryParse(value[1..], SemVersionStyles.Strict, out _)
                    ? $"write the version without the leading 'v', as '{value[1..]}'"
                    : $"the version '{value}' is not a SemVer version such as 1.2.3; a link"
                        + " names no branch, tag or commit";
            return false;
          }

          version = value;
          break;
        case "variant":
          if (variantSeen) {
            error = "it gives the variant more than once";
            return false;
          }

          variantSeen = true;
          if (value != "" && !Ref.IsValidVariant(value)) {
            error = $"the variant '{value}' is not valid; {Ref.VariantRule}";
            return false;
          }

          variant = value;
          break;
        case "side":
          if (sideSeen) {
            error = "it gives the side more than once";
            return false;
          }

          sideSeen = true;
          if (value is not (ServerSide or ClientSide)) {
            error = $"the side '{value}' is neither '{ServerSide}' nor '{ClientSide}'";
            return false;
          }

          side = value;
          break;
      }
    }

    result = new LipUri(action, modulePath, version, variant, side);
    error = null;
    return true;
  }

  /// Decodes the percent-encoded octets of a URI component as UTF-8, or null when they are no
  /// valid UTF-8. '+' is itself, not a space: a version may have one.
  private static string? Decode(string component) {
    List<byte> bytes = [];
    for (int i = 0; i < component.Length; i++) {
      if (component[i] == '%') {
        bytes.Add(byte.Parse(
            component.AsSpan(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        i += 2;
      } else {
        bytes.Add((byte)component[i]);
      }
    }

    try {
      return _strictUtf8.GetString([.. bytes]);
    }
    catch (DecoderFallbackException) {
      return null;
    }
  }

  /// Percent-encodes every octet of the UTF-8 encoding of a value of a parameter other than an
  /// unreserved character of RFC 3986 (an ASCII letter, a digit, '-', '.', '_' or '~'), with
  /// uppercase hexadecimal digits.
  private static string Encode(string value) {
    StringBuilder builder = new();
    foreach (byte octet in Encoding.UTF8.GetBytes(value)) {
      char c = (char)octet;
      if (char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~') {
        builder.Append(c);
      } else {
        builder.Append('%').Append(octet.ToString("X2", CultureInfo.InvariantCulture));
      }
    }

    return builder.ToString();
  }

  /// The characters of a URI (RFC 3986), with every '%' starting a percent-encoded octet.
  [GeneratedRegex(@"^(?:[A-Za-z0-9\-._~:/?#\[\]@!$&'()*+,;=]|%[0-9A-Fa-f]{2})*\z")]
  private static partial Regex UriTextRegex();
}
