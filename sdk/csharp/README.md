# Lip.Sdk

The C# SDK of [lip](https://github.com/LiteLDev/lip): the package format, the catalogue of
levimc.org, `levimc://` links, and the operations on a workspace of a Minecraft Bedrock server or
client, as `lip` carries them out. `lip` itself is built on this SDK.

What the SDK does is what the lip protocol ([`protocol/`](https://github.com/LiteLDev/lip/tree/main/prot))
defines, and the fixtures of [`tests/sdk/conformance/`](https://github.com/LiteLDev/lip/tree/main/conformance)
check it.

```shell
dotnet add package Lip.Sdk
```

The package is for .NET 10. Its assembly is `Lip.Sdk`; each module of `lip-sdk(3)` is the
namespace `Lip.Sdk.<Module>`, such as `Lip.Sdk.Catalog`, with PascalCase names.

## API

[`lip-sdk(3)`](https://github.com/LiteLDev/lip/blob/main/protocol/lip-sdk.3.scd) defines the API of every SDK of lip in neutral terms: its modules,
operations, data types, error codes, progress stages and host interfaces. It is normative; this
file only introduces it, and where the two disagree, `lip-sdk(3)` is right.
[`protocol/sdk/csharp/`](https://github.com/LiteLDev/lip/blob/main/protocol/sdk/csharp) declares the C# spelling of each item.

The C#, Go and Java SDKs have the same capabilities: every item of `lip-sdk(3)` is in all three,
with the same names (in each language's casing), the same data structures and the same effects
on files and the network. lip, or a launcher such as LeviLauncher, could be built on any of
them. A public item that `lip-sdk(3)` does not declare is not part of the API, and may change in
any release.

### Capabilities

The same table is in the README of each SDK. The `lip-sdk(3)` column names each item as
`lip-sdk(3)` does; the last column gives the public name that the C# SDK exports for it.

| Module | Capability | `lip-sdk(3)` | C# |
|---|---|---|---|
| `ids` | Package ids, variants, identities | `ids.isValidId`, `ids.isValidVariant`, `ids.packageKey`, `ids.identity`, `ids.displayId` | `Ids.IsValidId`, `Ids.IsValidVariant`, `Ids.PackageKey`, `Ids.Identity`, `Ids.DisplayId` |
| `ids` | Package specs `id[#variant][@version]` | `ids.parseSpec`, `PackageSpec` | `Ids.ParseSpec`, `PackageSpec` |
| `ids` | Dependency kinds: fake, ignored, short, virtual, normal | `ids.classifyDependency`, `DependencyKey` | `Ids.ClassifyDependency`, `DependencyKey` |
| `ids` | `levimc://` links | `ids.parseLink`, `ids.formatLink`, `ids.isLink`, `ids.linkFromArgs`, `DeepLink.packageArgument`, `DeepLink` | `Ids.ParseLink`, `Ids.FormatLink`, `Ids.IsLink`, `Ids.LinkFromArgs`, `DeepLink.PackageArgument`, `DeepLink` |
| `versions` | SemVer, ranges, prerelease and stable | `versions.parse`, `versions.compare`, `versions.isPrerelease`, `versions.isStable`, `versions.satisfies`, `SemVer` | `Versions.Parse`, `Versions.Compare`, `Versions.IsPrerelease`, `Versions.IsStable`, `Versions.Satisfies`, `SemVer` |
| `versions` | Game versions | `versions.parseGame`, `versions.gameSatisfies`, `versions.gamesEqual`, `GameVersion` | `Versions.ParseGame`, `Versions.GameSatisfies`, `Versions.GamesEqual`, `GameVersion` |
| `catalog` | Client, index, detail, stats, cache with a stale flag | `catalog.open`, `CatalogClient.load`, `CatalogClient.detail`, `CatalogClient.stats`, `CatalogClient`, `CatalogIndex`, `Package`, `Detail` | `Catalog.Open`, `CatalogClient.LoadAsync`, `CatalogClient.DetailAsync`, `CatalogClient.StatsAsync`, `CatalogClient`, `CatalogIndex`, `Package`, `Detail` |
| `catalog` | Search, sorts, facets (tags, featured tags, categories, licence families) | `catalog.search`, `catalog.facets`, `catalog.categories`, `catalog.licenseFamily`, `catalog.sorts`, `catalog.featuredTags`, `Query`, `FeaturedTag` | `Catalog.Search`, `Catalog.Facets`, `Catalog.Categories`, `Catalog.LicenseFamily`, `Catalog.Sorts`, `Catalog.FeaturedTags`, `Query`, `FeaturedTag` |
| `catalog` | Offered variants, legacy client variants | `catalog.offeredVariants`, `catalog.installVariant`, `catalog.legacyClientBase` | `Catalog.OfferedVariants`, `Catalog.InstallVariant`, `Catalog.LegacyClientBase` |
| `catalog` | Compatibility, the loader list | `catalog.fits`, `catalog.runsOn`, `CatalogClient.loaderList`, `LoaderList` | `Catalog.Fits`, `Catalog.RunsOn`, `CatalogClient.LoaderListAsync`, `LoaderList` |
| `catalog` | Game versions of a side and platform | `CatalogClient.gameVersions` | `CatalogClient.GameVersionsAsync` |
| `catalog` | Versions that a file of the catalogue lists (for user interfaces only) | `CatalogClient.versionList` | `CatalogClient.VersionListAsync` |
| `catalog` | Install planner, setup target | `catalog.decide`, `catalog.setupTarget`, `InstallPlan`, `SetupTarget` | `Catalog.Decide`, `Catalog.SetupTarget`, `InstallPlan`, `SetupTarget` |
| `curseforge` | Packages of CurseForge, with the API key the host gives | `curseforge.open`, `CurseForgeClient.packages`, `curseforge.fileVersion`, `curseforge.fileGroups` | `CurseForge.Open`, `CurseForgeClient.PackagesAsync`, `CurseForge.FileVersion`, `CurseForge.FileGroups` |
| `curseforge` | Browsing (pages of 50, at most 10000) | `CurseForgeClient.browse`, `CurseForgeFeed` | `CurseForgeClient.BrowseAsync`, `CurseForgeFeed` |
| `packagefile` | `lip.toml`: parse, serialize, select an entry | `packagefile.parse`, `PackageFile.serialize`, `PackageFile.selectEntry`, `PackageFile`, `Entry` | `PackageFile.Parse`, `PackageFileDocument.Serialize`, `PackageFileDocument.SelectEntry`, `PackageFileDocument`, `Entry` |
| `packagefile` | `state.json`, journal and lock | `packagefile.readState`, `packagefile.stateFileName`, `packagefile.journalFileName`, `packagefile.lockFileName`, `StateFile`, `StateGame` | `PackageFile.ReadState`, `PackageFile.StateFileName`, `PackageFile.JournalFileName`, `PackageFile.LockFileName`, `StateFile`, `StateGame` |
| `packagefile` | `init`, migrating `tooth.json` | `packagefile.init`, `packagefile.migrate` | `PackageFile.InitAsync`, `PackageFile.MigrateAsync` |
| `packagefile` | The editor of a package file | `Draft.check`, `Draft.set`, `Draft.save`, `Draft` | `Draft.Check`, `Draft.Set`, `Draft.Save`, `Draft` |
| `engine` | Plan, install, update, uninstall (dry run, ignore scripts, no dependencies) | `engine.open`, `Engine.plan`, `Engine.install`, `Engine.update`, `Engine.uninstall`, `Engine`, `EngineOptions`, `OperationOptions` | `EngineFactory.Open`, `Engine.PlanAsync`, `Engine.InstallAsync`, `Engine.UpdateAsync`, `Engine.UninstallAsync`, `Engine`, `EngineOptions`, `OperationOptions` |
| `engine` | Workspace setup (`lip setup`) | `Engine.planSetup`, `Engine.setup`, `SetupRequest`, `SetupPlan` | `Engine.PlanSetupAsync`, `Engine.SetupAsync`, `SetupRequest`, `SetupPlan` |
| `engine` | Installed packages (explicit, implicit), the game | `Engine.list`, `Engine.packages`, `Engine.game` | `Engine.ListAsync`, `Engine.PackagesAsync`, `Engine.GameAsync` |
| `engine` | Recovery | `Engine.hasJournal`, `Engine.recover` | `Engine.HasJournalAsync`, `Engine.RecoverAsync` |
| `engine` | Adoption and local content (`<workspace>/.lip/local/<sha256>`) | `Engine.adopt`, `engine.readLocal`, `Engine.store`, `Engine.importLocalMod`, `Engine.releaseLocalMod` | `Engine.AdoptAsync`, `EngineFactory.ReadLocalAsync`, `Engine.StoreAsync`, `Engine.ImportLocalModAsync`, `Engine.ReleaseLocalModAsync` |
| `engine` | Mod folders | `Engine.importModFolder`, `Engine.releaseModFolder` | `Engine.ImportModFolderAsync`, `Engine.ReleaseModFolderAsync` |
| `engine` | Cache | `Engine.cacheClean`, `Engine.cacheSize` | `Engine.CacheCleanAsync`, `Engine.CacheSizeAsync` |
| `engine` | Hook confirmation | `HookConfirmation` | `Host.HookConfirmation` |
| `config` | The configuration of both scopes, which the host stores | `config.open`, `ConfigStore.get`, `ConfigStore.list`, `ConfigStore.set`, `ConfigStore.delete`, `Scope`, `config.language`, `config.runHooks`, `config.restart`, `config.githubProxy` | `Config.Open`, `ConfigStore.GetAsync`, `ConfigStore.ListAsync`, `ConfigStore.SetAsync`, `ConfigStore.DeleteAsync`, `Scope`, `Config.Language`, `Config.RunHooks`, `Config.Restart`, `Config.GithubProxy` |
| `config` | GitHub proxy | `config.normalizeGithubProxy`, `config.isValidGithubProxy`, `config.describeGithubProxy`, `config.effectiveGithubProxy`, `config.rewrite`, `config.probe` | `Config.NormalizeGithubProxy`, `Config.IsValidGithubProxy`, `Config.DescribeGithubProxy`, `Config.EffectiveGithubProxy`, `Config.Rewrite`, `Config.ProbeAsync` |
| `config` | Region and the proxy of environment variables (pure) | `config.isMainlandChina`, `config.proxyFromEnvironment` | `Config.IsMainlandChina`, `Config.ProxyFromEnvironment` |
| `modconfig` | Configuration files of mods | `modconfig.files`, `modconfig.read`, `modconfig.check`, `modconfig.save`, `SchemaSource`, `Report` | `ModConfig.Files`, `ModConfig.ReadAsync`, `ModConfig.CheckAsync`, `ModConfig.SaveAsync`, `SchemaSource`, `Report` |
| `modconfig` | Their editor | `ConfigEditor.set`, `ConfigEditor.addMember`, `ConfigEditor.addElement`, `ConfigEditor.remove`, `ConfigEditor.isReadOnly` | `ConfigEditor.Set`, `ConfigEditor.AddMember`, `ConfigEditor.AddElement`, `ConfigEditor.Remove`, `ConfigEditor.IsReadOnly` |
| `serverfiles` | `server.properties`, typed properties | `serverfiles.parseProperties`, `ServerProperties.get`, `ServerProperties.set`, `ServerProperties.serialize`, `serverfiles.properties` | `ServerFiles.ParseProperties`, `ServerProperties.Get`, `ServerProperties.Set`, `ServerProperties.Serialize`, `ServerFiles.Properties` |
| `serverfiles` | `allowlist.json`, `permissions.json` (text edits) | `serverfiles.addPlayer`, `serverfiles.removePlayer`, `Player` | `ServerFiles.AddPlayer`, `ServerFiles.RemovePlayer`, `Player` |
| `modpack` | Modpacks (kinds `mod`, `behaviorPack`, `resourcePack`, `skinPack`, `world`, `config`, `file`) | `modpack.plan`, `ModpackPlan.manifest`, `ModpackPlan.write`, `ModpackPlan`, `Kind` | `Modpack.PlanAsync`, `ModpackPlan.Manifest`, `ModpackPlan.WriteAsync`, `ModpackPlan`, `Kind` |
| `modorder` | Load order of mods (`mods/.load_order.json`) | `modorder.compute`, `modorder.write`, `modorder.load`, `modorder.legacyPreferred` | `ModOrder.ComputeAsync`, `ModOrder.WriteAsync`, `ModOrder.LoadAsync`, `ModOrder.LegacyPreferred` |
| `sources` | Archive sources (directory, zip) | `sources.directory`, `sources.zip`, `ArchiveSource` | `Sources.Directory`, `Sources.Zip`, `IArchiveSource` |
| `sources` | Git remote (User-Agent `git/2.0 (<appName>)`), in-memory object cache | `GitRemote.listRefs`, `GitRemote.listTree`, `GitRemote.fetchBlobs`, `GitRemote`, `ObjectCache` | `GitRemote.ListRefsAsync`, `GitRemote.ListTreeAsync`, `GitRemote.FetchBlobsAsync`, `GitRemote`, `ObjectCache` |
| `host` | Host interfaces (below) | `Host`, `GameProvider`, `CommandRunner`, `Reporter`, `Confirmer`, `ConfigProvider`, `Environment`, `Unattended` | `HostServices`, `IGameProvider`, `ICommandRunner`, `IReporter`, `IConfirmer`, `IConfigProvider`, `IEnvironment`, `Unattended` |
| every module | Errors (`ERR_*` codes) | `Error` | `LipException`, `ErrorCodes` |
| every module | Progress | `Progress` | `Progress` |

### Common contracts

- **Errors** are thrown as `LipException`, whose `Code` is the code. The codes, `ERR_*`, are one table in `lip-sdk(3)`, "Errors", the
  same in every SDK; a host maps them to its own texts and must not match the text of a message.
  A failure of the host's own interfaces keeps the code or the error that the host gave.
- **Progress** is one record, `Progress {id, stage, package, unit, current, total, done}`,
  reported to the host's `IReporter`. Its stages are `task`, `resolve`, `git_fetch`, `download`,
  `extract`, `place`, `scripts`, `remove` and `cache_clean`; its units `packages`, `objects`,
  `blobs`, `bytes`, `files` and `commands`. A `total` of 0 means unknown.
- **Cancellation**: every I/O operation has a name that ends in `Async` and a final `CancellationToken`. A cancelled operation fails with
  `ERR_PKG_TASK_CANCELLED`; a workspace operation that is cancelled while it changes the
  workspace is undone ([`lip-workspace(7)`](https://github.com/LiteLDev/lip/blob/main/protocol/lip-workspace.7.scd), "Atomicity").

## Dependency kinds

Each key of the `deps` of an entry, with its value, is classified by the first of these rules that
applies ([`lip-package(7)`](https://github.com/LiteLDev/lip/blob/main/protocol/lip-package.7.scd), "Dependency kinds"); `Ids.ClassifyDependency`
does it:

| Kind | Key | Meaning |
|---|---|---|
| Fake | `@modpack` or `@library`, compared case-sensitively, with the value `"*"` | Names nothing and is never resolved. `@modpack` marks the entry as that of a modpack; `@library` marks the package as a library, which a client of the catalogue or a launcher may show as such, and changes nothing else. Either with another value is not valid. |
| Ignored | any other key that starts with `@`, whatever its value, such as `@foo` or `@Modpack` | Names nothing, is never resolved, and is ignored. |
| Short | a key whose location (the part before `#`) has no `/`, such as `LeviLamina` | Stands for `github.com/LiteLDev/<key>`, its variant kept, which these rules classify again. |
| Virtual | `github.com/LiteLDev/minecraft`, the canonical name, or `github.com/LiteLDev/bds`, a legacy alias read as `minecraft` with the same variant | The game of the workspace, never read from a repository. Its variant, the build hint, is `""`, `windows` or `linux`; an entry of the client takes only `""`. `bds#linux` is `minecraft#linux`; its `canonical` form is `github.com/LiteLDev/minecraft[#<variant>]`. |
| Normal | anything else: `<id>` or `<id>#<variant>` | Depends on the packages of that remote repository source. |

By a transitional rule, every entry of LeviLamina, CrashLogger, bedrock-runtime-data, PeEditor and
PreLoader (`github.com/LiteLDev/...`) is read as if it had `"@library" = "*"`.

A program that writes a game dependency, or a game request, writes `github.com/LiteLDev/minecraft`,
with `#windows` or `#linux` when it names a build, and reads `github.com/LiteLDev/bds` as well. A
modpack that `lip pkg export` writes depends on `github.com/LiteLDev/minecraft`, or on
`github.com/LiteLDev/minecraft#linux` when the build hint of the game of the workspace is `linux`
([`lip-pkg(1)`](https://github.com/LiteLDev/lip/blob/main/protocol/lip-pkg.1.scd), "lip pkg export").

## The game

The game is not a package: an engine resolves only normal dependencies, and asks the host for the
virtual ones. When an installation or an update needs a game that the workspace does not have, the
SDK asks `IConfirmer.ConfirmGameAsync` with the game the workspace has, or none, and the game it needs. When the host
agrees, the SDK calls `IGameProvider.InstallAsync` before the operation starts to change the workspace; otherwise
the operation fails with `ERR_PKG_GAME_VERSION_UNSUPPORTED` and changes nothing. Installing the game
is not part of the atomicity of the operation: when the operation fails after the game was
installed, the new game stays, and the state file records it. No operation removes the game:
uninstalling packages, all of them included, leaves the game, its files and its record
([`lip-workspace(7)`](https://github.com/LiteLDev/lip/blob/main/protocol/lip-workspace.7.scd), "The game").

## Game versions

The server and the client name their versions by one rule
([`lip-package(7)`](https://github.com/LiteLDev/lip/blob/main/protocol/lip-package.7.scd), "Game versions"), which `Versions.ParseGame`
applies. `CatalogClient.GameVersionsAsync` gives the builds of the game of a side for a platform, from levimc.org:
for the server the builds list, for the client the versions of the client.

## Version lists

- **The game**, `github.com/LiteLDev/minecraft` and `github.com/LiteLDev/bds`, is the only thing
  whose versions come from levimc.org: those of its builds. No program reads a repository of it.
- **Every other package** has the versions of its source: of a remote repository, its version
  tags; of a project of CurseForge, its files. So it is for the packages of `github.com/LiteLDev/`
  too, LeviLamina included: no package id has a rule of its own.
- `CatalogClient.VersionListAsync` gives the versions that the file of a mod in the catalogue lists. It is a read
  for a user interface, not a rule of resolution.

## Host interfaces

The SDK is the platform-neutral part of lip: it computes no directory of the system, reads no
environment variable, setting, registry or file of the system, runs no program and starts no
process. It asks its host, which implements these interfaces; they are the same in the three SDKs
([`lip-sdk(3)`](https://github.com/LiteLDev/lip/blob/main/protocol/lip-sdk.3.scd), "Host interfaces"):

| Interface | Members | Is |
|---|---|---|
| `IGameProvider` | `InstalledAsync(workspace, cancellationToken) → GameVersion?`; `InstallAsync(workspace, version, build, progress, cancellationToken)` | The game of a workspace: which one it has, and installing it or upgrading it, `build` being the build hint (`""`, `windows` or `linux`). There is no member to uninstall the game. lip provides the server; a launcher, the client. |
| `ICommandRunner` | `RunAsync(directory, command, environment, output, cancellationToken) → int` | Running a hook command in a workspace; lip runs it with `sh`, `cmd` or Wine. |
| `IReporter` | `Info`, `Success`, `Warning`, `Error`, `Progress` | Messages for people, and progress. It must be safe to call from several threads. |
| `IConfirmer` | `ConfirmHooksAsync(packages, cancellationToken) → bool`; `ConfirmGameAsync(GameVersion? current, GameVersion wanted, cancellationToken) → bool` | Whether the user lets the hook commands of packages run, and whether the game of the workspace, or none, may be replaced by the game the operation needs. |
| `IConfigProvider` | `GetAsync(workspace, key, cancellationToken) → string?`; `ListAsync(workspace, cancellationToken) → IReadOnlyDictionary<string, string>`; `SetAsync(workspace, key, value, cancellationToken)`; `DeleteAsync(workspace, key, cancellationToken)` | The configuration as the host stores it: of the user when `workspace` is null, otherwise of that workspace. The SDK checks keys and values and uses no configuration file. lip keeps it in `config.toml`. |
| `IEnvironment` | `AppName`, `UserAgent`, `Platform`, `CacheDir`, `DataDir`, `StateDir`, `TimeZone`, `Locales`, `ProxyFor`, `GetEnv`, `Transport` (an `HttpMessageHandler`) | What the SDK knows of the system: the name of the host, its User-Agent and platform, the directories, the time zone and locales, the proxy of the system, the environment variables, and the HTTP transport of every request. |

A host that can ask nobody answers `confirmGame` with `false`, unless the user accepted the license
of the game beforehand (as `--accept-eula` does for lip), and `confirmHooks` as its setting to assume
yes says. `Unattended` is the ready-made confirmer of such a host: it answers `confirmGame` with
`false` and `confirmHooks` with `true`.

Of the effects in [`protocol/effects.yaml`](https://github.com/LiteLDev/lip/blob/main/protocol/effects.yaml), an SDK uses only those that are
not marked `host (lip)`, and those only through its host. It never reads a git repository of
`github.com/LiteLDev/minecraft` or `github.com/LiteLDev/bds`.

## CurseForge

The SDK has no CurseForge API key of its own. A host that installs packages of CurseForge, or
browses its projects, gives its key to the `curseforge` module; without one, reading CurseForge
fails. Only the build of `lip` has a key; the NuGet package has none.

## Versioning

The SDK has the version of `lip` that it is released with: `Lip.Sdk` X.Y.Z is the SDK of `lip`
X.Y.Z, released from the same tag `vX.Y.Z`, and the Go and Java SDKs of the same version are of
the same release. The protocol of a version is the `protocol/` of its tag. A release changes the
behaviour of the SDK only as the protocol, and its own release notes, say.

## Tests

From the root of the repository:

```shell
dotnet test sdk/csharp/tests/Lip.Sdk.Tests
dotnet test sdk/csharp/tests/Lip.Sdk.RegressionTests
```

The tests read the fixtures of `tests/sdk/conformance/`.

## License

The SDK is licensed under the GNU Lesser General Public License, version 3 only
(`LGPL-3.0-only`): [`COPYING.LESSER`](https://github.com/LiteLDev/lip/blob/main/COPYING.LESSER),
which adds its terms to those of the GNU General Public License, version 3,
[`COPYING`](https://github.com/LiteLDev/lip/blob/main/COPYING). The `lip` command-line program
remains under the GPL-3.0.
