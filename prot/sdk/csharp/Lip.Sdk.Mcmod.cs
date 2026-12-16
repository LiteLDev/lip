// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Mcmod.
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

using Flurl.Http;
using Flurl;
using Lip.Sdk.Catalog;
using Lip.Sdk.Config;
using Lip.Sdk.Git;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Json;
using Lip.Sdk.Mcmod.Install;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Services;
using Lip.Sdk.Sources;
using Semver;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Abstractions;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.ExceptionServices;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text;

namespace Lip.Sdk.Mcmod;

/// <summary>
/// An opened archive: a key naming it in messages and caches, its file tree, and, for a git
/// archive, the commit (lowercase hex) it is the tree of, which the state file records
/// (prot/state.json.5.scd). Source keys are '/'-separated relative file paths, as for every
/// ISource. PackageFile names the local package file (prot/lip-package.7.scd, "Local paths")
/// that the archive is made of, whose package cannot have a "self" asset. Content is, for the
/// archive of a content package that lip defines for content read from a local path
/// (prot/lip-package.7.scd, "Content packages"), the bytes of that archive, a ZIP archive, which
/// an operation keeps below .lip/local (prot/lip-workspace.7.scd, "Content packages"); otherwise
/// null.
/// </summary>
public record ArchiveHandle(
    string Key,
    ISource Source,
    string? Commit = null,
    string? PackageFile = null) {
  public byte[]? Content { get; init; }
}

/// <summary>
/// Obtains archives of sources and assets (prot/lip-package.7.scd, "Sources" and "Resolution" step
/// 1; prot/lip-workspace.7.scd, "Installing and uninstalling" step 2 and "Operations").
///
/// Downloaded ZIP archives and assets are cached under the key of their URL (CacheKeys.Http), so a
/// URL is downloaded once until Forget, and read into memory when opened. Local ZIP files are
/// read into memory, not cached. Local
/// directories are read where they are. git
/// archives are lazy GitTreeSources: only the tree is listed, and only the blobs read are fetched,
/// on every read, never through the cache. A ref
/// (branch, tag) is resolved with ls-refs; a rev must be a full commit id, since an abbreviated
/// one cannot be resolved without fetching the history.
///
/// The providers of one session (PublicApi.OperationSession) are given the same ArchiveMemory:
/// the version tags that one listed and the URLs that one forgot are those of the others.
/// </summary>
public class ArchiveProvider : IArchiveProvider {
  // No public constructor.
  internal ArchiveProvider() => throw null!;

  public Task<ArchiveHandle> Open(Ref target) => throw null!;

  public Task<string> ResolveGitRef(string spec, GitRef gitRef) => throw null!;

  public Task<ArchiveHandle> OpenCommit(string spec, string commit) => throw null!;

  public Task<IReadOnlyList<SpecVersion>> ListVersions(string spec) => throw null!;

  public Task<string?> VersionCommit(string spec, SpecVersion version) => throw null!;

  public Task<ArchiveHandle> OpenVersion(string spec, SpecVersion version) => throw null!;

  public Task Forget(string url) => throw null!;

  public Task<ISource> OpenAsset(IReadOnlyList<string> urls) => throw null!;

  /// <summary>
  /// Parses a tag ref name into a version if the tag is a version tag (prot/lip-package.7.scd,
  /// "Remote repositories").
  /// </summary>
  public static SemVersion? ParseVersionTag(string refName) => throw null!;
}

public enum AssetType {
  Self,
  Zip,
  Mcmod,
  Mcpack,
  Mcaddon,
  Mcworld
}

/// <summary>
/// The builds list of the server of Minecraft (prot/lip-catalog.7.scd, "Versions of the game"),
/// which names the versions of the game on the side server. The SDK never installs the server:
/// the host does (Host.IGameProvider).
/// </summary>
public sealed partial class BedrockServer {
  // No public constructor.
  internal BedrockServer() => throw null!;

  /// <summary>
  /// Where the builds list is.
  /// </summary>
  public const string BuildsUrl = "https://levimc.org/api/v5/mc/bds/versions/index.json";

  /// <summary>
  /// The versions of the server, from highest to lowest: major.minor.patch of every build, and
  /// major.minor.patch-patch.N of every build major.minor.patch.N.
  /// </summary>
  public IReadOnlyList<SemVersion> Versions { get => throw null!; }

