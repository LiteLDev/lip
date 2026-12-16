# The Go SDK of lip

`github.com/LiteLDev/lip/sdk/go` is the Go SDK of [lip](https://github.com/LiteLDev/lip): the
package format, the operations on a workspace, the catalogue of levimc.org, modpacks, the load
order of mods, the configuration files of mods and of lip, and `levimc://` links. LeviLauncher is
built on it.

What the SDK does is what the lip protocol ([`prot/`](../../prot)) defines, and the fixtures of
[`conformance/`](../../conformance) check it.

## Installing

```shell
go get github.com/LiteLDev/lip/sdk/go@vX.Y.Z
```

The module lives in a subdirectory of the lip repository, so its versions are the tags
`sdk/go/vX.Y.Z`. They have the same version numbers as lip: the SDK of lip `vX.Y.Z` is the tag
`sdk/go/vX.Y.Z`, made by the release of lip. A plain `vX.Y.Z` tag is not a version of this
module. From version 2 on, the module path must end in `/v2` (`.../sdk/go/v2`), as Go requires.

The module needs the Go version that its `go.mod` names. Between two releases, depend on a commit
(`go get github.com/LiteLDev/lip/sdk/go@<commit>`), and develop against a local copy with a
`go.work` that is not committed (`go work use ../lip/sdk/go`).

Each module of `lip-sdk(3)` is the package of the same name, such as
`github.com/LiteLDev/lip/sdk/go/catalog`; functions that do I/O take a `context.Context` first
and return an `error` last.

## API

[`lip-sdk(3)`](../../prot/lip-sdk.3.scd) defines the API of every SDK of lip in neutral terms: its modules,
operations, data types, error codes, progress stages and host interfaces. It is normative; this
file only introduces it, and where the two disagree, `lip-sdk(3)` is right.
[`prot/sdk/go/`](../../prot/sdk/go) declares the Go spelling of each item.

The C#, Go and Java SDKs have the same capabilities: every item of `lip-sdk(3)` is in all three,
with the same names (in each language's casing), the same data structures and the same effects
on files and the network. lip, or a launcher such as LeviLauncher, could be built on any of
them. A public item that `lip-sdk(3)` does not declare is not part of the API, and may change in
any release.

### Capabilities

The same table is in the README of each SDK; the last column is the Go spelling.

| Module | Capability | `lip-sdk(3)` | Go |
|---|---|---|---|
| `ids` | Package ids, variants, identities | `ids.isValidId`, `ids.isValidVariant`, `ids.packageKey`, `ids.identity`, `ids.displayId` | `ids.IsValidId`, `ids.IsValidVariant`, `ids.PackageKey`, `ids.Identity`, `ids.DisplayId` |
| `ids` | Package specs `id[#variant][@version]` | `ids.parseSpec`, `PackageSpec` | `ids.ParseSpec`, `ids.PackageSpec` |
| `ids` | Dependency kinds: fake, short, virtual, normal | `ids.classifyDependency`, `DependencyKey` | `ids.ClassifyDependency`, `ids.DependencyKey` |
| `ids` | `levimc://` links | `ids.parseLink`, `ids.formatLink`, `ids.isLink`, `ids.linkFromArgs`, `DeepLink.packageArgument`, `DeepLink` | `ids.ParseLink`, `ids.FormatLink`, `ids.IsLink`, `ids.LinkFromArgs`, `ids.DeepLink.PackageArgument`, `ids.DeepLink` |
| `versions` | SemVer, ranges, prerelease and stable | `versions.parse`, `versions.compare`, `versions.isPrerelease`, `versions.isStable`, `versions.satisfies`, `SemVer` | `versions.Parse`, `versions.Compare`, `versions.IsPrerelease`, `versions.IsStable`, `versions.Satisfies`, `versions.SemVer` |
| `versions` | Game versions | `versions.parseGame`, `versions.gameSatisfies`, `versions.gamesEqual`, `GameVersion` | `versions.ParseGame`, `versions.GameSatisfies`, `versions.GamesEqual`, `versions.GameVersion` |
| `catalog` | Client, index, detail, stats, cache with a stale flag | `catalog.open`, `CatalogClient.load`, `CatalogClient.detail`, `CatalogClient.stats`, `CatalogClient`, `CatalogIndex`, `Package`, `Detail` | `catalog.Open`, `catalog.CatalogClient.Load`, `catalog.CatalogClient.Detail`, `catalog.CatalogClient.Stats`, `catalog.CatalogClient`, `catalog.CatalogIndex`, `catalog.Package`, `catalog.Detail` |
| `catalog` | Search, sorts, facets (tags, featured tags, categories, licence families) | `catalog.search`, `catalog.facets`, `catalog.categories`, `catalog.licenseFamily`, `catalog.sorts`, `catalog.featuredTags`, `Query`, `FeaturedTag` | `catalog.Search`, `catalog.Facets`, `catalog.Categories`, `catalog.LicenseFamily`, `catalog.Sorts`, `catalog.FeaturedTags`, `catalog.Query`, `catalog.FeaturedTag` |
| `catalog` | Offered variants, legacy client variants | `catalog.offeredVariants`, `catalog.installVariant`, `catalog.legacyClientBase` | `catalog.OfferedVariants`, `catalog.InstallVariant`, `catalog.LegacyClientBase` |
| `catalog` | Compatibility, the loader list | `catalog.fits`, `catalog.runsOn`, `CatalogClient.loaderList`, `LoaderList` | `catalog.Fits`, `catalog.RunsOn`, `catalog.CatalogClient.LoaderList`, `catalog.LoaderList` |
| `catalog` | Game versions of a side and platform | `CatalogClient.gameVersions` | `catalog.CatalogClient.GameVersions` |
| `catalog` | Versions a catalogue file lists (for user interfaces only) | `CatalogClient.versionList` | `catalog.CatalogClient.VersionList` |
| `catalog` | Install planner, setup target | `catalog.decide`, `catalog.setupTarget`, `InstallPlan`, `SetupTarget` | `catalog.Decide`, `catalog.SetupTarget`, `catalog.InstallPlan`, `catalog.SetupTarget` |
| `curseforge` | Packages of CurseForge, with the API key the host gives | `curseforge.open`, `CurseForgeClient.packages`, `curseforge.fileVersion`, `curseforge.fileGroups` | `curseforge.Open`, `curseforge.CurseForgeClient.Packages`, `curseforge.FileVersion`, `curseforge.FileGroups` |
| `curseforge` | Browsing (pages of 50, at most 10000) | `CurseForgeClient.browse`, `CurseForgeFeed` | `curseforge.CurseForgeClient.Browse`, `curseforge.CurseForgeFeed` |
| `packagefile` | `lip.toml`: parse, serialize, select an entry | `packagefile.parse`, `PackageFile.serialize`, `PackageFile.selectEntry`, `PackageFile`, `Entry` | `packagefile.Parse`, `packagefile.PackageFile.Serialize`, `packagefile.PackageFile.SelectEntry`, `packagefile.PackageFile`, `packagefile.Entry` |
| `packagefile` | `state.json`, journal and lock | `packagefile.readState`, `packagefile.stateFileName`, `packagefile.journalFileName`, `packagefile.lockFileName`, `StateFile`, `StateGame` | `packagefile.ReadState`, `packagefile.StateFileName`, `packagefile.JournalFileName`, `packagefile.LockFileName`, `packagefile.StateFile`, `packagefile.StateGame` |
| `packagefile` | `init`, migrating `tooth.json` | `packagefile.init`, `packagefile.migrate` | `packagefile.Init`, `packagefile.Migrate` |
| `packagefile` | The editor of a package file | `Draft.check`, `Draft.set`, `Draft.save`, `Draft` | `packagefile.Draft.Check`, `packagefile.Draft.Set`, `packagefile.Draft.Save`, `packagefile.Draft` |
| `engine` | Plan, install, update, uninstall (dry run, ignore scripts, no dependencies, may change the game) | `engine.open`, `Engine.plan`, `Engine.install`, `Engine.update`, `Engine.uninstall`, `OperationOptions` | `engine.Open`, `engine.Engine.Plan`, `engine.Engine.Install`, `engine.Engine.Update`, `engine.Engine.Uninstall`, `engine.OperationOptions` |
| `engine` | Installed packages (explicit, implicit), the game | `Engine.list`, `Engine.packages`, `Engine.game` | `engine.Engine.List`, `engine.Engine.Packages`, `engine.Engine.Game` |
| `engine` | Recovery | `Engine.hasJournal`, `Engine.recover` | `engine.Engine.HasJournal`, `engine.Engine.Recover` |
| `engine` | Adoption and local content (`<workspace>/.lip/local/<sha256>`) | `Engine.adopt`, `engine.readLocal`, `Engine.store`, `Engine.importLocalMod`, `Engine.releaseLocalMod` | `engine.Engine.Adopt`, `engine.ReadLocal`, `engine.Engine.Store`, `engine.Engine.ImportLocalMod`, `engine.Engine.ReleaseLocalMod` |
| `engine` | Cache | `Engine.cacheClean`, `Engine.cacheSize` | `engine.Engine.CacheClean`, `engine.Engine.CacheSize` |
| `engine` | Hook confirmation | `HookConfirmation` | `engine.HookConfirmation` |
| `config` | `config.toml` of both scopes | `config.open`, `ConfigStore.get`, `ConfigStore.list`, `ConfigStore.set`, `ConfigStore.delete`, `Scope`, `config.language`, `config.runHooks`, `config.restart`, `config.githubProxy` | `config.Open`, `config.ConfigStore.Get`, `config.ConfigStore.List`, `config.ConfigStore.Set`, `config.ConfigStore.Delete`, `config.Scope`, `config.Language`, `config.RunHooks`, `config.Restart`, `config.GithubProxy` |
| `config` | GitHub proxy | `config.normalizeGithubProxy`, `config.isValidGithubProxy`, `config.describeGithubProxy`, `config.effectiveGithubProxy`, `config.probe` | `config.NormalizeGithubProxy`, `config.IsValidGithubProxy`, `config.DescribeGithubProxy`, `config.EffectiveGithubProxy`, `config.Probe` |
| `config` | Region and the proxy of environment variables (pure) | `config.isMainlandChina`, `config.proxyFromEnvironment` | `config.IsMainlandChina`, `config.ProxyFromEnvironment` |
| `modconfig` | Configuration files of mods | `modconfig.files`, `modconfig.read`, `modconfig.check`, `modconfig.save`, `SchemaSource`, `Report` | `modconfig.Files`, `modconfig.Read`, `modconfig.Check`, `modconfig.Save`, `modconfig.SchemaSource`, `modconfig.Report` |
| `modconfig` | Their editor | `ConfigEditor.set`, `ConfigEditor.addMember`, `ConfigEditor.addElement`, `ConfigEditor.remove`, `ConfigEditor.isReadOnly` | `modconfig.ConfigEditor.Set`, `modconfig.ConfigEditor.AddMember`, `modconfig.ConfigEditor.AddElement`, `modconfig.ConfigEditor.Remove`, `modconfig.ConfigEditor.IsReadOnly` |
| `serverfiles` | `server.properties`, typed properties | `serverfiles.parseProperties`, `ServerProperties.get`, `ServerProperties.set`, `ServerProperties.serialize`, `serverfiles.properties` | `serverfiles.ParseProperties`, `serverfiles.ServerProperties.Get`, `serverfiles.ServerProperties.Set`, `serverfiles.ServerProperties.Serialize`, `serverfiles.Properties` |
| `serverfiles` | `allowlist.json`, `permissions.json` (text edits) | `serverfiles.addPlayer`, `serverfiles.removePlayer`, `Player` | `serverfiles.AddPlayer`, `serverfiles.RemovePlayer`, `serverfiles.Player` |
| `modpack` | Modpacks (kinds `mod`, `behaviorPack`, `resourcePack`, `skinPack`, `world`, `config`, `file`) | `modpack.plan`, `ModpackPlan.manifest`, `ModpackPlan.write`, `ModpackPlan`, `Kind` | `modpack.Plan`, `modpack.ModpackPlan.Manifest`, `modpack.ModpackPlan.Write`, `modpack.ModpackPlan`, `modpack.Kind` |
| `modorder` | Load order of mods (`mods/.load_order.json`) | `modorder.compute`, `modorder.write`, `modorder.load`, `modorder.legacyPreferred` | `modorder.Compute`, `modorder.Write`, `modorder.Load`, `modorder.LegacyPreferred` |
| `sources` | Archive sources (directory, zip) | `sources.directory`, `sources.zip`, `ArchiveSource` | `sources.Directory`, `sources.Zip`, `sources.ArchiveSource` |
| `sources` | Git remote (User-Agent `git/2.0 (<appName>)`), object cache | `GitRemote.listRefs`, `GitRemote.listTree`, `GitRemote.fetchBlobs`, `GitRemote`, `ObjectCache` | `sources.GitRemote.ListRefs`, `sources.GitRemote.ListTree`, `sources.GitRemote.FetchBlobs`, `sources.GitRemote`, `sources.ObjectCache` |
| `host` | Host interfaces (below) | `Host`, `GameProvider`, `CommandRunner`, `Reporter`, `Confirmer`, `Environment` | `host.Host`, `host.GameProvider`, `host.CommandRunner`, `host.Reporter`, `host.Confirmer`, `host.Environment` |
| every module | Errors (`ERR_*` codes) | `Error` | `*lip.Error` |
| every module | Progress | `Progress` | `host.Progress` |

### Common contracts

- **Errors** are `*lip.Error`, whose `Code` is the code (`errors.As`). The codes, `ERR_*`, are one table in `lip-sdk(3)`, the same in
  every SDK; launchers map them to their own texts. Messages may change between releases; do not
  match their text.
- **Progress** is one record, `Progress {id, stage, package, unit, current, total, done}`. Its
  stages are `task`, `resolve`, `git_fetch`, `download`, `extract`, `place`, `scripts`,
  `remove` and `cache_clean`; its units `packages`, `objects`, `blobs`, `bytes`, `files` and
  `commands`. A `total` of
  0 means unknown.
- **Cancellation**: every I/O operation has a `context.Context` as the first parameter. A cancelled operation fails with
  `ERR_PKG_TASK_CANCELLED`; a cancelled operation on a workspace is undone as one that fails is ([`lip-workspace(7)`](../../prot/lip-workspace.7.scd), "Atomicity").

## Dependency kinds

`ids.ClassifyDependency` classifies every key of the dependencies of a package, in this order
([`lip-package(7)`](../../prot/lip-package.7.scd), "Dependency kinds"):

| Kind | Key | Meaning |
|---|---|---|
| Fake | any key that starts with `@` | A marker, never resolved. `@modpack = "*"` marks a modpack; `@library = "*"` marks a prerequisite library, which the catalogue and the launchers may class as a library (it changes nothing in resolution). A defined fake dependency with a value other than `"*"` is invalid; any other `@` key is ignored, whatever its value. |
| Short | a key without `/`, such as `LeviLamina` | Read as `github.com/LiteLDev/<key>` (with its `#variant`), then classified again. |
| Virtual | `github.com/LiteLDev/minecraft[#variant]`; `github.com/LiteLDev/bds[#variant]` | The game of the workspace. `minecraft` is canonical; its variant, `""`, `windows` or `linux`, is the build of the server (the client takes only `""`), and any other variant is invalid. `bds` is a legacy alias of `minecraft` with the same variants: `bds#linux` is `minecraft#linux`. |
| Normal | anything else | A package, resolved from its source. |

A virtual dependency is never resolved from a repository and has no archives: the SDK never
reads the repositories LiteLDev/minecraft and LiteLDev/bds. It is satisfied by the game that the
host reports for the workspace (`host.GameProvider`, below). Programs that write package files (`init`,
migrating `tooth.json`, modpack export, setting up) write `minecraft[#variant]`; readers accept
both.

## The game

The game is bound to its workspace and is not a package. When installing or updating needs a game
that the workspace does not have, or a newer one, the SDK first asks the host
(`Confirmer.ConfirmGame`). If the host agrees, the SDK calls `GameProvider.Install` before its transaction
starts; if it declines, the operation fails with `ERR_PKG_GAME_VERSION_UNSUPPORTED` and changes
nothing. A failed transaction after a successful game install leaves the new game in place. The
SDK never removes the game: uninstalling packages, even all of them, leaves the game, its files
and its record unchanged. `state.json` records the game as `game {build, build_hint}`, not as a
package; a `bds` package record of an older state file is read as the game.

## Game versions

The server and the client name their versions by one rule. A build of 3 or 4 numbers, optionally
after `v` or `V`, is the release `a.b.c`, and also the patch `a.b.c-patch.d` when it has a `d`;
when `c` is 1000 or more, it is split into `c / 100` and `d = c % 100`. `versions.ParseGame`
applies it.

## Version lists

- **The game** is the only thing whose versions come from levimc.org: `catalog.CatalogClient.GameVersions` reads
  the builds of the server from `https://levimc.org/api/v5/mc/bds/versions/index.json`, and those
  of the client from `mc/gdk` and `mc/android`.
- **Every other package**, LiteLDev packages such as LeviLamina included, takes its versions and
  archives from its source, as a third-party package does: the version tags of its git
  repository, or CurseForge for its own ids. LeviLamina has no special case in resolution or
  installation.
- `catalog.CatalogClient.VersionList` gives the versions that a file of the catalogue lists. It is a read for user
  interfaces, never a rule of resolution.

## Host interfaces

The SDK is the platform-neutral part of lip: it has no code that depends on the operating system.
What does is the host's: lip, LeviLauncher and LeviLauncher for Android implement these
interfaces and give them to the SDK. The interfaces are the same in the three SDKs.

| Interface | Members | Implemented by |
|---|---|---|
| `host.GameProvider` | `Installed(ctx, workspace) (*versions.GameVersion, error)`; `Install(ctx, workspace, version, buildHint, progress) error` | lip: the server (BDS: downloading a build, the EULA, preparing Wine, the Visual C++ runtime and Rosetta; `minecraft#linux` is the Linux build). The launchers: the client. There is no member to remove the game. |
| `host.CommandRunner` | `Run(ctx, dir, command, env, output) (exitCode int, err error)` | Each host, with its shell (`sh`, Wine or `cmd`), on the platform of the workspace, which it knows; runs hook commands. |
| `host.Reporter` | Info, Success, Warning, Error, Progress(Progress) | Each host: messages and progress (`Progress`). |
| `host.Confirmer` | `ConfirmHooks(ctx, []HookConfirmation) (bool, error)`; `ConfirmGame(ctx, current *versions.GameVersion, wanted versions.GameVersion) (bool, error)`. A `HookConfirmation` is `{identity, version, uninstall, commands}` | Each host: asks the user to confirm hook commands, and whether to install or upgrade the game. |
| `host.Environment` | AppName, UserAgent, Platform, ConfigDir, CacheDir, DataDir, StateDir, TimeZone, Locales, ProxyFor(url), GetEnv(name), Transport | Each host: its name, the directories of config, cache, data and state, the time zone and locales, the proxy of a URL, environment variables and HTTP. |

lip prepares the system (Wine, the Visual C++ runtime, Rosetta) itself, before it calls the SDK;
the SDK has no interface for it.

The SDK keeps only pure helpers: it resolves the proxy of environment variables through
`getEnv` (`proxyFromEnvironment`), and decides the region with `isMainlandChina(timeZone,
locales)`. The system proxy, the
system time zone and locales, the directories of the operating system, process trees, Wine,
the Visual C++ runtime, Rosetta, running the server (`lip run`), restart policies and setting
up the system belong to the hosts. Of the effects in
[`prot/effects.yaml`](../../prot/effects.yaml), the SDK touches only those that are not marked
as the host's.

## Tests

```shell
cd sdk/go
go vet ./...
go test ./...
```

Some tests read the fixtures of `conformance/` at the root of the repository, so they run in a
checkout of the whole repository. The files of `catalog/testdata/` are real files of levimc.org
(`catalog/testdata/README.md`). [CONTRIBUTING.md](../../CONTRIBUTING.md) says how to run the tests
of all three SDKs.

## License

The SDK (this directory, the module `github.com/LiteLDev/lip/sdk/go`) is free software: you can
redistribute it and/or modify it under the terms of the GNU Lesser General Public License,
version 3 only (`LGPL-3.0-only`), as published by the Free Software Foundation. The text of that
license is in [LICENSE](LICENSE); it supplements the GNU General Public License, version 3,
whose text is in [COPYING](COPYING). Both files are in the module, so they come with every copy
of it. The `lip` command-line program in `cli/` is not covered by this notice: it is licensed
under the GPL, version 3.
