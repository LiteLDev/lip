# Lip.Sdk

The C# SDK of [lip](https://github.com/LiteLDev/lip): the package format, the catalogue of
levimc.org, `levimc://` links, and the operations on a workspace of a Minecraft Bedrock server or
client, as `lip` carries them out. `lip` itself is built on this SDK.

What the SDK does is what the lip protocol ([`prot/`](https://github.com/LiteLDev/lip/tree/main/prot))
defines, and the fixtures of [`conformance/`](https://github.com/LiteLDev/lip/tree/main/conformance)
check it.

```shell
dotnet add package Lip.Sdk
```

The package is for .NET 10. Its assembly is `Lip.Sdk`; each module of `lip-sdk(3)` is the
namespace `Lip.Sdk.<Module>`, such as `Lip.Sdk.Catalog`, with PascalCase names.

## API

[`lip-sdk(3)`](https://github.com/LiteLDev/lip/blob/main/prot/lip-sdk.3.scd) defines the API of every SDK of lip in neutral terms: its modules,
operations, data types, error codes, progress stages and host interfaces. It is normative; this
file only introduces it, and where the two disagree, `lip-sdk(3)` is right.
[`prot/sdk/csharp/`](https://github.com/LiteLDev/lip/blob/main/prot/sdk/csharp) declares the C# spelling of each item.

The C#, Go and Java SDKs have the same capabilities: every item of `lip-sdk(3)` is in all three,
with the same names (in each language's casing), the same data structures and the same effects
on files and the network. lip, or a launcher such as LeviLauncher, could be built on any of
them. A public item that `lip-sdk(3)` does not declare is not part of the API, and may change in
any release.

### Capabilities

The same table is in the README of each SDK; the last column is the C# spelling.

| Module | Capability | `lip-sdk(3)` | C# |
|---|---|---|---|
| `ids` | Package ids, variants, identities | `ids.isValidId`, `ids.isValidVariant`, `ids.packageKey`, `ids.identity`, `ids.displayId` | `Ids.IsValidId`, `Ids.IsValidVariant`, `Ids.PackageKey`, `Ids.Identity`, `Ids.DisplayId` |
| `ids` | Package specs `id[#variant][@version]` | `ids.parseSpec`, `PackageSpec` | `Ids.ParseSpec`, `PackageSpec` |
| `ids` | Dependency kinds: fake, short, virtual, normal | `ids.classifyDependency`, `DependencyKey` | `Ids.ClassifyDependency`, `DependencyKey` |
| `ids` | `levimc://` links | `ids.parseLink`, `ids.formatLink`, `ids.isLink`, `ids.linkFromArgs`, `DeepLink.packageArgument`, `DeepLink` | `Ids.ParseLink`, `Ids.FormatLink`, `Ids.IsLink`, `Ids.LinkFromArgs`, `DeepLink.PackageArgument`, `DeepLink` |
| `versions` | SemVer, ranges, prerelease and stable | `versions.parse`, `versions.compare`, `versions.isPrerelease`, `versions.isStable`, `versions.satisfies`, `SemVer` | `Versions.Parse`, `Versions.Compare`, `Versions.IsPrerelease`, `Versions.IsStable`, `Versions.Satisfies`, `SemVer` |
| `versions` | Game versions | `versions.parseGame`, `versions.gameSatisfies`, `versions.gamesEqual`, `GameVersion` | `Versions.ParseGame`, `Versions.GameSatisfies`, `Versions.GamesEqual`, `GameVersion` |
| `catalog` | Client, index, detail, stats, cache with a stale flag | `catalog.open`, `CatalogClient.load`, `CatalogClient.detail`, `CatalogClient.stats`, `CatalogClient`, `CatalogIndex`, `Package`, `Detail` | `Catalog.Open`, `CatalogClient.LoadAsync`, `CatalogClient.DetailAsync`, `CatalogClient.StatsAsync`, `CatalogClient`, `CatalogIndex`, `Package`, `Detail` |
| `catalog` | Search, sorts, facets (tags, featured tags, categories, licence families) | `catalog.search`, `catalog.facets`, `catalog.categories`, `catalog.licenseFamily`, `catalog.sorts`, `catalog.featuredTags`, `Query`, `FeaturedTag` | `Catalog.Search`, `Catalog.Facets`, `Catalog.Categories`, `Catalog.LicenseFamily`, `Catalog.Sorts`, `Catalog.FeaturedTags`, `Query`, `FeaturedTag` |
| `catalog` | Offered variants, legacy client variants | `catalog.offeredVariants`, `catalog.installVariant`, `catalog.legacyClientBase` | `Catalog.OfferedVariants`, `Catalog.InstallVariant`, `Catalog.LegacyClientBase` |
| `catalog` | Compatibility, the loader list | `catalog.fits`, `catalog.runsOn`, `CatalogClient.loaderList`, `LoaderList` | `Catalog.Fits`, `Catalog.RunsOn`, `CatalogClient.LoaderListAsync`, `LoaderList` |
| `catalog` | Game versions of a side and platform | `CatalogClient.gameVersions` | `CatalogClient.GameVersionsAsync` |
| `catalog` | Versions a catalogue file lists (for user interfaces only) | `CatalogClient.versionList` | `CatalogClient.VersionListAsync` |
| `catalog` | Install planner, setup target | `catalog.decide`, `catalog.setupTarget`, `InstallPlan`, `SetupTarget` | `Catalog.Decide`, `Catalog.SetupTarget`, `InstallPlan`, `SetupTarget` |
| `curseforge` | Packages of CurseForge, with the API key the host gives | `curseforge.open`, `CurseForgeClient.packages`, `curseforge.fileVersion`, `curseforge.fileGroups` | `CurseForge.Open`, `CurseForgeClient.PackagesAsync`, `CurseForge.FileVersion`, `CurseForge.FileGroups` |
| `curseforge` | Browsing (pages of 50, at most 10000) | `CurseForgeClient.browse`, `CurseForgeFeed` | `CurseForgeClient.BrowseAsync`, `CurseForgeFeed` |
| `packagefile` | `lip.toml`: parse, serialize, select an entry | `packagefile.parse`, `PackageFile.serialize`, `PackageFile.selectEntry`, `PackageFile`, `Entry` | `PackageFile.Parse`, `PackageFile.Serialize`, `PackageFile.SelectEntry`, `PackageFile`, `Entry` |
| `packagefile` | `state.json`, journal and lock | `packagefile.readState`, `packagefile.stateFileName`, `packagefile.journalFileName`, `packagefile.lockFileName`, `StateFile`, `StateGame` | `PackageFile.ReadState`, `PackageFile.StateFileName`, `PackageFile.JournalFileName`, `PackageFile.LockFileName`, `StateFile`, `StateGame` |
| `packagefile` | `init`, migrating `tooth.json` | `packagefile.init`, `packagefile.migrate` | `PackageFile.InitAsync`, `PackageFile.MigrateAsync` |
| `packagefile` | The editor of a package file | `Draft.check`, `Draft.set`, `Draft.save`, `Draft` | `Draft.Check`, `Draft.Set`, `Draft.Save`, `Draft` |
| `engine` | Plan, install, update, uninstall (dry run, ignore scripts, no dependencies, may change the game) | `engine.open`, `Engine.plan`, `Engine.install`, `Engine.update`, `Engine.uninstall`, `OperationOptions` | `Engine.Open`, `Engine.PlanAsync`, `Engine.InstallAsync`, `Engine.UpdateAsync`, `Engine.UninstallAsync`, `OperationOptions` |
| `engine` | Installed packages (explicit, implicit), the game | `Engine.list`, `Engine.packages`, `Engine.game` | `Engine.ListAsync`, `Engine.PackagesAsync`, `Engine.GameAsync` |
| `engine` | Recovery | `Engine.hasJournal`, `Engine.recover` | `Engine.HasJournalAsync`, `Engine.RecoverAsync` |
| `engine` | Adoption and local content (`<workspace>/.lip/local/<sha256>`) | `Engine.adopt`, `engine.readLocal`, `Engine.store`, `Engine.importLocalMod`, `Engine.releaseLocalMod` | `Engine.AdoptAsync`, `Engine.ReadLocalAsync`, `Engine.StoreAsync`, `Engine.ImportLocalModAsync`, `Engine.ReleaseLocalModAsync` |
| `engine` | Cache | `Engine.cacheClean`, `Engine.cacheSize` | `Engine.CacheCleanAsync`, `Engine.CacheSizeAsync` |
| `engine` | Hook confirmation | `HookConfirmation` | `HookConfirmation` |
| `config` | `config.toml` of both scopes | `config.open`, `ConfigStore.get`, `ConfigStore.list`, `ConfigStore.set`, `ConfigStore.delete`, `Scope`, `config.language`, `config.runHooks`, `config.restart`, `config.githubProxy` | `Config.Open`, `ConfigStore.GetAsync`, `ConfigStore.ListAsync`, `ConfigStore.SetAsync`, `ConfigStore.DeleteAsync`, `Scope`, `Config.Language`, `Config.RunHooks`, `Config.Restart`, `Config.GithubProxy` |
| `config` | GitHub proxy | `config.normalizeGithubProxy`, `config.isValidGithubProxy`, `config.describeGithubProxy`, `config.effectiveGithubProxy`, `config.probe` | `Config.NormalizeGithubProxy`, `Config.IsValidGithubProxy`, `Config.DescribeGithubProxy`, `Config.EffectiveGithubProxy`, `Config.ProbeAsync` |
| `config` | Region and the proxy of environment variables (pure) | `config.isMainlandChina`, `config.proxyFromEnvironment` | `Config.IsMainlandChina`, `Config.ProxyFromEnvironment` |
| `modconfig` | Configuration files of mods | `modconfig.files`, `modconfig.read`, `modconfig.check`, `modconfig.save`, `SchemaSource`, `Report` | `ModConfig.Files`, `ModConfig.ReadAsync`, `ModConfig.CheckAsync`, `ModConfig.SaveAsync`, `SchemaSource`, `Report` |
| `modconfig` | Their editor | `ConfigEditor.set`, `ConfigEditor.addMember`, `ConfigEditor.addElement`, `ConfigEditor.remove`, `ConfigEditor.isReadOnly` | `ConfigEditor.Set`, `ConfigEditor.AddMember`, `ConfigEditor.AddElement`, `ConfigEditor.Remove`, `ConfigEditor.IsReadOnly` |
| `serverfiles` | `server.properties`, typed properties | `serverfiles.parseProperties`, `ServerProperties.get`, `ServerProperties.set`, `ServerProperties.serialize`, `serverfiles.properties` | `ServerFiles.ParseProperties`, `ServerProperties.Get`, `ServerProperties.Set`, `ServerProperties.Serialize`, `ServerFiles.Properties` |
| `serverfiles` | `allowlist.json`, `permissions.json` (text edits) | `serverfiles.addPlayer`, `serverfiles.removePlayer`, `Player` | `ServerFiles.AddPlayer`, `ServerFiles.RemovePlayer`, `Player` |
| `modpack` | Modpacks (kinds `mod`, `behaviorPack`, `resourcePack`, `skinPack`, `world`, `config`, `file`) | `modpack.plan`, `ModpackPlan.manifest`, `ModpackPlan.write`, `ModpackPlan`, `Kind` | `Modpack.PlanAsync`, `ModpackPlan.Manifest`, `ModpackPlan.WriteAsync`, `ModpackPlan`, `Kind` |
| `modorder` | Load order of mods (`mods/.load_order.json`) | `modorder.compute`, `modorder.write`, `modorder.load`, `modorder.legacyPreferred` | `ModOrder.ComputeAsync`, `ModOrder.WriteAsync`, `ModOrder.LoadAsync`, `ModOrder.LegacyPreferred` |
| `sources` | Archive sources (directory, zip) | `sources.directory`, `sources.zip`, `ArchiveSource` | `Sources.Directory`, `Sources.Zip`, `IArchiveSource` |
| `sources` | Git remote (User-Agent `git/2.0 (<appName>)`), object cache | `GitRemote.listRefs`, `GitRemote.listTree`, `GitRemote.fetchBlobs`, `GitRemote`, `ObjectCache` | `GitRemote.ListRefsAsync`, `GitRemote.ListTreeAsync`, `GitRemote.FetchBlobsAsync`, `GitRemote`, `ObjectCache` |
| `host` | Host interfaces (below) | `Host`, `GameProvider`, `CommandRunner`, `Reporter`, `Confirmer`, `Environment` | `Host`, `IGameProvider`, `ICommandRunner`, `IReporter`, `IConfirmer`, `IEnvironment` |
| every module | Errors (`ERR_*` codes) | `Error` | `LipException` |
| every module | Progress | `Progress` | `Progress` |

### Common contracts

- **Errors** are `LipException`, whose `Code` is the code. The codes, `ERR_*`, are one table in `lip-sdk(3)`, the same in
  every SDK; launchers map them to their own texts. Messages may change between releases; do not
  match their text.
- **Progress** is one record, `Progress {id, stage, package, unit, current, total, done}`. Its
  stages are `task`, `resolve`, `git_fetch`, `download`, `extract`, `place`, `scripts`,
  `remove` and `cache_clean`; its units `packages`, `objects`, `blobs`, `bytes`, `files` and
  `commands`. A `total` of
  0 means unknown.
- **Cancellation**: every I/O operation has a name that ends in `Async` and a final `CancellationToken`. A cancelled operation fails with
  `ERR_PKG_TASK_CANCELLED`; a cancelled operation on a workspace is undone as one that fails is ([`lip-workspace(7)`](https://github.com/LiteLDev/lip/blob/main/prot/lip-workspace.7.scd), "Atomicity").

## Dependency kinds

`Ids.ClassifyDependency` classifies every key of the dependencies of a package, in this order
([`lip-package(7)`](https://github.com/LiteLDev/lip/blob/main/prot/lip-package.7.scd), "Dependency kinds"):

| Kind | Key | Meaning |
|---|---|---|
| Fake | any key that starts with `@` | A marker, never resolved. `@modpack = "*"` marks a modpack; `@library = "*"` marks a prerequisite library, which the catalogue and the launchers may class as a library (it changes nothing in resolution). A defined fake dependency with a value other than `"*"` is invalid; any other `@` key is ignored, whatever its value. |
| Short | a key without `/`, such as `LeviLamina` | Read as `github.com/LiteLDev/<key>` (with its `#variant`), then classified again. |
| Virtual | `github.com/LiteLDev/minecraft[#variant]`; `github.com/LiteLDev/bds[#variant]` | The game of the workspace. `minecraft` is canonical; its variant, `""`, `windows` or `linux`, is the build of the server (the client takes only `""`), and any other variant is invalid. `bds` is a legacy alias of `minecraft` with the same variants: `bds#linux` is `minecraft#linux`. |
| Normal | anything else | A package, resolved from its source. |

A virtual dependency is never resolved from a repository and has no archives: the SDK never
reads the repositories LiteLDev/minecraft and LiteLDev/bds. It is satisfied by the game that the
host reports for the workspace (`IGameProvider`, below). Programs that write package files (`init`,
migrating `tooth.json`, modpack export, setting up) write `minecraft[#variant]`; readers accept
both.

## The game

The game is bound to its workspace and is not a package. When installing or updating needs a game
that the workspace does not have, or a newer one, the SDK first asks the host
(`IConfirmer.ConfirmGameAsync`). If the host agrees, the SDK calls `IGameProvider.InstallAsync` before its transaction
starts; if it declines, the operation fails with `ERR_PKG_GAME_VERSION_UNSUPPORTED` and changes
nothing. A failed transaction after a successful game install leaves the new game in place. The
SDK never removes the game: uninstalling packages, even all of them, leaves the game, its files
and its record unchanged. `state.json` records the game as `game {build, build_hint}`, not as a
package; a `bds` package record of an older state file is read as the game.

## Game versions

The server and the client name their versions by one rule. A build of 3 or 4 numbers, optionally
after `v` or `V`, is the release `a.b.c`, and also the patch `a.b.c-patch.d` when it has a `d`;
when `c` is 1000 or more, it is split into `c / 100` and `d = c % 100`. `Versions.ParseGame`
applies it.

## Version lists

- **The game** is the only thing whose versions come from levimc.org: `CatalogClient.GameVersionsAsync` reads
  the builds of the server from `https://levimc.org/api/v5/mc/bds/versions/index.json`, and those
  of the client from `mc/gdk` and `mc/android`.
- **Every other package**, LiteLDev packages such as LeviLamina included, takes its versions and
  archives from its source, as a third-party package does: the version tags of its git
  repository, or CurseForge for its own ids. LeviLamina has no special case in resolution or
  installation.
- `CatalogClient.VersionListAsync` gives the versions that a file of the catalogue lists. It is a read for user
  interfaces, never a rule of resolution.

## Host interfaces

The SDK is the platform-neutral part of lip: it has no code that depends on the operating system.
What does is the host's: lip, LeviLauncher and LeviLauncher for Android implement these
interfaces and give them to the SDK. The interfaces are the same in the three SDKs.

| Interface | Members | Implemented by |
|---|---|---|
| `IGameProvider` | `InstalledAsync(workspace, cancellationToken) → GameVersion?`; `InstallAsync(workspace, version, buildHint, progress, cancellationToken)` | lip: the server (BDS: downloading a build, the EULA, preparing Wine, the Visual C++ runtime and Rosetta; `minecraft#linux` is the Linux build). The launchers: the client. There is no member to remove the game. |
| `ICommandRunner` | `RunAsync(dir, command, env, output, cancellationToken) → int` | Each host, with its shell (`sh`, Wine or `cmd`), on the platform of the workspace, which it knows; runs hook commands. |
| `IReporter` | Info, Success, Warning, Error, Progress(Progress) | Each host: messages and progress (`Progress`). |
| `IConfirmer` | `ConfirmHooksAsync(IReadOnlyList<HookConfirmation>, cancellationToken) → bool`; `ConfirmGameAsync(GameVersion? current, GameVersion wanted, cancellationToken) → bool`. A `HookConfirmation` is `{identity, version, uninstall, commands}` | Each host: asks the user to confirm hook commands, and whether to install or upgrade the game. |
| `IEnvironment` | AppName, UserAgent, Platform, ConfigDir, CacheDir, DataDir, StateDir, TimeZone, Locales, ProxyFor(url), GetEnv(name), HttpHandler | Each host: its name, the directories of config, cache, data and state, the time zone and locales, the proxy of a URL, environment variables and HTTP. |

lip prepares the system (Wine, the Visual C++ runtime, Rosetta) itself, before it calls the SDK;
the SDK has no interface for it.

The SDK keeps only pure helpers: it resolves the proxy of environment variables through
`getEnv` (`proxyFromEnvironment`), and decides the region with `isMainlandChina(timeZone,
locales)`. The system proxy, the
system time zone and locales, the directories of the operating system, process trees, Wine,
the Visual C++ runtime, Rosetta, running the server (`lip run`), restart policies and setting
up the system belong to the hosts. Of the effects in
[`prot/effects.yaml`](https://github.com/LiteLDev/lip/blob/main/prot/effects.yaml), the SDK touches only those that are not marked
as the host's.

## CurseForge

The SDK has no CurseForge API key of its own. A host that installs packages of CurseForge, or
browses its projects, gives its key to the `curseforge` module; without one, reading CurseForge
fails. Only the build of `lip` has a key; the NuGet package has none.

## Versioning

The SDK has the version of `lip` that it is released with: `Lip.Sdk` X.Y.Z is the SDK of `lip`
X.Y.Z, released from the same tag `vX.Y.Z`, and the Go and Java SDKs of the same version are of
the same release. The protocol of a version is the `prot/` of its tag. A release changes the
behaviour of the SDK only as the protocol, and its own release notes, say.

## Tests

From the root of the repository:

```shell
dotnet test sdk/csharp/tests/Lip.Sdk.Tests
dotnet test sdk/csharp/tests/Lip.Sdk.RegressionTests
```

The tests read the fixtures of `conformance/`. [CONTRIBUTING.md](https://github.com/LiteLDev/lip/blob/main/CONTRIBUTING.md)
says how to run the tests of all three SDKs.

## License

The SDK is licensed under the GNU Lesser General Public License, version 3 only
(`LGPL-3.0-only`): [`COPYING.LESSER`](https://github.com/LiteLDev/lip/blob/main/COPYING.LESSER),
which adds its terms to those of the GNU General Public License, version 3,
[`COPYING`](https://github.com/LiteLDev/lip/blob/main/COPYING). The `lip` command-line program
remains under the GPL-3.0.
