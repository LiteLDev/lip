namespace Lip.Sdk.Ids;

/// The kind of a key of "deps" (prot/lip-package.7.scd, "Dependency kinds").
public enum DependencyKind {
  /// A package of a repository or of a URL, which is resolved.
  Normal,

  /// A key without '/' that stands for github.com/LiteLDev/&lt;key&gt; and is a normal
  /// dependency there.
  Short,

  /// The game of the workspace's side: github.com/LiteLDev/minecraft, or its legacy alias
  /// github.com/LiteLDev/bds. Never resolved from a repository; the host satisfies it.
  Virtual,

  /// "@modpack": it marks the package as a modpack and is never resolved.
  Fake,
}

/// A key of "deps" as DependencyKinds.Classify reads it. Id is the package id it names after
/// a short key is expanded (github.com/LiteLDev/minecraft for both virtual keys; the key
/// itself for a fake one), and Variant the variant after '#' ("" for none; always "" for
/// github.com/LiteLDev/bds, whose '#' names the build). BuildHint is the build that a legacy
/// github.com/LiteLDev/bds#&lt;v&gt; asks for ("windows", "linux" or ""), "" for any other key.
public sealed record DependencyKey(
    string Key,
    DependencyKind Kind,
    string Id,
    string Variant,
    string BuildHint = "") {
  /// Whether the key names the game: a virtual dependency.
  public bool IsGame => Kind == DependencyKind.Virtual;

  /// Whether the key is github.com/LiteLDev/bds, the legacy alias of the game.
  public bool IsLegacyAlias { get; init; }
}

/// The four kinds of dependencies (prot/lip-package.7.scd, "Dependency kinds"). A key of "deps"
/// is classified in this order: fake ("@modpack"), short (no '/'; expanded and classified
/// again), virtual (github.com/LiteLDev/minecraft, or github.com/LiteLDev/bds read as it),
/// normal. The repositories LiteLDev/minecraft and LiteLDev/bds are never read.
public static class DependencyKinds {
  /// What a short key is expanded with.
  public const string ShortPrefix = "github.com/LiteLDev/";

  /// The canonical virtual dependency: the game of the workspace's side.
  public const string Minecraft = "github.com/LiteLDev/minecraft";

  /// The legacy alias of Minecraft, read as it with the build hint of its variant.
  public const string Bds = "github.com/LiteLDev/bds";

  /// The fake dependency that marks the entry of a modpack.
  public const string Modpack = "@modpack";

  /// The only value of Modpack.
  public const string ModpackRange = "*";

  /// The kind of a key of "deps" and what it names.
  public static DependencyKey Classify(string key) {
    ArgumentNullException.ThrowIfNull(key);
    if (IsFake(key)) {
      return new DependencyKey(key, DependencyKind.Fake, key, "");
    }

    bool isShort = IsShort(key);
    string expanded = isShort ? ShortPrefix + key : key;
    int hash = expanded.IndexOf('#');
    string id = hash < 0 ? expanded : expanded[..hash];
    string variant = hash < 0 ? "" : expanded[(hash + 1)..];
    if (PackageNames.AreEqual(id, Minecraft)) {
      return new DependencyKey(key, DependencyKind.Virtual, Minecraft, variant);
    }

    if (PackageNames.AreEqual(id, Bds)) {
      return new DependencyKey(key, DependencyKind.Virtual, Minecraft, "", variant) {
        IsLegacyAlias = true,
      };
    }

    return new DependencyKey(
        key, isShort ? DependencyKind.Short : DependencyKind.Normal, id, variant);
  }

  /// A key without '/' before its '#' and '@' is github.com/LiteLDev/ followed by it; any other
  /// key as it is.
  public static string ExpandShort(string key) {
    ArgumentNullException.ThrowIfNull(key);
    return IsShort(key) ? ShortPrefix + key : key;
  }

  /// Whether a key is short: no '/' before its '#' and '@'.
  public static bool IsShort(string key) {
    int end = key.IndexOfAny(['#', '@']);
    return !(end < 0 ? key : key[..end]).Contains('/');
  }

  /// Whether a key of "deps" is a fake dependency: it starts with "@".
  public static bool IsFake(string key) => key.StartsWith('@');

  /// Whether a key of "deps" (or a package id, or an identity) names the game, by either name.
  public static bool IsVirtual(string key) =>
      !IsFake(key) && Classify(key).Kind == DependencyKind.Virtual;

  /// Why a member of "deps" with a fake key is not valid, or null when it is valid.
  public static string? FakeProblem(string key, string range) =>
      key != Modpack
          ? $"'{key}' is not a fake dependency: the only one is '{Modpack}'"
          : range != ModpackRange
          ? $"the value of '{Modpack}' must be \"{ModpackRange}\", not '{range}'"
          : null;
}
