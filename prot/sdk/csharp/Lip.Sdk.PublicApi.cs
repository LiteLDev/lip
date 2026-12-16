// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.PublicApi.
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
using Lip.Sdk.Mcmod.Lock;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Services;
using System.IO.Abstractions;
using System.Text.Json.Nodes;
using System.Text.Json;
using System.Text;

namespace Lip.Sdk.PublicApi;

/// <summary>
/// The commands of lip (prot/lip.1.scd) over the services that carry them out.
/// </summary>
public sealed class LipClient {
  // No public constructor.
  internal LipClient() => throw null!;

  /// <summary>
  /// The file system that the commands read and write.
  /// </summary>
  public IFileSystem FileSystem => throw null!;

  /// <summary>
  /// What the commands ask the user and tell them.
  /// </summary>
  public IUserInteraction UserInteraction => throw null!;

  public static LipClient Create(IUserInteraction userInteraction) => throw null!;

  /// <summary>
  /// As above, with workspace, an absolute path, as the workspace root when it is given: the
  /// workspace that the interface selected (prot/lip-tui.1.scd, "Workspaces").
  /// </summary>
  public static LipClient Create(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      Func<Stream>? hookOutput,
      string? workspace) => throw null!;

  /// <summary>
  /// As above, with the host that installs the game (Host.IGameProvider; prot/lip-package.7.scd,
  /// "The game") and that lets an operation install or change it (Host.IConfirmer); without
  /// either, an operation that would install or change the game fails.
  /// </summary>
  public static LipClient Create(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      Func<Stream>? hookOutput,
      string? workspace,
      Host.IGameProvider? gameProvider,
      Host.IConfirmer? confirmer) => throw null!;

  public Task CacheClean() => throw null!;

  /// <summary>
  /// How many bytes the regular files of the cache directory (prot/lip-userspace.7.scd,
  /// "Cache") hold; 0 when it does not exist.
  /// </summary>
  public long CacheSize() => throw null!;

  /// <summary>
  /// The packages of the state file that lip install (or, with update, lip update) of packages
  /// would write, the game among them, in installation order, as their dry run computes it
  /// (prot/lip-sdk.3.scd, "engine", plan). Fails as the dry run would.
  /// </summary>
  public Task<IReadOnlyList<InstalledPackage>> Plan(
      bool update,
      IEnumerable<string> packages,
      CancellationToken cancellationToken = default,
      OperationSession? session = null) => throw null!;

  /// <summary>
  /// Whether an interrupted operation left its journal in the workspace
  /// (prot/lip-workspace.7.scd, "Carrying out an operation").
  /// </summary>
  public Task<bool> HasJournal() => throw null!;

