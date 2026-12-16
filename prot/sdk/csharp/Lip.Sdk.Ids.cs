// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Ids.
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: the public types and
// members that carry out what the clients of the SDK need (the lip command-line program, and the
// capabilities that the launchers LeviLauncher and LeviLauncher-Android need of all SDKs of lip),
// with every public type that their signatures reach. A public type or member of Lip.Sdk that
// these files do not declare is not part of the API (prot/lip-protocol.7.scd). What the SDK does
// is defined by the other pages of prot/; the doc comments name them.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task or ValueTask is asynchronous). Of the attributes, only those that change how the API is
// called (nullability, [Flags], [Obsolete]) are kept. A type lists its public properties and
// fields, but of its methods and constructors only those that are part of the API; a class
// none of whose constructors is part of the API lists an internal one, so that it gets no
// default one.

using Lip.Sdk.Mcmod;
using System.Diagnostics.CodeAnalysis;

namespace Lip.Sdk.Ids;

/// <summary>
/// The kind of a key of "deps" (prot/lip-package.7.scd, "Dependency kinds").
/// </summary>
public enum DependencyKind {
  /// <summary>
  /// A package of a repository or of a URL, which is resolved.
  /// </summary>
  Normal,
  /// <summary>
  /// A key without '/' that stands for github.com/LiteLDev/&lt;key&gt; and is a normal
  /// dependency there.
  /// </summary>
  Short,
  /// <summary>
  /// The game: github.com/LiteLDev/minecraft[#&lt;build&gt;], or its legacy alias
  /// github.com/LiteLDev/bds[#&lt;build&gt;]. Never resolved from a repository; the host satisfies
  /// it.
  /// </summary>
  Virtual,
  /// <summary>
  /// "@modpack" or "@library", compared case-sensitively: a marker, never resolved.
  /// </summary>
  Fake,
  /// <summary>
  /// Any other key that starts with '@', whatever its value: never resolved, and ignored.
  /// </summary>
  Ignored
}

/// <summary>
/// A key of "deps" as DependencyKinds.Classify reads it. Id is the package id it names after
/// a short key is expanded (github.com/LiteLDev/minecraft for both virtual keys; the key
/// itself for a fake one), and Variant the variant after '#' ("" for none). For a virtual key
/// the variant is the build of the game, the same for github.com/LiteLDev/bds#&lt;v&gt; as for
/// github.com/LiteLDev/minecraft#&lt;v&gt;, and BuildHint is that build; "" for any other key.
/// </summary>
public sealed record DependencyKey(
    string Key,
    DependencyKind Kind,
    string Id,
    string Variant,
    string BuildHint = "") {
  /// <summary>
  /// Whether the key names the game: a virtual dependency.
  /// </summary>
  public bool IsGame => throw null!;

  /// <summary>
  /// Whether the key is github.com/LiteLDev/bds, the legacy alias of the game.
  /// </summary>
  public bool IsLegacyAlias { get; init; }

  /// <summary>
  /// Whether the key is ignored (DependencyKind.Ignored): one that starts with '@' and is
  /// neither "@modpack" nor "@library".
  /// </summary>
  public bool IsIgnored => throw null!;

  /// <summary>
  /// Whether the key is short: it does not start with '@' and has no '/' before its '#'.
  /// </summary>
  public bool IsShortKey { get; init; }

  /// <summary>
  /// The key after a short key is expanded (github.com/LiteLDev/ followed by it, its variant
  /// kept); the key itself otherwise.
  /// </summary>
  public string Expanded { get; init; }

  /// <summary>
  /// The key that a writer writes for a virtual key: github.com/LiteLDev/minecraft, with
  /// #&lt;build&gt; when it names a build (DependencyKinds.GameKey); null for any other key.
  /// </summary>
  public string? Canonical => throw null!;
}

/// <summary>
/// The kinds of dependencies (prot/lip-package.7.scd, "Dependency kinds"). A key of "deps" is
/// classified in this order: fake ("@modpack", "@library") or ignored (any other key that
/// starts with '@'), short (no '/'; expanded and classified again), virtual
/// (github.com/LiteLDev/minecraft[#&lt;build&gt;], or github.com/LiteLDev/bds[#&lt;build&gt;] read
/// as it), normal. The repositories LiteLDev/minecraft and LiteLDev/bds are never read.
/// </summary>
public static class DependencyKinds {
  /// <summary>
  /// What a short key is expanded with.
  /// </summary>
  public const string ShortPrefix = "github.com/LiteLDev/";

  /// <summary>
  /// The canonical virtual dependency: the game of the workspace's side.
  /// </summary>
  public const string Minecraft = "github.com/LiteLDev/minecraft";