  /// <summary>
  /// The versions that are not of one build only, from highest to lowest.
  /// </summary>
  public IEnumerable<SemVersion> ReleaseVersions => throw null!;

  /// <summary>
  /// The build of a platform ("win-x64" or "linux-x64") that a version names
  /// (prot/lip-package.7.scd, "The server"): the first one in the builds list whose release or
  /// patch it is; null when there is none.
  /// </summary>
  public string? Build(string platform, SemVersion version) => throw null!;
}

/// <summary>
/// The game of a workspace as the engine sees it: the virtual dependencies
/// github.com/LiteLDev/minecraft and github.com/LiteLDev/bds (prot/lip-package.7.scd,
/// "Dependency kinds"), which are never resolved from a repository. The engine plans the game as
/// a package without files whose id is Id; the state file records it as its "game"
/// (prot/state.json.5.scd), and the host installs it (Host.IGameProvider), and never removes it.
/// </summary>
public static class VirtualGame {
  /// <summary>
  /// The canonical package id of the game.
  /// </summary>
  public const string Id = "github.com/LiteLDev/minecraft";

  /// <summary>
  /// The legacy alias of Id, with the same variants.
  /// </summary>
  public const string LegacyId = "github.com/LiteLDev/bds";

  /// <summary>
  /// The build hint of the Linux server.
  /// </summary>
  public const string LinuxBuild = "linux";

  /// <summary>
  /// The build hint of the Windows server.
  /// </summary>
  public const string WindowsBuild = "windows";

  /// <summary>
  /// Whether a package id or location is the game: Id or LegacyId, compared ASCII
  /// case-insensitively.
  /// </summary>
  public static bool Is(string id) => throw null!;

  /// <summary>
  /// Whether a source names the game: a remote repository source of Id or LegacyId.
  /// </summary>
  public static bool Is(Ref source) => throw null!;

  /// <summary>
  /// The build hint of a source of the game: its variant, "", "windows" or "linux", for either
  /// id.
  /// </summary>
  public static string BuildHint(Ref source) => throw null!;

  /// <summary>
  /// Whether a string is a build of the game (prot/lip-package.7.scd, "Game versions").
  /// </summary>
  public static bool IsBuild(string build) => throw null!;

  /// <summary>
  /// The release and the patch, null for a build without one, of a build
  /// (prot/lip-package.7.scd, "Game versions"); null when the string is not a build.
  /// </summary>
  public static (SemVersion Release, SemVersion? Patch)? GameVersions(string build) => throw null!;
}

/// <summary>
/// An operation needs a game that the workspace does not have, and the game was not to be
/// installed or changed: the host has no game provider or no confirmer, or the user declined
/// (Host.IConfirmer.ConfirmGameAsync). Nothing changed.
/// </summary>
public class GameVersionUnsupportedException : LipException {
  // No public constructor.
  internal GameVersionUnsupportedException() => throw null!;
}

/// <summary>
/// The packages of a source curseforge.com/&lt;project&gt;, which lip defines itself from the
/// files of that project of CurseForge instead of reading them from a repository
/// (prot/lip-package.7.scd, "CurseForge").
/// </summary>
public sealed partial class CurseForge {
  // No public constructor.
  internal CurseForge() => throw null!;

  /// <summary>
  /// The host of the locations of the sources of CurseForge.
  /// </summary>
  public const string Host = "curseforge.com";

  /// <summary>
  /// Where the API is.
  /// </summary>
  public const string ApiUrl = "https://api.curseforge.com/v1";

  /// <summary>
  /// The game id of Minecraft Bedrock.
  /// </summary>
  public const int BedrockGameId = 78022;

  /// <summary>
  /// The versions of the packages, from highest to lowest.
  /// </summary>
  public IReadOnlyList<SemVersion> Versions => throw null!;

  /// <summary>
  /// The API key that CurseForge is read with (prot/lip-package.7.scd, "CurseForge"), "" for
  /// none, with which nothing of CurseForge can be read. The SDK has no key of its own: the
  /// program that uses it sets one, before it reads CurseForge, as the lip CLI sets the key that
  /// its build was given.
  /// </summary>
  public static string ApiKey { get => throw null!; set => throw null!; }
}

