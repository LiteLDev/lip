namespace Lip.Sdk.Internal.Ids;

/// The kind of a key of "deps" (protocol/lip-package.7.scd, "Dependency kinds").
internal enum DependencyKind {
  /// A package of a repository or of a URL, which is resolved.
  Normal,

  /// A key without '/' that stands for github.com/LiteLDev/&lt;key&gt; and is a normal
  /// dependency there.
  Short,

  /// The game: github.com/LiteLDev/minecraft[#&lt;build&gt;], or its legacy alias
  /// github.com/LiteLDev/bds[#&lt;build&gt;]. Never resolved from a repository; the host satisfies
  /// it.
  Virtual,

  /// "@modpack" or "@library", compared case-sensitively: a marker, never resolved.
  Fake,

  /// Any other key that starts with '@', whatever its value: never resolved, and ignored.
  Ignored,
}

/// A key of "deps" as DependencyKinds.Classify reads it. Id is the package id it names after
/// a short key is expanded (github.com/LiteLDev/minecraft for both virtual keys; the key
/// itself for a fake one), and Variant the variant after '#' ("" for none). For a virtual key
/// the variant is the build of the game, the same for github.com/LiteLDev/bds#&lt;v&gt; as for
/// github.com/LiteLDev/minecraft#&lt;v&gt;, and BuildHint is that build; "" for any other key.
internal sealed record InternalDependencyKey(
    string Key,
    DependencyKind Kind,
    string Id,
    string Variant,
    string BuildHint = "") {
  /// Whether the key names the game: a virtual dependency.
  public bool IsGame => Kind == DependencyKind.Virtual;

  /// Whether the key is github.com/LiteLDev/bds, the legacy alias of the game.
  public bool IsLegacyAlias { get; init; }

  /// Whether the key is ignored: one that starts with '@' and is neither "@modpack" nor
  /// "@library".
  public bool IsIgnored => Kind == DependencyKind.Ignored;

  /// Whether the key is short: it does not start with '@' and has no '/' before its '#'.
  public bool IsShortKey { get; init; }

  /// The key after a short key is expanded (github.com/LiteLDev/ followed by it, its variant
  /// kept); the key itself otherwise.
  public string Expanded { get; init; } = Key;

  /// The key that a writer writes for a virtual key: github.com/LiteLDev/minecraft, with
  /// #&lt;build&gt; when it names a build (DependencyKinds.GameKey); null for any other key.
  public string? Canonical => IsGame ? DependencyKinds.GameKey(BuildHint) : null;
}

/// The kinds of dependencies (protocol/lip-package.7.scd, "Dependency kinds"). A key of "deps" is
/// classified in this order: fake ("@modpack", "@library") or ignored (any other key that
/// starts with '@'), short (no '/'; expanded and classified again), virtual
/// (github.com/LiteLDev/minecraft[#&lt;build&gt;], or github.com/LiteLDev/bds[#&lt;build&gt;] read
/// as it), normal. The repositories LiteLDev/minecraft and LiteLDev/bds are never read.
internal static class DependencyKinds {
  /// What a short key is expanded with.
  public const string ShortPrefix = "github.com/LiteLDev/";

  /// The canonical virtual dependency: the game of the workspace's side.
  public const string Minecraft = "github.com/LiteLDev/minecraft";

  /// The legacy alias of Minecraft, read as it with the same variants.
  public const string Bds = "github.com/LiteLDev/bds";

  /// The fake dependency that marks the entry of a modpack.
  public const string Modpack = "@modpack";

  /// The fake dependency that marks a prerequisite library. A marker only: resolution does not
  /// read it.
  public const string Library = "@library";

  /// The only value of a defined fake dependency ("@modpack", "@library").
  public const string FakeRange = "*";

  /// The only value of Modpack (FakeRange).
  public const string ModpackRange = FakeRange;

  /// The variants of a virtual key, each a build of the game: "" (the build of the workspace's
  /// platform), "windows" and "linux". The client takes only "".
  public static IReadOnlyList<string> GameBuilds { get; } = ["", "windows", "linux"];

  /// The packages whose every entry is read as if its "deps" had "@library" = "*", whether
  /// their package files have it or not (protocol/lip-package.7.scd, "Dependency kinds"). Transitional:
  /// the rule goes once their package files have "@library".
  public static IReadOnlyList<string> ImplicitLibraries { get; } = [
    "github.com/LiteLDev/LeviLamina",
    "github.com/LiteLDev/CrashLogger",
    "github.com/LiteLDev/bedrock-runtime-data",
    "github.com/LiteLDev/PeEditor",
    "github.com/LiteLDev/PreLoader",
  ];