  /// <summary>
  /// The legacy alias of Minecraft, read as it with the same variants.
  /// </summary>
  public const string Bds = "github.com/LiteLDev/bds";

  /// <summary>
  /// The fake dependency that marks the entry of a modpack.
  /// </summary>
  public const string Modpack = "@modpack";

  /// <summary>
  /// The fake dependency that marks a prerequisite library. A marker only: resolution does not
  /// read it.
  /// </summary>
  public const string Library = "@library";

  /// <summary>
  /// The only value of a defined fake dependency ("@modpack", "@library").
  /// </summary>
  public const string FakeRange = "*";

  /// <summary>
  /// The only value of Modpack (FakeRange).
  /// </summary>
  public const string ModpackRange = "*";

  /// <summary>
  /// The variants of a virtual key, each a build of the game: "" (the build of the workspace's
  /// platform), "windows" and "linux". The client takes only "".
  /// </summary>
  public static IReadOnlyList<string> GameBuilds { get; }

  /// <summary>
  /// The packages whose every entry is read as if its "deps" had "@library" = "*", whether
  /// their package files have it or not (prot/lip-package.7.scd, "Dependency kinds"). Transitional:
  /// the rule goes once their package files have "@library".
  /// </summary>
  public static IReadOnlyList<string> ImplicitLibraries { get; }

  /// <summary>
  /// Whether an entry of the package id, whose "deps" has the keys, has the fake dependency
  /// "@library": as written, or by the transitional rule of ImplicitLibraries, the id compared
  /// as package ids are. A mark only: nothing is resolved, installed or ordered by it.
  /// </summary>
  public static bool HasLibrary(string id, IEnumerable<string> keys) => throw null!;

  /// <summary>
  /// The kind of a key of "deps" and what it names.
  /// </summary>
  public static DependencyKey Classify(string key) => throw null!;

  /// <summary>
  /// The key writers write for the game with a build ("", "windows" or "linux"):
  /// github.com/LiteLDev/minecraft, or github.com/LiteLDev/minecraft#&lt;build&gt;.
  /// </summary>
  public static string GameKey(string build) => throw null!;

  /// <summary>
  /// A key without '/' before its '#' and '@' is github.com/LiteLDev/ followed by it; any other
  /// key as it is.
  /// </summary>
  public static string ExpandShort(string key) => throw null!;

  /// <summary>
  /// Whether a key is short: no '/' before its '#' and '@'.
  /// </summary>
  public static bool IsShort(string key) => throw null!;

  /// <summary>
  /// Whether a key of "deps" is a fake dependency: it starts with "@".
  /// </summary>
  public static bool IsFake(string key) => throw null!;

  /// <summary>
  /// Whether a key of "deps" is a defined fake dependency: "@modpack" or "@library".
  /// </summary>
  public static bool IsDefinedFake(string key) => throw null!;

  /// <summary>
  /// Whether a key of "deps" is a fake dependency that is ignored, whatever its value: one that
  /// starts with '@' and is neither "@modpack" nor "@library".
  /// </summary>
  public static bool IsIgnored(string key) => throw null!;

  /// <summary>
  /// Whether a key of "deps" (or a package id, or an identity) names the game, by either name.
  /// </summary>
  public static bool IsVirtual(string key) => throw null!;

  /// <summary>
  /// Why a member of "deps" with a fake key is not valid, or null when it is valid: a defined
  /// fake dependency takes only "*"; any other fake key is ignored, so valid whatever its value.
  /// </summary>
  public static string? FakeProblem(string key, string range) => throw null!;

  /// <summary>
  /// Why a member of "deps" is not valid by its kind, or null when its kind accepts it: a
  /// defined fake dependency with a value other than "*" (FakeProblem), a key that does not
  /// start with '@' and has a '#' with nothing after it, and a virtual key with a variant other
  /// than a build (VirtualProblem). Any other fake key is ignored. Whether a normal key is a
  /// package id, and its value a range, is not checked here.
  /// </summary>
  public static string? Problem(string key, string value) => throw null!;

  /// <summary>
  /// Why a virtual key is not valid, or null when it is valid or not virtual: its variant must
  /// be one of GameBuilds.
  /// </summary>
  public static string? VirtualProblem(string key) => throw null!;
}

/// <summary>
/// Package ids (prot/lip-package.7.scd, "Package ids") and package specs
/// (id[#variant][@version]).
/// </summary>
public static class PackageIds {
  /// <summary>
  /// Whether a string is a package id.
  /// </summary>
  public static bool IsValid(string id) => throw null!;

  /// <summary>
  /// Why a string is not a package id, or null when it is one.
  /// </summary>
  public static string? Check(string id) => throw null!;