/// <summary>
/// Thrown when no package set satisfies the requests (prot/lip-workspace.7.scd, "Valid states").
/// Reasons: why, one line each, organized by which package needs what. Hints: what the user can
/// do about it, in plain sentences.
/// </summary>
public class DependencyResolutionException : LipException {
  // No public constructor.
  internal DependencyResolutionException() => throw null!;

  public IReadOnlyList<string> Reasons { get; }

  public IReadOnlyList<string> Hints { get; }

  /// <summary>
  /// Whether no package set was found only because a tooth.json "X#client" and a lip.toml "X",
  /// two builds of one package, were not both chosen (prot/lip-workspace.7.scd, "Role variants",
  /// rule 2): dropping the build that blocked the other lets it be chosen.
  /// </summary>
  public bool RoleBuildClash { get; init; }
}

/// <summary>
/// The environment of the operations of an engine (prot/lip-sdk.3.scd, "engine",
/// EngineOptions; prot/lip-workspace.7.scd, "Environment and layout"): its side and platform,
/// and whether the role variants of the workspaces of the client apply
/// (prot/lip-workspace.7.scd, "Role variants"), which they never do on the side server. lip
/// manages workspaces of the server for win-x64 (Server).
/// </summary>
public sealed record EngineOptions(
    McmodSide Side, string Platform, bool LegacyRoleVariants = false) {
  /// <summary>
  /// The environment of lip (prot/lip.1.scd, "Environment").
  /// </summary>
  public static EngineOptions Server { get; }
}

/// <summary>
/// What an operation does to one package (prot/lip-sdk.3.scd, "engine", PlannedPackage).
/// </summary>
public enum PlannedAction {
  /// <summary>The package is installed; it was not before.</summary>
  Install,

  /// <summary>The package is uninstalled.</summary>
  Uninstall,

  /// <summary>
  /// The installed package is installed again: another version, commit or source of the same
  /// identity, or its content restored.
  /// </summary>
  Replace,

  /// <summary>Only whether the package is explicitly installed changes.</summary>
  Mark,
}

/// <summary>
/// A game that an operation installs (prot/lip-sdk.3.scd, "Versions", GameVersion): the build as
/// listed ("1.21.132.1"), its release ("1.21.132") and patch ("1.21.132-patch.1", or null), the
/// build hint ("windows", "linux" or ""), and whether its list names it a preview; the lists
/// that an operation reads offer releases only.
/// </summary>
public sealed record PlannedGame(
    string Build, string Release, string? Patch, string BuildHint, bool Preview = false);

/// <summary>
/// One change of an operation (prot/lip-sdk.3.scd, "engine", PlannedPackage): the identity of
/// the package, or of the game (github.com/LiteLDev/minecraft); the version it is installed at,
/// or that is uninstalled; what is done to it; whether its package file is read from a
/// tooth.json (prot/lip-compatibility.7.scd, "tooth.json"); and for the game, the game installed.
/// </summary>
public sealed record PlannedPackage(
    string Identity,
    string Version,
    PlannedAction Action,
    bool FromToothJson,
    PlannedGame? Game = null);

/// <summary>
/// What an operation with role variants failed of (prot/lip-workspace.7.scd, "Role variants"),
/// so that an application can choose the identity to request.
/// </summary>
public enum RoleVariantFailure {
  /// <summary>
  /// A request for a role variant ("X#client", "X#client_&lt;y&gt;") whose every release looked
  /// at is read from a lip.toml without that variant: the release keeps the client build in "X"
  /// ("X#&lt;y&gt;"), which an application requests instead. Not when that role variant is
  /// installed and not read from a tooth.json, which a request of "X" does not replace: that
  /// failure is a LipException whose message says to uninstall it and install "X".
  /// </summary>
  ClientVariantNotInPackageFile,

  /// <summary>
  /// A request for a role variant whose every release looked at is read from a tooth.json
  /// without that label.
  /// </summary>
  ClientVariantNotInToothJson,

  /// <summary>
  /// A request "X" ("X#&lt;y&gt;") over an installed "X" read from a lip.toml, whose candidate
  /// is read from a tooth.json that keeps its client build in "X#client" ("X#client_&lt;y&gt;"),
  /// which an application requests instead.
  /// </summary>
  ClientBuildInRoleVariant,
}