  /// Whether an entry of the package id, whose "deps" has the keys, has the fake dependency
  /// "@library": as written, or by the transitional rule of ImplicitLibraries, the id compared
  /// as package ids are. A mark only: nothing is resolved, installed or ordered by it.
  public static bool HasLibrary(string id, IEnumerable<string> keys) {
    ArgumentNullException.ThrowIfNull(id);
    ArgumentNullException.ThrowIfNull(keys);
    return keys.Contains(Library, StringComparer.Ordinal)
        || ImplicitLibraries.Any(library => PackageNames.AreEqual(library, id));
  }

  /// The kind of a key of "deps" and what it names.
  public static InternalDependencyKey Classify(string key) {
    ArgumentNullException.ThrowIfNull(key);
    if (IsFake(key)) {
      return new InternalDependencyKey(
          key, IsDefinedFake(key) ? DependencyKind.Fake : DependencyKind.Ignored, key, "");
    }

    bool isShort = IsShort(key);
    string expanded = isShort ? ShortPrefix + key : key;
    int hash = expanded.IndexOf('#');
    string id = hash < 0 ? expanded : expanded[..hash];
    string variant = hash < 0 ? "" : expanded[(hash + 1)..];
    if (PackageNames.AreEqual(id, Minecraft)) {
      return new InternalDependencyKey(key, DependencyKind.Virtual, Minecraft, variant, variant) {
        IsShortKey = isShort,
        Expanded = expanded,
      };
    }

    if (PackageNames.AreEqual(id, Bds)) {
      return new InternalDependencyKey(key, DependencyKind.Virtual, Minecraft, variant, variant) {
        IsLegacyAlias = true,
        IsShortKey = isShort,
        Expanded = expanded,
      };
    }

    return new InternalDependencyKey(
        key, isShort ? DependencyKind.Short : DependencyKind.Normal, id, variant) {
      IsShortKey = isShort,
      Expanded = expanded,
    };
  }

  /// The key writers write for the game with a build ("", "windows" or "linux"):
  /// github.com/LiteLDev/minecraft, or github.com/LiteLDev/minecraft#&lt;build&gt;.
  public static string GameKey(string build) {
    ArgumentNullException.ThrowIfNull(build);
    return build.Length == 0 ? Minecraft : $"{Minecraft}#{build}";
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

  /// Whether a key of "deps" is a defined fake dependency: "@modpack" or "@library".
  public static bool IsDefinedFake(string key) => key is Modpack or Library;

  /// Whether a key of "deps" is a fake dependency that is ignored, whatever its value: one that
  /// starts with '@' and is neither "@modpack" nor "@library".
  public static bool IsIgnored(string key) => IsFake(key) && !IsDefinedFake(key);

  /// Whether a key of "deps" (or a package id, or an identity) names the game, by either name.
  public static bool IsVirtual(string key) =>
      !IsFake(key) && Classify(key).Kind == DependencyKind.Virtual;

  /// Why a member of "deps" with a fake key is not valid, or null when it is valid: a defined
  /// fake dependency takes only "*"; any other fake key is ignored, so valid whatever its value.
  public static string? FakeProblem(string key, string range) =>
      IsDefinedFake(key) && range != FakeRange
          ? $"the value of '{key}' must be \"{FakeRange}\", not '{range}'"
          : null;

  /// Why a member of "deps" is not valid by its kind, or null when its kind accepts it: a
  /// defined fake dependency with a value other than "*" (FakeProblem), a key that does not
  /// start with '@' and has a '#' with nothing after it, and a virtual key with a variant other
  /// than a build (VirtualProblem). Any other fake key is ignored. Whether a normal key is a
  /// package id, and its value a range, is not checked here.
  public static string? Problem(string key, string value) {
    ArgumentNullException.ThrowIfNull(key);
    ArgumentNullException.ThrowIfNull(value);
    if (IsFake(key)) {
      return FakeProblem(key, value);
    }

    return key.EndsWith('#')
        ? $"'{key}' has a '#' with no variant after it: the default variant is written without '#'"
        : VirtualProblem(key);
  }

  /// Why a virtual key is not valid, or null when it is valid or not virtual: its variant must
  /// be one of GameBuilds.
  public static string? VirtualProblem(string key) {
    ArgumentNullException.ThrowIfNull(key);
    if (IsFake(key)) {
      return null;
    }

    InternalDependencyKey classified = Classify(key);
    return classified.IsGame && !GameBuilds.Contains(classified.Variant)
        ? $"'{key}' names the game with the variant '{classified.Variant}': it must be none,"
            + " 'windows' or 'linux'"
        : null;
  }
}