  /// <summary>
  /// Takes the workspace lock and finishes or undoes what an interrupted operation left in the
  /// journal, as every operation does first; returns whether there was such an operation.
  /// </summary>
  public Task<bool> Recover(CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Adopts the content of the workspace that no package owns (prot/lip-workspace.7.scd,
  /// "Adoption"), writing the state file when it adopts something; returns the identities of
  /// the packages adopted.
  /// </summary>
  public Task<IReadOnlyList<string>> Adopt(CancellationToken cancellationToken = default) =>
      throw null!;

  /// <summary>
  /// Copies directory into mods/&lt;folder&gt; as a mod that the user put there, in one
  /// transaction, after dropping the record of the content package that owned the folder, if
  /// any; a file that exists is replaced only when replace says so for its path relative to
  /// directory. Returns false, changing nothing, when folder is not the name of a folder or is
  /// owned by another package, or by more than one.
  /// </summary>
  public Task<bool> ImportLocalMod(
      string folder,
      string directory,
      Func<string, bool> replace,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Drops the record of the content package that owns mods/&lt;folder&gt;, if any, keeping its
  /// files. Returns false, changing nothing, when folder is not the name of a folder or is owned
  /// by another package, or by more than one.
  /// </summary>
  public Task<bool> ReleaseLocalMod(string folder, CancellationToken cancellationToken = default) =>
      throw null!;

  /// <summary>
  /// lip config delete (prot/lip-config.1.scd); workspace is --workspace.
  /// </summary>
  public Task ConfigDelete(string key, bool workspace = false) => throw null!;

  /// <summary>
  /// lip config get: the value of the key, or null when it has none.
  /// </summary>
  public Task<string?> ConfigGet(string key, bool workspace = false) => throw null!;

  /// <summary>
  /// lip config list: every key of the scope with its value, null when it has none.
  /// </summary>
  public Task<IDictionary<string, string?>> ConfigList(bool workspace = false) => throw null!;

  /// <summary>
  /// lip config set; the value may be empty.
  /// </summary>
  public Task ConfigSet(string key, string value, bool workspace = false) => throw null!;

  /// <summary>
  /// Writes a lip.toml with one entry for the server on win-x64 (prot/lip-pkg.1.scd,
  /// "lip pkg init"), asking
  /// the user for its package id. Fails when lip.toml exists, or when the user cannot be asked.
  /// </summary>
  public Task Init() => throw null!;

  /// <summary>
  /// lip install (prot/lip-install.1.scd). acceptEula: --accept-eula, for an install carried out
  /// as a setup; confirmed: the user confirmed the plan that its dry run showed (the interface).
  /// session: the session of the command (OperationSession), if it has one.
  /// acceptRosettaLicense: --accept-rosetta-license. noDependencies: install the packages alone,
  /// without their dependencies. Returns what the install changed, or, as a dry run, would
  /// change.
  /// </summary>
  public Task<OperationResult> Install(
      IEnumerable<string> packages,
      bool dryRun,
      CancellationToken cancellationToken = default,
      bool acceptEula = false,
      bool confirmed = false,
      OperationSession? session = null,
      bool acceptRosettaLicense = false,
      bool noHooks = false,
      bool assumeYes = false,
      bool noDependencies = false) => throw null!;

  /// <summary>
  /// lip setup (prot/lip-setup.1.scd). acceptEula: --accept-eula; confirmed: the user confirmed
  /// the plan that its dry run showed (the interface). session: the session of the command, if
  /// it has one. acceptRosettaLicense: --accept-rosetta-license. Returns what the setup changed,
  /// or, as a dry run, would change.
  /// </summary>
  public Task<OperationResult> Setup(
      SetupRequest request,
      bool dryRun,
      CancellationToken cancellationToken = default,
      bool acceptEula = false,
      bool confirmed = false,
      OperationSession? session = null,
      bool acceptRosettaLicense = false,
      bool noHooks = false,
      bool assumeYes = false) => throw null!;

  /// <summary>
  /// The versions of the game that the interface offers for a server setup (prot/lip-tui.1.scd,
  /// "Server setup"). With a session, the builds list is read once in it.
  /// </summary>
  public Task<IReadOnlyList<GameVersion>> GameVersions(
      OperationSession? session = null) => throw null!;

  /// <summary>
  /// The versions of LeviLamina that fit a game version (prot/lip-tui.1.scd, "Server setup"):
  /// the versions of LeviLamina for it that the file of LeviLamina in the catalogue tells,
  /// those that are not prereleases first, each from the newest. Throws
  /// Catalog.CatalogUnavailableException when that file cannot be read.
  /// </summary>
  public Task<IReadOnlyList<Semver.SemVersion>> LoaderVersions(
      Semver.SemVersion game,
      CancellationToken cancellationToken = default,
      OperationSession? session = null) => throw null!;

  /// <summary>
  /// The versions of a package id: of the version tags of its repository, or of the server
  /// (prot/lip-package.7.scd, "Resolution"), read as a dry run reads them.
  /// </summary>
  public Task<IReadOnlyList<Semver.SemVersion>> PackageVersions(string id) => throw null!;

  /// <summary>
  /// The value of github_proxy: a URI, "" (GitHub is reached directly), or null when it is not
  /// configured (prot/config.toml.5.scd, "User configuration"), read without writing a file.
  /// </summary>
  public Task<string?> GithubProxy() => throw null!;

  /// <summary>
  /// The GitHub proxy that the commands use (prot/config.toml.5.scd, "User configuration" and
  /// "Region"): github_proxy, or the automatic proxy when it is not configured; null or "" when
  /// GitHub is reached directly. Reading it migrates liprc.json as a command that is not a dry
  /// run does (prot/lip-compatibility.7.scd, "liprc.json").
  /// </summary>
  public Task<string?> EffectiveGithubProxy() => throw null!;

  /// <summary>
  /// The automatic proxy when the user is in mainland China, or null: the proxy that lip uses
  /// when github_proxy is not configured (prot/config.toml.5.scd, "Region").
  /// </summary>
  public string? AutomaticGithubProxy() => throw null!;

  /// <summary>
  /// The value of language: en, zh-Hans or zh-Hant, or null when it has no value
  /// (prot/config.toml.5.scd, "User configuration"), read without writing a file.
  /// </summary>
  public Task<string?> Language() => throw null!;

  /// <summary>
  /// Installed packages as "identity@version": explicitly installed ones and dependency packages,
  /// in installation order (prot/lip-list.1.scd).
  /// </summary>
  public Task<(IEnumerable<string> ExplicitInstalled, IEnumerable<string> ImplicitInstalled)> List() => throw null!;

  /// <summary>
  /// The installed packages, in installation order (prot/lip-list.1.scd).
  /// </summary>
  public Task<IReadOnlyList<InstalledPackage>> ListPackages() => throw null!;

  /// <summary>
  /// The installed mods and their configuration files (prot/lip-tui.1.scd, "Configuration").
  /// </summary>
  public Task<IReadOnlyList<ModConfig>> ListModConfigs() => throw null!;

  /// <summary>
  /// The text of a configuration file of the workspace, at a '/'-separated path relative to it,
  /// or null when it does not exist (prot/lip-tui.1.scd, "Configuration").
  /// </summary>
  public Task<string?> ReadConfigFile(string path) => throw null!;

  /// <summary>
  /// Reads the body of an https URL that a schema reference names; replaceable by tests.
  /// </summary>
  public Func<string, CancellationToken, Task<byte[]>> GetSchema { get; set; }

  /// <summary>
  /// The schema of a configuration file of a mod, at a '/'-separated path relative to the
  /// workspace, whose text and value are given; null when it has none (prot/lip-tui.1.scd,
  /// "Schemas"). Throws ConfigSchemaException.
  /// </summary>
  public Task<ConfigSchema?> LoadConfigSchema(
      string path,
      string text,
      JsonNode value) => throw null!;

  /// <summary>
  /// Writes a configuration file of the workspace atomically (prot/lip-protocol.7.scd, "Files").
  /// </summary>
  public Task WriteConfigFile(string path, string text) => throw null!;

  /// <summary>
  /// What lip pkg export would share of the workspace with the options (prot/lip-pkg.1.scd,
  /// "lip pkg export"), without writing anything or telling the user. Throws as ExportModpack
  /// does when the workspace cannot be exported or an option is not valid.
  /// </summary>
  public Task<ModpackPlan> PlanModpack(ModpackOptions options) => throw null!;

  /// <summary>
  /// lip pkg export (prot/lip-pkg.1.scd, "lip pkg export"): writes messages naming what the
  /// modpack archive of the workspace shares, and, unless dryRun, writes the archive to file, a
  /// path relative to the workspace, or by default its default name there. Returns the absolute
  /// path of the archive.
  /// </summary>
  public Task<string> ExportModpack(
      ModpackOptions options,
      string? file,
      bool dryRun) => throw null!;

  /// <summary>
  /// Migrates the tooth.json of format 1, 2 or 3 in the current directory to a lip.toml
  /// (RepositoryMigrator, prot/lip-compatibility.7.scd, "lip pkg migrate"), asking the user for
  /// missing values. Everything dropped or converted with another meaning is reported as a warning.
  /// </summary>
  public Task Migrate() => throw null!;

  /// <summary>
  /// Runs the server of the workspace (prot/lip-run.1.scd) for the current invocation
  /// (Invocation) and returns its exit code. The server reads what lip reads from input; it is
  /// asked to stop when the invocation receives SIGINT, SIGTERM or SIGHUP, or on Windows a console
  /// control signal, none of which then ends lip, or when it is abandoned. inputIsConsole: input is
  /// an interactive Windows console. acceptRosettaLicense: --accept-rosetta-license.
  /// </summary>
  public Task<int> Run(
      Stream input,
      bool inputIsConsole,
      bool acceptRosettaLicense = false) => throw null!;

  /// <summary>
  /// Runs the server as Run does, started by starter and asked to stop through listen: for the
  /// interface (prot/lip-tui.1.scd, "Server"), which reads the output of the server itself.
  /// </summary>
  public Task<int> Run(
      Stream input,
      StopListener listen,
      IProgramStarter starter,
      ServerRunOptions? options = null) => throw null!;

  /// <summary>
  /// lip uninstall (prot/lip-uninstall.1.scd). session: the session of the command, if it
  /// has one. acceptRosettaLicense: --accept-rosetta-license. Returns what the uninstall
  /// changed, or, as a dry run, would change.
  /// </summary>
  public Task<OperationResult> Uninstall(
      IEnumerable<string> packages,
      bool dryRun,
      CancellationToken cancellationToken = default,
      OperationSession? session = null,
      bool acceptRosettaLicense = false,
      bool noHooks = false,
      bool assumeYes = false,
      bool confirmed = false,
      bool noDependencies = false) => throw null!;

  /// <summary>
  /// Updates the given packages to the requested (or newest) version; without packages, every
  /// explicitly installed package. session: the session of the command, if it has one.
  /// acceptRosettaLicense: --accept-rosetta-license. Returns what the update changed, or, as a
  /// dry run, would change.
  /// </summary>
  public Task<OperationResult> Update(
      IEnumerable<string> packages,
      bool dryRun,
      CancellationToken cancellationToken = default,
      OperationSession? session = null,
      bool acceptRosettaLicense = false,
      bool noHooks = false,
      bool assumeYes = false,
      bool confirmed = false) => throw null!;

  /// <summary>
  /// Updates every mod that the user installed, each to the highest version that fits, or as
  /// its branch, tag, commit, URL or local path is now (McmodService.UpdateMods): what the
  /// interface means by updating all. session: the session of the command, if it has one.
  /// </summary>
  public Task<OperationResult> UpdateMods(
      bool dryRun,
      CancellationToken cancellationToken = default,
      OperationSession? session = null,
      bool confirmed = false) => throw null!;
}

/// <summary>
/// What the commands of one flow share of the network: a dry run and the command that carries
/// out its plan, with what was read before them, such as the versions that the user chose
/// from (prot/lip-tui.1.scd, "Commands"). The caller makes one, and gives it to each of them.
///
/// A command with a session reads of the network only what no command of the session read
/// before it: the version tags and the refs of the remote repositories, the files of their
/// commits, their package files, and the builds list of the server. A URL that lip update
/// downloads again is downloaded again once in the session. Everything else is of
/// each command: it takes the workspace lock, recovers, reads the state file and the
/// configuration, and solves, as it does without a session.
///
/// A session is for commands that come one after another: let go of the session with the flow.
/// </summary>
public sealed class OperationSession {
}
