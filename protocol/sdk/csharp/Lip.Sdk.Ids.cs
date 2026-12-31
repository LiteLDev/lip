// The declarations of the lip SDK for C#. What they do is defined by protocol/lip-sdk.3.scd.

namespace Lip.Sdk.Ids;

/// <summary>Package ids, package specs, dependency kinds and levimc: links.</summary>
public static class Ids {
  /// <summary>Whether id is a valid package id.</summary>
  public static bool IsValidId(string id) => throw null!;

  /// <summary>Whether variant is a valid variant name.</summary>
  public static bool IsValidVariant(string variant) => throw null!;

  /// <summary>
  /// The key that compares ids ASCII case-insensitively: id with A–Z replaced by a–z.
  /// </summary>
  public static string PackageKey(string id) => throw null!;

  /// <summary>The identity of a package of id in variant.</summary>
  public static string Identity(string id, string variant) => throw null!;

  /// <summary>The id without a leading levimc.internal/.</summary>
  public static string DisplayId(string id) => throw null!;

  /// <summary>
  /// Parses a remote repository source &lt;id&gt;[#&lt;variant&gt;][@&lt;version&gt;], expanding a
  /// short id; null when spec is not valid.
  /// </summary>
  public static PackageSpec? ParseSpec(string spec) => throw null!;

  /// <summary>
  /// Classifies a key of deps with its value. Throws LipException (ERR_PKG_INVALID_ARGUMENT) when
  /// the key or value is not valid.
  /// </summary>
  public static DependencyKey ClassifyDependency(string key, string value) => throw null!;

  /// <summary>
  /// Parses a levimc: link. Throws LipException (ERR_PKG_INVALID_ARGUMENT) when the link is not
  /// valid.
  /// </summary>
  public static DeepLink ParseLink(string link) => throw null!;

  /// <summary>
  /// Writes a levimc: link in canonical form. Throws LipException (ERR_PKG_INVALID_ARGUMENT) if the
  /// canonical link is invalid or changes the supplied fields.
  /// </summary>
  public static string FormatLink(DeepLink link) => throw null!;

  /// <summary>Whether argument is a link of the scheme levimc (ASCII case-insensitively).</summary>
  public static bool IsLink(string argument) => throw null!;

  /// <summary>
  /// Extracts the link from an argument list (--uri &lt;link&gt;, --uri=&lt;link&gt;, or
  /// &lt;link&gt;); null when none is present.
  /// </summary>
  public static string? LinkFromArgs(IReadOnlyList<string> arguments) => throw null!;
}

/// <summary>
/// A parsed remote repository package spec: id, variant ("" for the default variant) and optional
/// version.
/// </summary>
public sealed record PackageSpec(string Id, string Variant, string? Version);

/// <summary>A classified key of deps: Kind is "fake", "ignored", "virtual" or "normal".</summary>
public sealed record DependencyKey(
    string Key,
    string Kind,
    bool Short,
    string Expanded,
    string? Id,
    string? Variant,
    string? BuildHint,
    string? Canonical);

/// <summary>A parsed levimc: link: Side is "server", "client" or "".</summary>
public sealed record DeepLink(
    string Action,
    string ModulePath,
    string Version,
    string Variant,
    string Side) {
  /// <summary>The package argument of the link.</summary>
  public string PackageArgument() => throw null!;
}
