namespace Lip.Sdk.Internal.Mcmod;

/// One package of the state file, as listed to the user. Variant, Source and Commit are what
/// the state file records of it (protocol/state.json.5.scd): the variant of its source, its
/// source with a local path as a file: URI, and, for a remote repository, the commit its
/// archive was at.
internal record McmodInstalledPackage(string Identity, string Version, bool Explicit) {
  private readonly string _source = "";

  public string Variant { get; init; } = "";

  public string Source {
    get => _source;
    init {
      _source = value;
      Origin = Ref.TryParse(value, allowFile: true, out Ref? source, out _) ? source : null;
    }
  }

  public string? Commit { get; init; }

  /// The package id (protocol/lip-sdk.3.scd, "Lip", InstalledPackage).
  public string Id { get; init; } = "";

  /// The "info" of its package file (protocol/lip.toml.5.scd): name, description and logo, each
  /// null when absent, and tags, empty when absent.
  public string? Name { get; init; }

  public string? Description { get; init; }

  public string? Logo { get; init; }

  public IReadOnlyList<string> Tags { get; init; } = [];

  /// Whether its package file was read from a tooth.json, as the state file records it
  /// (protocol/state.json.5.scd, "The origin of a package file"); false when it records nothing.
  public bool FromToothJson { get; init; }

  /// The files it owns, as the state file records them.
  public IReadOnlyList<string> Files { get; init; } = [];

  /// Per-asset-type opaque state persisted by host AssetHandlers, as the state file records it.
  public IReadOnlyDictionary<string, System.Text.Json.JsonElement>? AssetData { get; init; }

  /// The identity as it is shown (protocol/lip.1.scd, "Output"): without levimc.internal/.
  public string DisplayName => InternalPackages.Display(Identity);

  /// The sources of the dependencies of the entry of its package file for the environment of
  /// the workspace (protocol/lip-package.7.scd, "Resolution"); none when that cannot be read.
  public IReadOnlyList<Ref> Needs { get; init; } = [];

  /// The recorded source, or null when what the state file records is no source.
  public Ref? Origin { get; private init; }

  /// Whether the package is the game (protocol/lip-setup.1.scd, "Terms").
  public bool IsGame => VirtualGame.Is(Location);

  /// The build hint that the game was installed with ("", "windows" or "linux"); "" for
  /// any other package (protocol/lip-package.7.scd, "Dependency kinds").
  public string BuildHint => IsGame && Origin is { } source ? VirtualGame.BuildHint(source) : "";

  /// Whether the package is the loader.
  public bool IsLoader => GameSetup.IsLoaderRepository(Location);

  /// The package argument (protocol/lip.1.scd, "Package arguments") with which lip update
  /// updates the package as the interface means it. A remote repository without a ref or at
  /// a version is named without the ref, which moves the package to the highest version tag
  /// that fits the workspace (protocol/lip-update.1.scd). Any other source is named as it is
  /// recorded: a package of a branch, a tag or a commit stays there, a URL is downloaded again
  /// and a local path is read again. The identity when the source cannot be read.
  public string UpdateArgument =>
      Origin switch {
        { Kind: RefKind.Spec, GitRef: null or { Kind: GitRefKind.Version } } source =>
            WithVariant(source),
        { } source => PackageArguments.Of(source),
        null => Identity,
      };

  /// The repository of the package as a package argument without a ref, to which '@' and a
  /// version, a branch, a tag or a commit can be added: the location of its source with the
  /// variant, or the identity when the source cannot be read. Null when the source is no
  /// remote repository: a URL and a local path have no other versions to ask for.
  public string? Repository =>
      Origin switch {
        null => Identity,
        { Kind: RefKind.Spec } source => WithVariant(source),
        _ => null,
      };

  /// What tells the source from the repository that the identity names: the local path, the
  /// URL, or the branch, tag or commit that the package is held at (branch:, tag: or rev: with
  /// a name). Null for a remote repository without a ref or at a version.
  public string? SourceNote =>
      Origin switch {
        { Kind: RefKind.File } source => source.LocalPath,
        { Kind: RefKind.Url } source => source.Target,
        { GitRef: { Kind: not GitRefKind.Version } gitRef } => gitRef.ToString(),
        _ => null,
      };

  /// The packages as the interface lists them: the mods that the user installed, then the
  /// dependency packages, then the game, then the loader; within each group by identity,
  /// ignoring case. The order does not depend on that of the state file, which an operation
  /// changes, so a package stays where it is while others come and go.
  public static IReadOnlyList<McmodInstalledPackage> Listed(IEnumerable<McmodInstalledPackage> packages) =>
      [
        .. packages
            .OrderBy(p => p.IsGame ? 2 : p.IsLoader ? 3 : p.Explicit ? 0 : 1)
            .ThenBy(p => p.Identity, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Identity, StringComparer.Ordinal),
      ];

  /// The packages that are the user's mods or what those need: each explicitly installed
  /// package other than the game and the loader, and each package that one of them needs,
  /// directly or through others, other than the game and the loader. A package that only the
  /// game or the loader needs is not one of them: lip setup manages it with them.
  public static IReadOnlyList<McmodInstalledPackage> Mods(IReadOnlyList<McmodInstalledPackage> packages) {
    HashSet<McmodInstalledPackage> mods = [];
    Stack<McmodInstalledPackage> pending = new(
        packages.Where(p => p.Explicit && !p.IsGame && !p.IsLoader));
    while (pending.TryPop(out McmodInstalledPackage? package)) {
      if (package.IsGame || package.IsLoader || !mods.Add(package)) {
        continue;
      }

      foreach (Ref need in package.Needs) {
        foreach (McmodInstalledPackage dependency in packages.Where(p => p.Satisfies(need))) {
          pending.Push(dependency);
        }
      }
    }

    return [.. packages.Where(mods.Contains)];
  }

  /// Whether the package is the one installed for a dependency of the source: the identity
  /// that the source names, or the package that was resolved for that source.
  private bool Satisfies(Ref need) =>
      PackageNames.AreEqual(Identity, Package.GetIdentity(need.Target, need.Variant))
      || Origin is { } origin
      && PackageNames.AreEqual(origin.Target, need.Target)
      && PackageNames.AreEqual(origin.Variant, need.Variant);

  private string Location => Identity.Split('#')[0];

  /// The location of a remote repository source with its variant, without its ref.
  private static string WithVariant(Ref source) =>
      source.Target + (source.Variant == "" ? "" : $"#{source.Variant}");
}
