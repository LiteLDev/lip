// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Ids (protocol/lip-sdk.3.scd, "ids").
//
// The files of protocol/sdk/csharp/ are the normative API of the C# SDK: every item of
// protocol/lip-sdk.3.scd is declared here, and no public item outside it is part of the API
// (protocol/lip-protocol.7.scd). What each operation does is defined by the pages of protocol/ named in
// the doc comments.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task is asynchronous). A class none of whose constructors is part of the API lists an internal
// one, so that it gets no default one.

namespace Lip.Sdk.Ids;

/// <summary>
/// Package ids, package specs, dependency kinds and levimc: links (protocol/lip-sdk.3.scd, "ids").
/// </summary>
public static class Ids {
  /// <summary>
  /// Whether id is a valid package id (protocol/lip-package.7.scd, "Package ids").
  /// </summary>
  public static bool IsValidId(string id) => throw null!;

  /// <summary>
  /// Whether variant is a valid variant name (protocol/lip-package.7.scd, "Terms", variant).
  /// </summary>
  public static bool IsValidVariant(string variant) => throw null!;

  /// <summary>
  /// The key that compares ids ASCII case-insensitively: id with A–Z replaced by a–z.
  /// </summary>
  public static string PackageKey(string id) => throw null!;

  /// <summary>
  /// The identity of a package of id in variant (protocol/lip-package.7.scd, "Resolution").
  /// </summary>
  public static string Identity(string id, string variant) => throw null!;

  /// <summary>
  /// The id without a leading levimc.internal/ (protocol/lip.1.scd, "Output").
  /// </summary>
  public static string DisplayId(string id) => throw null!;

  /// <summary>
  /// Parses a remote repository source &lt;id&gt;[#&lt;variant&gt;][@&lt;version&gt;]
  /// (protocol/lip-package.7.scd, "Sources"), expanding a short id; null when spec is not valid.
  /// </summary>
  public static PackageSpec? ParseSpec(string spec) => throw null!;

  /// <summary>
  /// Classifies a key of deps with its value (protocol/lip-sdk.3.scd, "Dependency kinds"). Throws
  /// LipException (ERR_PKG_INVALID_ARGUMENT) when the key or value is not valid.
  /// </summary>
  public static DependencyKey ClassifyDependency(string key, string value) => throw null!;

  /// <summary>
  /// Parses a levimc: link (protocol/lip-uri.7.scd, "Reading a link"). Throws LipException
  /// (ERR_PKG_INVALID_ARGUMENT) when the link is not valid.
  /// </summary>
  public static DeepLink ParseLink(string link) => throw null!;

  /// <summary>
  /// Writes a levimc: link in canonical form (protocol/lip-uri.7.scd, "Writing a link").
  /// Throws LipException (ERR_PKG_INVALID_ARGUMENT) if the canonical link is invalid or changes the supplied fields.
  /// </summary>
  public static string FormatLink(DeepLink link) => throw null!;

  /// <summary>
  /// Whether argument is a link of the scheme levimc (ASCII case-insensitively).
  /// </summary>
  public static bool IsLink(string argument) => throw null!;

  /// <summary>
  /// Extracts the link from an argument list (--uri &lt;link&gt;, --uri=&lt;link&gt;, or
  /// &lt;link&gt;; protocol/lip.1.scd, OPTIONS); null when none is present.
  /// </summary>
  public static string? LinkFromArgs(IReadOnlyList<string> arguments) => throw null!;
}

/// <summary>
/// A parsed remote repository package spec: id, variant ("" for the default variant) and
/// optional version (protocol/lip-sdk.3.scd, "ids").
/// </summary>
public sealed record PackageSpec(string Id, string Variant, string? Version);

/// <summary>
/// A classified key of deps (protocol/lip-sdk.3.scd, "Dependency kinds"): Kind is "fake", "ignored",
/// "virtual" or "normal".
/// </summary>
public sealed record DependencyKey(
    string Key,
    string Kind,
    bool Short,
    string Expanded,
    string? Id,
    string? Variant,
    string? BuildHint,
    string? Canonical);

/// <summary>
/// A parsed levimc: link (protocol/lip-uri.7.scd): Side is "server", "client" or "".
/// </summary>
public sealed record DeepLink(
    string Action,
    string ModulePath,
    string Version,
    string Variant,
    string Side) {
  /// <summary>
  /// The package argument of the link (protocol/lip-uri.7.scd, "Opening a link").
  /// </summary>
  public string PackageArgument() => throw null!;
}