/// <summary>
/// A failure of an operation with role variants (EngineOptions.LegacyRoleVariants) that an
/// application can act on: ERR_PKG_UNRESOLVED for the first two of RoleVariantFailure,
/// ERR_PKG_INVALID_ARGUMENT for ClientBuildInRoleVariant. Two builds of one package that block
/// each other are told by DependencyResolutionException.RoleBuildClash instead.
/// </summary>
public class RoleVariantException : LipException {
  // No public constructor.
  internal RoleVariantException() => throw null!;

  public RoleVariantFailure Failure { get; }
}

/// <summary>
/// An addon, an installed content package of the type mcaddon (prot/lip-pkg.1.scd, "What is
/// shared"), written into the archive as a ZIP archive of its own: its package id, the path of
/// that ZIP archive, and its packs, each with the directory it has in that ZIP archive as its
/// ArchivePath.
/// </summary>
public sealed record ExportedAddon(
    string Id,
    string ArchivePath,
    IReadOnlyList<ExportedDirectory> Packs);

/// <summary>
/// A directory of the workspace written into the archive as a ZIP archive of its own: a pack or
/// a world. Path is workspace-relative without a trailing '/'; Files are relative to it.
/// </summary>
public sealed record ExportedDirectory(
    string Path,
    string ArchivePath,
    IReadOnlyList<string> Files);

/// <summary>
/// A file of the workspace, workspace-relative, and its path in the archive.
/// </summary>
public sealed record ExportedFile(string Path, string ArchivePath);

/// <summary>
/// The build of a game (prot/lip-setup.1.scd, "Terms").
/// </summary>
public enum GameBuild {
  Windows,
  Linux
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
/// The game and the loader of a workspace (prot/lip-setup.1.scd, "Terms").
/// </summary>
public static class GameSetup {
  /// <summary>
  /// The loader source.
  /// </summary>
  public const string LoaderRepository = "github.com/LiteLDev/LeviLamina";

  /// <summary>
  /// The license of the game (prot/lip-setup.1.scd, "The license").
  /// </summary>
  public const string EulaUrl = "https://www.minecraft.net/eula";

  public const string PrivacyPolicyUrl = "https://go.microsoft.com/fwlink/?LinkId=521839";

  /// <summary>
  /// How a dry run says that the setup would ask the user to accept the license.
  /// </summary>
  public const string EulaDryRunMessage = "Dry run: would ask you to accept the Minecraft EULA";

  /// <summary>
  /// The name of a build, as --build takes it.
  /// </summary>
  public static string Name(GameBuild build) => throw null!;

  public static bool IsLoaderRepository(string repository) => throw null!;
}

/// <summary>
/// A version of the game that the builds list names, and whether it has a build for each build
/// of the game (prot/lip-tui.1.scd, "Server setup").
/// </summary>
public sealed record GameVersion(SemVersion Version, bool Windows, bool Linux) {
  /// <summary>
  /// Whether the version has a build of the game of the build.
  /// </summary>
  public bool Has(GameBuild build) => throw null!;
}

/// <summary>
/// The ref of a remote repository (prot/lip-package.7.scd, "Remote repositories"): a version,
/// "branch:" name, "tag:" name or "rev:" commit id.
/// </summary>
public sealed partial record GitRef {
  // No public constructor.
  internal GitRef() => throw null!;

  public GitRefKind Kind { get; }

  /// <summary>
  /// The version, the branch or tag name, or the full lowercase commit id of a rev.
  /// </summary>
  public string Name { get; }

  public static bool TryParse(
      string s,
      [NotNullWhen(true)] out GitRef? result,
      [NotNullWhen(false)] out string? error) => throw null!;
}

public enum GitRefKind {
  /// <summary>
  /// A SemVer 2.0.0 version V, selecting the tag "v" + V.
  /// </summary>
  Version,
  Branch,
  Tag,
  Rev
}

/// <summary>
/// Obtains archives of sources and assets (prot/lip-package.7.scd, "Sources" and "Resolution" step
/// 1).
/// </summary>
public interface IArchiveProvider {
  /// <summary>
  /// Opens the archive of a URL or a local path (a ZIP file, a package file or a directory). Throws
  /// ArchiveUnavailableException when the archive cannot be obtained or is invalid.
  /// </summary>
  public Task<ArchiveHandle> Open(Ref target);