  /// <summary>
  /// The identity of a package of an id in a variant: the id, followed by '#' and the variant
  /// when that is not "".
  /// </summary>
  public static string Identity(string id, string variant) => throw null!;

  /// <summary>
  /// A package spec, id[#variant][@version], split into its parts: the version is null without
  /// '@', the variant "" without '#'. The id is not checked.
  /// </summary>
  public static (string Id, string Variant, string? Version) ParseSpec(string spec) => throw null!;

  /// <summary>
  /// The package spec of an id, a variant and a version: the reverse of ParseSpec.
  /// </summary>
  public static string FormatSpec(string id, string variant, string? version) => throw null!;
}

/// <summary>
/// The client game and the game dependency of a modpack (prot/lip-package.7.scd, "The client
/// game" and "Resolution"), and the modpack files that name only modpacks with one
/// (prot/lip-package.7.scd, "Local paths").
/// </summary>
public static class GameDependency {
  /// <summary>
  /// The source of the client of Minecraft, which a launcher sets up; lip names no package of
  /// it.
  /// </summary>
  public const string ClientGame = "github.com/LiteLDev/minecraft";

  /// <summary>
  /// The extension of the name of a modpack file.
  /// </summary>
  public const string ModpackExtension = ".mcmodpack";

  /// <summary>
  /// Whether a source is a modpack file: a local path whose name ends with .mcmodpack.
  /// </summary>
  public static bool IsModpackFile(Ref source) => throw null!;
}

/// <summary>
/// The internal packages (prot/lip-package.7.scd, "Internal packages"): the package ids below
/// levimc.internal, which lip and the launchers define themselves and which come from no
/// repository; among them the content packages, levimc.internal/&lt;type&gt;/&lt;key&gt;.
/// </summary>
public static class InternalPackages {
  /// <summary>
  /// The first element of the id of every internal package.
  /// </summary>
  public const string Domain = "levimc.internal";

  /// <summary>
  /// What the ids of internal packages start with, and what is left out where one is shown.
  /// </summary>
  public const string Prefix = Domain + "/";

  /// <summary>
  /// Whether a package id (or an identity, or a location) is that of a content package.
  /// </summary>
  public static bool IsContent(string id) => throw null!;

  /// <summary>
  /// A package id, an identity, or text that starts with one (such as "&lt;identity&gt;@&lt;
  /// version&gt;"), as it is shown: without a leading levimc.internal/ (prot/lip.1.scd,
  /// "Output").
  /// </summary>
  public static string Display(string text) => throw null!;
}

/// <summary>
/// A levimc: link (prot/lip-uri.7.scd): a link, such as one of a web page, that asks the
/// interface to install a remote repository. Parsing one installs nothing: it only says which
/// package the link names, which the user is then asked to confirm.
/// </summary>
public sealed partial record LipUri {
  // No public constructor.
  internal LipUri() => throw null!;

  /// <summary>
  /// The scheme of the links, without the ':'.
  /// </summary>
  public const string Scheme = "levimc";

  /// <summary>
  /// The only action: install a package.
  /// </summary>
  public const string InstallAction = "install";

  /// <summary>
  /// The longest link that is read; a longer one is invalid.
  /// </summary>
  public const int MaxLength = 2048;

  /// <summary>
  /// The side of a link of the server, which lip installs itself.
  /// </summary>
  public const string ServerSide = "server";

  /// <summary>
  /// The side of a link of the client, which lip hands to LeviLauncher.
  /// </summary>
  public const string ClientSide = "client";

  /// <summary>
  /// The action, in lowercase: "install".
  /// </summary>
  public string Action { get; }

  /// <summary>
  /// The module path of the remote repository, decoded, its case as the link writes it.
  /// </summary>
  public string ModulePath { get; }

  /// <summary>
  /// The SemVer version to install, or null for the latest one.
  /// </summary>
  public string? Version { get; }

  /// <summary>
  /// The variant, or "" for the default variant.
  /// </summary>
  public string Variant { get; }

  /// <summary>
  /// The side that the link names, "server" or "client", or null when it names none, which is
  /// the side of the program that reads it: for lip, the server.
  /// </summary>
  public string? Side { get; }

  /// <summary>
  /// Whether the link is for the client, which lip does not install (prot/lip-uri.7.scd,
  /// "Opening a link of the client").
  /// </summary>
  public bool IsForClient => throw null!;

  /// <summary>
  /// The package argument that lip install is given for the link (prot/lip.1.scd, "Package
  /// arguments"): the module path, "#" and the variant unless it is the default, and "@" and
  /// the version when the link names one.
  /// </summary>
  public string PackageArgument => throw null!;

