using Lip.Sdk.Mcmod;

namespace Lip.Sdk.Ids;

/// Package ids, package specs, dependency kinds and levimc: links (protocol/lip-sdk.3.scd, "ids").
public static class Ids {
  /// Whether id is a valid package id (protocol/lip-package.7.scd, "Package ids").
  public static bool IsValidId(string id) =>
      id is not null && PackageIds.IsValid(id);

  /// Whether variant is a valid variant name (protocol/lip-package.7.scd, "Terms", variant).
  public static bool IsValidVariant(string variant) =>
      variant is not null && (variant.Length == 0 || Ref.IsValidVariant(variant));

  /// The key that compares ids ASCII case-insensitively: id with A–Z replaced by a–z.
  public static string PackageKey(string id) {
    ArgumentNullException.ThrowIfNull(id);
    return PackageNames.Fold(id);
  }

  /// The identity of a package of id in variant (protocol/lip-package.7.scd, "Resolution").
  public static string Identity(string id, string variant) {
    ArgumentNullException.ThrowIfNull(id);
    ArgumentNullException.ThrowIfNull(variant);
    return PackageIds.Identity(id, variant);
  }

  /// The id without a leading levimc.internal/ (protocol/lip.1.scd, "Output").
  public static string DisplayId(string id) {
    ArgumentNullException.ThrowIfNull(id);
    return InternalPackages.Display(id);
  }

  /// Parses a remote repository source &lt;id&gt;[#&lt;variant&gt;][@&lt;version&gt;]
  /// (protocol/lip-package.7.scd, "Sources"), expanding a short id; null when spec is not valid.
  public static PackageSpec? ParseSpec(string spec) {
    if (string.IsNullOrEmpty(spec)) {
      return null;
    }

    if (spec.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
        || spec.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
        || spec.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
        || spec.Contains("://", StringComparison.Ordinal)) {
      return null;
    }

    string expanded = DependencyKinds.ExpandShort(spec);
    if (!Ref.TryParse(expanded, allowFile: false, out Ref? reference, out _)
        || reference.Kind != RefKind.Spec) {
      return null;
    }

    return new PackageSpec(reference.Target, reference.Variant, reference.GitRef?.ToString());
  }

  /// Classifies a key of deps with its value (protocol/lip-sdk.3.scd, "Dependency kinds"). Throws
  /// LipException (ERR_PKG_INVALID_ARGUMENT) when the key or value is not valid.
  public static DependencyKey ClassifyDependency(string key, string value) {
    if (key is null || value is null || key.Length == 0) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          "A dependency key and value must be non-null and the key must not be empty.");
    }

    if (DependencyKinds.IsFake(key)) {
      if (DependencyKinds.IsDefinedFake(key)) {
        if (value != DependencyKinds.FakeRange) {
          throw new LipException(
              ErrorCodes.PkgInvalidArgument,
              $"The value of '{key}' must be \"{DependencyKinds.FakeRange}\", not '{value}'.");
        }

        return new DependencyKey(key, "fake", false, key, null, null, null, null);
      }

      return new DependencyKey(key, "ignored", false, key, null, null, null, null);
    }

    if (key.EndsWith('#')) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          $"'{key}' has a '#' with no variant after it: the default variant is written without '#'.");
    }

    bool isShort = DependencyKinds.IsShort(key);
    string expanded = isShort ? DependencyKinds.ShortPrefix + key : key;
    int hash = expanded.IndexOf('#');
    string rawId = hash < 0 ? expanded : expanded[..hash];
    string variant = hash < 0 ? "" : expanded[(hash + 1)..];
    if (hash >= 0 && !Ref.IsValidVariant(variant)) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          $"'{key}' has an invalid variant '{variant}': {Ref.VariantRule}.");
    }

    if (PackageNames.AreEqual(rawId, DependencyKinds.Minecraft)
        || PackageNames.AreEqual(rawId, DependencyKinds.Bds)) {
      if (!DependencyKinds.GameBuilds.Contains(variant)) {
        throw new LipException(
            ErrorCodes.PkgInvalidArgument,
            $"'{key}' names the game with the variant '{variant}': it must be none, 'windows' or 'linux'.");
      }

      return new DependencyKey(
          key,
          "virtual",
          isShort,
          expanded,
          DependencyKinds.Minecraft,
          null,
          variant,
          DependencyKinds.GameKey(variant));
    }

    if (!PackageIds.IsValid(rawId)) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          $"'{key}' is not a valid package id.");
    }

    return new DependencyKey(key, "normal", isShort, expanded, rawId, variant, null, null);
  }

  /// Parses a levimc: link (protocol/lip-uri.7.scd, "Reading a link"). Throws LipException
  /// (ERR_PKG_INVALID_ARGUMENT) when the link is not valid.
  public static DeepLink ParseLink(string link) {
    if (link is null) {
      throw new LipException(ErrorCodes.PkgInvalidArgument, "The link is null.");
    }

    if (!LipUri.TryParse(link, out LipUri? parsed, out string? error)) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          $"The link '{link}' is not valid: {error}.");
    }

    return new DeepLink(
        parsed.Action,
        parsed.ModulePath,
        parsed.Version ?? "",
        parsed.Variant,
        parsed.Side ?? "");
  }

  /// Writes a levimc: link in canonical form (protocol/lip-uri.7.scd, "Writing a link").
  public static string FormatLink(DeepLink link) {
    ArgumentNullException.ThrowIfNull(link);
    try {
      return LipUri.Format(
          link.ModulePath,
          link.Version.Length == 0 ? null : link.Version,
          link.Variant,
          link.Side.Length == 0 ? null : link.Side);
    }
    catch (ArgumentException ex) {
      throw new LipException(ErrorCodes.PkgInvalidArgument, ex.Message, ex);
    }
  }

  /// Whether argument is a link of the scheme levimc (ASCII case-insensitively).
  public static bool IsLink(string argument) =>
      argument is not null && LipUri.IsDeepLink(argument);

  /// Extracts the link from an argument list (--uri &lt;link&gt;, --uri=&lt;link&gt;, or
  /// &lt;link&gt;; protocol/lip.1.scd, OPTIONS); null when none is present.
  public static string? LinkFromArgs(IReadOnlyList<string> arguments) =>
      LipUri.FromArgs(arguments);
}

/// A parsed remote repository package spec: id, variant ("" for the default variant) and
/// optional version (protocol/lip-sdk.3.scd, "ids").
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
}