  /// <summary>
  /// Lists the version tags of a remote repository, highest precedence first; equal precedence
  /// is ordered by tag name, lexicographically larger first. Other tags are ignored.
  /// </summary>
  public Task<IReadOnlyList<SpecVersion>> ListVersions(string spec);

  /// <summary>
  /// The commit the tag of one version of a remote repository points to, as ListVersions read
  /// it; null when the provider cannot tell it without opening the archive.
  /// </summary>
  public Task<string?> VersionCommit(string spec, SpecVersion version) => throw null!;

  /// <summary>
  /// Opens the git archive of one version of a remote repository. Its key is "spec@version".
  /// </summary>
  public Task<ArchiveHandle> OpenVersion(string spec, SpecVersion version);

  /// <summary>
  /// Resolves the ref of a remote repository to a commit id (prot/lip-package.7.scd, "Remote
  /// repositories"): the tag of a version, the head of a branch, the commit a tag points to
  /// (peeled), or the commit id of a rev itself. Throws ArchiveUnavailableException when the
  /// repository has no such ref.
  /// </summary>
  public Task<string> ResolveGitRef(string spec, GitRef gitRef);

  /// <summary>
  /// Opens the git archive of a commit of a remote repository. Its key is "spec@rev:commit".
  /// </summary>
  public Task<ArchiveHandle> OpenCommit(string spec, string commit);

  /// <summary>
  /// Downloads the ZIP archive of an asset from the first of its https URLs that can be obtained
  /// (prot/lip-workspace.7.scd, "Installing and uninstalling" step 2), cached under the key of
  /// that URL like the archives of URLs. Throws ArchiveUnavailableException when none can.
  /// </summary>
  public Task<ISource> OpenAsset(IReadOnlyList<string> urls);

  /// <summary>
  /// Forgets the cached download of the archive of a URL, so that the next Open downloads it
  /// again (prot/lip-workspace.7.scd, "Operations" "Updating").
  /// </summary>
  public Task Forget(string url);
}

/// <summary>
/// A version constraint used during resolution. Null wherever one is accepted means "any".
/// </summary>
public interface IVersionConstraint {
  public bool IsSatisfiedBy(SemVersion version);
}

/// <summary>
/// One package of the state file, as listed to the user. Variant, Source and Commit are what
/// the state file records of it (prot/state.json.5.scd): the variant of its source, its
/// source with a local path as a file: URI, and, for a remote repository, the commit its
/// archive was at.
/// </summary>
public record InstalledPackage(string Identity, string Version, bool Explicit) {
  public string Variant { get; init; }

  public string Source { get => throw null!; init => throw null!; }

  public string? Commit { get; init; }

  /// <summary>
  /// The package id (prot/lip-sdk.3.scd, "engine", InstalledPackage).
  /// </summary>
  public string Id { get; init; }

  /// <summary>
  /// The "info" of its package file (prot/lip.toml.5.scd): name, description and logo, each
  /// null when absent, and tags, empty when absent.
  /// </summary>
  public string? Name { get; init; }

  public string? Description { get; init; }

  public string? Logo { get; init; }

  public IReadOnlyList<string> Tags { get; init; }

  /// <summary>
  /// Whether its package file was read from a tooth.json, as the state file records it
  /// (prot/state.json.5.scd, "The origin of a package file"); false when it records nothing.
  /// </summary>
  public bool FromToothJson { get; init; }

  /// <summary>
  /// The files it owns, as the state file records them.
  /// </summary>
  public IReadOnlyList<string> Files { get; init; }

  /// <summary>
  /// The identity as it is shown (prot/lip.1.scd, "Output"): without levimc.internal/.
  /// </summary>
  public string DisplayName => throw null!;

  /// <summary>
  /// The sources of the dependencies of the entry of its package file for the environment of
  /// the workspace (prot/lip-package.7.scd, "Resolution"); none when that cannot be read.
  /// </summary>
  public IReadOnlyList<Ref> Needs { get; init; }

  /// <summary>
  /// The recorded source, or null when what the state file records is no source.
  /// </summary>
  public Ref? Origin { get => throw null!; }

  /// <summary>
  /// Whether the package is the game (prot/lip-setup.1.scd, "Terms").
  /// </summary>
  public bool IsGame => throw null!;