  /// <summary>
  /// The canonical form of the link (prot/lip-uri.7.scd, "Writing a link"), which reads back as
  /// this link.
  /// </summary>
  public override string ToString() => throw null!;

  /// <summary>
  /// The canonical form of the link that names a module path, a version (null for none), a
  /// variant ("" for the default variant) and a side (null for none) (prot/lip-uri.7.scd,
  /// "Writing a link"): "levimc://install/", the module path as it is, then the parameters
  /// variant, version and side that it names, in this order, their values percent-encoded.
  /// Reading a link does not depend on the order of its parameters.
  /// Throws ArgumentException when the result is not a valid link that reads back as them.
  /// </summary>
  public static string Format(
      string modulePath,
      string? version = null,
      string variant = "",
      string? side = null) => throw null!;

  /// <summary>
  /// The option that names a link on the command line: --uri &lt;link&gt;.
  /// </summary>
  public const string UriFlag = "--uri";

  /// <summary>
  /// Whether an argument is meant as a levimc: link, valid or not: it starts with the scheme
  /// and ':', ASCII case ignored, as it is given.
  /// </summary>
  public static bool IsDeepLink(string argument) => throw null!;

  /// <summary>
  /// Whether an argument is --uri or --uri=&lt;link&gt;, the option name compared ASCII
  /// case-insensitively.
  /// </summary>
  public static bool IsUriFlag(string argument) => throw null!;

  /// <summary>
  /// The link of a command line, or null when it has none: the argument after --uri ("" when
  /// none follows), the value of --uri=&lt;link&gt;, or else the first argument that is a
  /// levimc: link. The link is returned as it is given, so that Parse rejects one with white
  /// space around it (prot/lip-uri.7.scd, "Reading a link").
  /// </summary>
  public static string? FromArgs(IReadOnlyList<string> args) => throw null!;

  public static LipUri Parse(string s) => throw null!;

  /// <summary>
  /// Parses a link; false with why, in English, when it is not a valid levimc: link.
  /// </summary>
  public static bool TryParse(
      string s,
      [NotNullWhen(true)] out LipUri? result,
      [NotNullWhen(false)] out string? error) => throw null!;
}

/// <summary>
/// Turns package arguments into requests (prot/lip.1.scd, "Package arguments"): a source with a
/// range matching every version.
///
/// Accepted forms:
/// - "https://..." [ "#" variant ]: a URL.
/// - a local path [ "#" variant ]: a path, absolute or relative to the current directory (the
/// workspace root), recognized when it starts with "./", "../", ".\", "..\", is "." or "..",
/// is rooted, or has no '@' and ends with ".zip" or names an existing file or directory. It
/// becomes the file: URI of its absolute path, naming a local file or a local directory.
/// - "repo" [ "#" variant ] [ "@" ref ]: a remote repository, with a ref (a version without a
/// leading "v", "branch:" name, "tag:" name or "rev:" full commit id) or without. A repo
/// without '/' (e.g. "LeviLamina") stands for "github.com/LiteLDev/" followed by it.
/// </summary>
public static partial class PackageArguments {
  /// <summary>
  /// The accepted forms, for messages.
  /// </summary>
  public const string AcceptedForms = "A package is written as a remote repository such as" + " github.com/owner/repo (optionally followed by #<variant>, then by @<version>," + " @branch:<name>, @tag:<name> or @rev:<full commit id>; a bare name such as LeviLamina" + " stands for github.com/LiteLDev/LeviLamina), an https:// URL of a ZIP" + " archive, or the path of a local ZIP file or directory (e.g. ./my-package.zip).";

  /// <summary>
  /// The reverse of the shorthand: the location of a remote repository of LiteLDev without
  /// "github.com/LiteLDev/" (ignoring ASCII case), as a package argument may name it; that of an
  /// internal package without "levimc.internal/", which is never shown (prot/lip.1.scd,
  /// "Output"); any other location as it is.
  /// </summary>
  public static string Abbreviate(string location) => throw null!;

  /// <summary>
  /// A remote repository whose location contains no '/' is a repository of LiteLDev: the
  /// argument prefixed with "github.com/LiteLDev/" (DependencyKinds.ExpandShort).
  /// </summary>
  public static string ExpandShorthand(string argument) => throw null!;
}

/// <summary>
/// Comparing package ids, identities and mod names (prot/lip-package.7.scd, "Terms").
/// </summary>
public static partial class PackageNames {
  public static bool AreEqual(string a, string b) => throw null!;

  /// <summary>
  /// Lowercases ASCII letters only: package ids, identities and mod names are compared ASCII
  /// case-insensitively (prot/lip-package.7.scd, "Terms").
  /// </summary>
  public static string Fold(string name) => throw null!;
}