  /// <summary>
  /// The build hint of the game ("", "windows" or "linux"); "" for any other package.
  /// </summary>
  public string BuildHint => throw null!;

  /// <summary>
  /// Whether the package is the loader.
  /// </summary>
  public bool IsLoader => throw null!;

  /// <summary>
  /// The package argument (prot/lip.1.scd, "Package arguments") with which lip update
  /// updates the package as the interface means it. A remote repository without a ref or at
  /// a version is named without the ref, which moves the package to the highest version tag
  /// that fits the workspace (prot/lip-update.1.scd). Any other source is named as it is
  /// recorded: a package of a branch, a tag or a commit stays there, a URL is downloaded again
  /// and a local path is read again. The identity when the source cannot be read.
  /// </summary>
  public string UpdateArgument => throw null!;

  /// <summary>
  /// The repository of the package as a package argument without a ref, to which '@' and a
  /// version, a branch, a tag or a commit can be added: the location of its source with the
  /// variant, or the identity when the source cannot be read. Null when the source is no
  /// remote repository: a URL and a local path have no other versions to ask for.
  /// </summary>
  public string? Repository => throw null!;

  /// <summary>
  /// What tells the source from the repository that the identity names: the local path, the
  /// URL, or the branch, tag or commit that the package is held at (branch:, tag: or rev: with
  /// a name). Null for a remote repository without a ref or at a version.
  /// </summary>
  public string? SourceNote => throw null!;

  /// <summary>
  /// The packages as the interface lists them: the mods that the user installed, then the
  /// dependency packages, then the game, then the loader; within each group by identity,
  /// ignoring case. The order does not depend on that of the state file, which an operation
  /// changes, so a package stays where it is while others come and go.
  /// </summary>
  public static IReadOnlyList<InstalledPackage> Listed(
      IEnumerable<InstalledPackage> packages) => throw null!;

  /// <summary>
  /// The packages that are the user's mods or what those need: each explicitly installed
  /// package other than the game and the loader, and each package that one of them needs,
  /// directly or through others, other than the game and the loader. A package that only the
  /// game or the loader needs is not one of them: lip setup manages it with them.
  /// </summary>
  public static IReadOnlyList<InstalledPackage> Mods(
      IReadOnlyList<InstalledPackage> packages) => throw null!;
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
/// Reads content (a mod, a pack, an addon or a world) from a local path, and makes the archive of
/// its content package (prot/lip-package.7.scd, "Content packages" and "Local paths").
/// </summary>
public static class LocalContent {
  /// <summary>
  /// Whether an archive is a LeviMC package: it has lip.toml or tooth.json at its root.
  /// </summary>
  public static bool IsPackage(ISource source) => throw null!;

  /// <summary>
  /// The content package of the files of source, named name (the name of its file without its
  /// last extension, or of its directory): of the type given, or, without one, of the first type
  /// that the rules of prot/lip-package.7.scd, "Local paths" read of it. Null when it is no
  /// content, or not content of the type given.
  /// </summary>
  public static Task<LocalContentPackage?> Read(
      ISource source,
      string name,
      AssetType? type = null) => throw null!;
}

/// <summary>
/// The content package of content read from a local path (prot/lip-package.7.scd, "Content
/// packages"): its type, package id and version, and the name of its content file.
/// </summary>
public sealed record LocalContentPackage(
    AssetType Type,
    string Id,
    SemVersion Version,
    string ContentFile) {
  /// <summary>
  /// The package file that lip defines for it.
  /// </summary>
  public string PackageFile { get => throw null!; }
}

/// <summary>
/// What lip pkg export asks for (prot/lip-pkg.1.scd, "lip pkg export"): the package id, the
/// version and info.name of the modpack, null for their defaults, and whether to leave out the
/// worlds.
/// </summary>
public sealed record ModpackOptions(
    string? Id = null,
    string? Version = null,
    string? Name = null,
    bool NoWorlds = false);

/// <summary>
/// The modpack archive of a workspace (prot/lip-pkg.1.scd, "lip pkg export"): what it shares,
/// and its package file.
/// </summary>
public sealed record ModpackPlan(
    string Id,
    string Version,
    IReadOnlyList<PinnedPackage> Pinned,
    IReadOnlyList<ExportedDirectory> Packs,
    IReadOnlyList<ExportedDirectory> Worlds,
    IReadOnlyList<string> BundledModDirectories,
    IReadOnlyList<ExportedFile> Files,
    IReadOnlyList<ExportedFile> Configs,
    string PackageFile) {
  /// <summary>
  /// The mods, each a bundled mod directory written as an "mcmod" asset; their configuration
  /// files are among Configs.
  /// </summary>
  public IReadOnlyList<ExportedDirectory> Mods { get; init; }

  /// <summary>
  /// The addons that have packs.
  /// </summary>
  public IReadOnlyList<ExportedAddon> Addons { get; init; }

  /// <summary>
  /// The default name of the archive: the last segment of the package id and the version.
  /// </summary>
  public string DefaultFileName => throw null!;

  /// <summary>
  /// How many files of a bundled mod directory the archive holds, its configuration files left
  /// out.
  /// </summary>
  public int FilesIn(string directory) => throw null!;
}

/// <summary>
/// What a workspace operation changed, or, as a dry run, would change. Changes: whether it is
/// anything at all: a package installed or uninstalled, with the directories and the files
/// that takes, or the state file alone. OnlyStateFile: whether it is the state file alone, such
/// as its first writing, an installed package marked otherwise, or another source recorded.
/// OnlySources: whether it is, in the state file, nothing but the sources recorded for
/// installed packages, or the order they are listed in: every package stays at its version,
/// with its files, and explicitly installed or not as it is, as when a package is requested
/// by another source that gives the same package.
/// </summary>
public sealed record OperationResult(
    bool Changes,
    bool OnlyStateFile = false,
    bool OnlySources = false) {
  /// <summary>
  /// Nothing changed, or would.
  /// </summary>
  public static OperationResult Unchanged { get; }

  /// <summary>
  /// Packages changed, or would.
  /// </summary>
  public static OperationResult Changed { get; }
}

/// <summary>
/// The side of a workspace (prot/lip-package.7.scd, "Terms").
/// </summary>
public enum McmodSide {
  Server,
  Client,
}

/// <summary>
/// The environment (side, platform) of a workspace (prot/lip-package.7.scd, "Terms"). Platform is
/// a .NET RID.
/// </summary>
public record LipEnvironment(McmodSide Side, string Platform) {
}

/// <summary>
/// A workspace as lip run reads it (PublicApi.WorkspaceForRun.Read): its absolute root, its state file,
/// null when it has none, and its environment.
/// </summary>
public sealed record RunWorkspace(string Root, LockFile? Lock, LipEnvironment Environment) {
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
}

public static partial class PackageNames {
  public static bool AreEqual(string a, string b) => throw null!;

  /// <summary>
  /// Lowercases ASCII letters only: package ids, identities and mod names are compared ASCII
  /// case-insensitively (prot/lip-package.7.scd, "Terms").
  /// </summary>
  public static string Fold(string name) => throw null!;
}

/// <summary>
/// A pinned package: its identity and the version that the modpack depends on.
/// </summary>
public sealed record PinnedPackage(string Identity, string Version);

/// <summary>
/// A source (prot/lip-package.7.scd, "Sources"): target [ "#" variant ], where a remote repository
/// may be followed by [ "@" ref ] after the variant.
/// </summary>
public partial record Ref {
  // No public constructor.
  internal Ref() => throw null!;

  public RefKind Kind { get; }

  /// <summary>
  /// The location without the variant and the git ref: the URL exactly as written, the module
  /// path of a spec ref, or the absolute file URI of a file ref.
  /// </summary>
  public string Target { get; }

  /// <summary>
  /// The part after the "#", or "" when there is none.
  /// </summary>
  public string Variant { get; }

  /// <summary>
  /// The git ref pinning a spec ref, or null when the spec ref selects by tag version.
  /// </summary>
  public GitRef? GitRef { get; }

  /// <summary>
  /// For file refs, the absolute local path.
  /// </summary>
  public string LocalPath => throw null!;

  /// <summary>
  /// What a variant looks like, for messages.
  /// </summary>
  public const string VariantRule = "a variant is a name, or two names separated by '/', of" + " lowercase letters, digits and '_' (e.g. client or my_variant/sub)";

  /// <summary>
  /// A file ref for an absolute local path.
  /// </summary>
  public static Ref FromFile(string absolutePath, string variant = "") => throw null!;
}

/// <summary>
/// The forms of a source (prot/lip-package.7.scd, "Sources").
/// </summary>
public enum RefKind {
  /// <summary>
  /// "https://..." naming a ZIP archive (a URL).
  /// </summary>
  Url,
  /// <summary>
  /// A Go module path naming a git repository (a remote repository); its version tags are the
  /// versions, unless a ref pins it.
  /// </summary>
  Spec,
  /// <summary>
  /// "file:///..." naming a local ZIP file or a local directory (a local path). Requests have
  /// local paths as the file: URI of their absolute path (prot/lip.1.scd, "Package arguments").
  /// </summary>
  File
}

/// <summary>
/// What lip setup sets up (prot/lip-setup.1.scd): the game version, the build, and the loader:
/// none when Loader is false; otherwise LeviLamina of LoaderVersion, or, when that is null, of the
/// loader for the game that the file of LeviLamina in the catalogue tells. Without a game
/// version, the game is chosen as prot/lip-setup.1.scd, "The game version" defines: the newest
/// game of the build without a loader, otherwise the newest game that the loader is for.
/// </summary>
public sealed record SetupRequest(
    SemVersion? Game,
    GameBuild Build,
    bool Loader,
    SemVersion? LoaderVersion = null);

/// <summary>
/// A version of a remote repository: a version tag "v" + version.
/// </summary>
public record SpecVersion(SemVersion Version, string Tag);

/// <summary>
/// A range (prot/lip-package.7.scd, "Terms"): a string that SemVersionRange.Parse of Semver 3.0.0
/// accepts with its default options, with the matching semantics of that range.
/// </summary>
public class VersionRange : IVersionConstraint {
  // No public constructor.
  internal VersionRange() => throw null!;

  /// <summary>
  /// The range exactly as written.
  /// </summary>
  public string Text { get; }

  public SemVersionRange Range { get; }

  /// <summary>
  /// How a range is written, for messages.
  /// </summary>
  public const string Syntax = "A version range is written like 1.2.3, ~1.2.0," + " ^1.2.0, >=1.2.0 <2.0.0, 1.* or *, with SemVer versions without a leading 'v', and" + " alternatives separated by ||.";

  public static bool TryParse(string s, out VersionRange? range) => throw null!;

  public bool IsSatisfiedBy(SemVersion version) => throw null!;
}

/// <summary>
/// The fake dependencies of "deps" (prot/lip-package.7.scd, "Dependency kinds").
/// </summary>
public static class VirtualDependency {
  /// <summary>
  /// The key that marks the entry of a modpack.
  /// </summary>
  public const string Modpack = "@modpack";

  /// <summary>
  /// The key that marks a prerequisite library; it has no effect on resolution.
  /// </summary>
  public const string Library = "@library";

  /// <summary>
  /// The only value of a defined fake dependency (Modpack, Library).
  /// </summary>
  public const string ModpackRange = "*";

  /// <summary>
  /// Whether a key of "deps" is a fake dependency: it starts with "@" (prot/lip-package.7.scd,
  /// "Dependency kinds"). It names no package.
  /// </summary>
  public static bool Is(string key) => throw null!;

  /// <summary>
  /// Whether a fake dependency is one that prot/ defines (Modpack, Library). Any other is
  /// ignored, whatever its value.
  /// </summary>
  public static bool IsDefined(string key) => throw null!;
}

/// <summary>
/// The files of a ZIP file held in memory. Unlike ArchiveSource, which detects the archive format,
/// this reads the content strictly as ZIP with the same parser ZipValidator checks it with, so the
/// entries that were validated are exactly the entries that are served.
///
/// description names the archive in error messages (e.g. "the download of &lt;URL&gt;");
/// cachedDownload says the content was read from a download in the lip cache, which
/// 'lip cache clean' removes.
/// </summary>
public class ZipSource(
    byte[] content,
    string? description = null,
    bool cachedDownload = false) : ISource {
  public IEnumerable<string> Keys { get => throw null!; }

  public Task<Stream> OpenRead(string key) => throw null!;

  /// <summary>
  /// Extracts the given files now, so that a damaged file or one compressed with a method lip
  /// does not support fails here rather than when it is read.
  /// </summary>
  public Task Prefetch(IEnumerable<string> keys) => throw null!;
}
