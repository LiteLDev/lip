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
them. Every non-`lip-sdk(3)` helper lives under `internal/` and is not part of the public API.

### Capabilities

The same table is in the README of each SDK. The `lip-sdk(3)` column names each item as
`lip-sdk(3)` does; the last column gives the exact public Go name that this SDK exports.

| Module | Capability | `lip-sdk(3)` | Go |
|---|---|---|---|
| `ids` | Package ids, variants, identities | `ids.isValidId`, `ids.isValidVariant`, `ids.packageKey`, `ids.identity`, `ids.displayId` | `ids.IsValidID`, `ids.IsValidVariant`, `ids.PackageKey`, `ids.Identity`, `ids.DisplayID` |
| `ids` | Package specs `id[#variant][@version]` | `ids.parseSpec`, `PackageSpec` | `ids.ParseSpec`, `ids.PackageSpec` |
| `ids` | Dependency kinds: fake, ignored, short, virtual, normal | `ids.classifyDependency`, `DependencyKey` | `ids.ClassifyDependency`, `ids.DependencyKey` |
| `ids` | `levimc://` links | `ids.parseLink`, `ids.formatLink`, `ids.isLink`, `ids.linkFromArgs`, `DeepLink.packageArgument`, `DeepLink` | `ids.ParseLink`, `ids.FormatLink`, `ids.IsLink`, `ids.LinkFromArgs`, `ids.DeepLink.PackageArgument`, `ids.DeepLink` |
| `versions` | SemVer, ranges, prerelease and stable | `versions.parse`, `versions.compare`, `versions.isPrerelease`, `versions.isStable`, `versions.satisfies`, `SemVer` | `versions.Parse`, `versions.Compare`, `versions.IsPrerelease`, `versions.IsStable`, `versions.Satisfies`, `versions.SemVer` |
| `versions` | Game versions | `versions.parseGame`, `versions.gameSatisfies`, `versions.gamesEqual`, `GameVersion` | `versions.ParseGame`, `versions.GameSatisfies`, `versions.GamesEqual`, `versions.GameVersion` |
| `catalog` | Client, index, detail, stats, cache with a stale flag | `catalog.open`, `CatalogClient.load`, `CatalogClient.detail`, `CatalogClient.stats`, `CatalogClient`, `CatalogIndex`, `Package`, `Detail` | `catalog.Open`, `catalog.CatalogClient.Load`, `catalog.CatalogClient.Detail`, `catalog.CatalogClient.Stats`, `catalog.CatalogClient`, `catalog.CatalogIndex`, `catalog.Package`, `catalog.Detail` |
| `catalog` | Search, sorts, facets (tags, featured tags, categories, licence families) | `catalog.search`, `catalog.facets`, `catalog.categories`, `catalog.licenseFamily`, `catalog.sorts`, `catalog.featuredTags`, `Query`, `FeaturedTag` | `catalog.Search`, `catalog.CollectFacets`, `catalog.Categories`, `catalog.LicenseFamily`, `catalog.Sorts`, `catalog.FeaturedTags`, `catalog.Query`, `catalog.FeaturedTag` |
| `catalog` | Offered variants, legacy client variants | `catalog.offeredVariants`, `catalog.installVariant`, `catalog.legacyClientBase` | `catalog.OfferedVariants`, `catalog.InstallVariant`, `catalog.LegacyClientBase` |
| `catalog` | Compatibility, the loader list | `catalog.fits`, `catalog.runsOn`, `CatalogClient.loaderList`, `LoaderList` | `catalog.Fits`, `catalog.RunsOn`, `catalog.CatalogClient.LoaderList`, `catalog.LoaderList` |
| `catalog` | Game versions of a side and platform | `CatalogClient.gameVersions` | `catalog.CatalogClient.GameVersions` |
| `catalog` | Versions that a file of the catalogue lists (for user interfaces only) | `CatalogClient.versionList` | `catalog.CatalogClient.VersionList` |
| `catalog` | Install planner, setup target | `catalog.decide`, `catalog.setupTarget`, `InstallPlan`, `SetupTarget` | `catalog.Decide`, `catalog.FindSetupTarget`, `catalog.InstallPlan`, `catalog.SetupTarget` |
| `curseforge` | Packages of CurseForge, with the API key the host gives | `curseforge.open`, `CurseForgeClient.packages`, `curseforge.fileVersion`, `curseforge.fileGroups` | `curseforge.Open`, `curseforge.CurseForgeClient.Packages`, `curseforge.FileVersion`, `curseforge.FileGroups` |
| `curseforge` | Browsing (pages of 50, at most 10000) | `CurseForgeClient.browse`, `CurseForgeFeed` | `curseforge.CurseForgeClient.Browse`, `curseforge.CurseForgeFeed` |
| `packagefile` | `lip.toml`: parse, serialize, select an entry | `packagefile.parse`, `PackageFile.serialize`, `PackageFile.selectEntry`, `PackageFile`, `Entry` | `packagefile.Parse`, `packagefile.Document.Serialize`, `packagefile.Document.SelectEntry`, `packagefile.Document`, `packagefile.Entry` |
| `packagefile` | `state.json`, journal and lock | `packagefile.readState`, `packagefile.stateFileName`, `packagefile.journalFileName`, `packagefile.lockFileName`, `StateFile`, `StateGame` | `packagefile.ReadState`, `packagefile.StateFileName`, `packagefile.JournalFileName`, `packagefile.LockFileName`, `packagefile.StateFile`, `packagefile.StateGame` |
| `packagefile` | `init`, migrating `tooth.json` | `packagefile.init`, `packagefile.migrate` | `packagefile.Init`, `packagefile.Migrate` |
| `packagefile` | The editor of a package file | `packagefile.draft`, `Draft.check`, `Draft.set`, `Draft.save`, `Draft` | `packagefile.OpenDraft`, `packagefile.Draft.Check`, `packagefile.Draft.Set`, `packagefile.Draft.Save`, `packagefile.Draft` |
| `engine` | Plan, install, update, uninstall (dry run, ignore scripts, no dependencies) | `engine.open`, `Engine.plan`, `Engine.install`, `Engine.update`, `Engine.uninstall`, `Engine`, `EngineOptions`, `OperationOptions` | `engine.Open`, `engine.Engine.Plan`, `engine.Engine.Install`, `engine.Engine.Update`, `engine.Engine.Uninstall`, `engine.Engine`, `engine.EngineOptions`, `engine.OperationOptions` |
| `engine` | Single-transaction atomic workspace setup | `Engine.planSetup`, `Engine.setup`, `SetupRequest`, `SetupPlan` | `engine.Engine.PlanSetup`, `engine.Engine.Setup`, `engine.SetupRequest`, `engine.SetupPlan` |
| `engine` | Installed packages (explicit, implicit), the game | `Engine.list`, `Engine.packages`, `Engine.game` | `engine.Engine.List`, `engine.Engine.Packages`, `engine.Engine.Game` |
| `engine` | Recovery | `Engine.hasJournal`, `Engine.recover` | `engine.Engine.HasJournal`, `engine.Engine.Recover` |
| `engine` | Adoption and local content (`<workspace>/.lip/local/<sha256>`) | `Engine.adopt`, `engine.readLocal`, `Engine.store`, `Engine.importLocalMod`, `Engine.releaseLocalMod` | `engine.Engine.Adopt`, `engine.ReadLocal`, `engine.Engine.Store`, `engine.Engine.ImportLocalMod`, `engine.Engine.ReleaseLocalMod` |
| `engine` | Mod folders | `Engine.importModFolder`, `Engine.releaseModFolder` | `engine.Engine.ImportModFolder`, `engine.Engine.ReleaseModFolder` |
| `engine` | Cache | `Engine.cacheClean`, `Engine.cacheSize` | `engine.Engine.CacheClean`, `engine.Engine.CacheSize` |
| `config` | `config.toml` of both scopes | `config.open`, `ConfigStore.get`, `ConfigStore.list`, `ConfigStore.set`, `ConfigStore.delete`, `Scope`, `config.language`, `config.runHooks`, `config.restart`, `config.githubProxy` | `config.Open`, `config.ConfigStore.Get`, `config.ConfigStore.List`, `config.ConfigStore.Set`, `config.ConfigStore.Delete`, `config.Scope`, `config.Language`, `config.RunHooks`, `config.Restart`, `config.GithubProxy` |
| `config` | GitHub proxy | `config.normalizeGithubProxy`, `config.isValidGithubProxy`, `config.describeGithubProxy`, `config.effectiveGithubProxy`, `config.rewrite`, `config.probe` | `config.NormalizeGithubProxy`, `config.IsValidGithubProxy`, `config.DescribeGithubProxy`, `config.EffectiveGithubProxy`, `config.Rewrite`, `config.Probe` |
| `config` | Region and the proxy of environment variables (pure) | `config.isMainlandChina`, `config.proxyFromEnvironment` | `config.IsMainlandChina`, `config.ProxyFromEnvironment` |
| `modconfig` | Configuration files of mods | `modconfig.files`, `modconfig.read`, `modconfig.check`, `modconfig.save`, `SchemaSource`, `Report` | `modconfig.Files`, `modconfig.Read`, `modconfig.Check`, `modconfig.Save`, `modconfig.SchemaSource`, `modconfig.Report` |
| `modconfig` | Their editor | `modconfig.edit`, `ConfigEditor.set`, `ConfigEditor.addMember`, `ConfigEditor.addElement`, `ConfigEditor.remove`, `ConfigEditor.isReadOnly` | `modconfig.Edit`, `modconfig.ConfigEditor.Set`, `modconfig.ConfigEditor.AddMember`, `modconfig.ConfigEditor.AddElement`, `modconfig.ConfigEditor.Remove`, `modconfig.ConfigEditor.IsReadOnly` |
| `serverfiles` | `server.properties`, typed properties | `serverfiles.parseProperties`, `ServerProperties.get`, `ServerProperties.set`, `ServerProperties.serialize`, `serverfiles.properties` | `serverfiles.ParseProperties`, `serverfiles.ServerProperties.Get`, `serverfiles.ServerProperties.Set`, `serverfiles.ServerProperties.Serialize`, `serverfiles.Properties` |
| `serverfiles` | `allowlist.json`, `permissions.json` (text edits) | `serverfiles.addPlayer`, `serverfiles.removePlayer`, `Player` | `serverfiles.AddPlayer`, `serverfiles.RemovePlayer`, `serverfiles.Player` |
| `modpack` | Modpacks (kinds `mod`, `behaviorPack`, `resourcePack`, `skinPack`, `world`, `config`, `file`) | `modpack.plan`, `ModpackPlan.manifest`, `ModpackPlan.write`, `ModpackPlan`, `Kind` | `modpack.Plan`, `modpack.ModpackPlan.Manifest`, `modpack.ModpackPlan.Write`, `modpack.ModpackPlan`, `modpack.Kind` |
| `modorder` | Load order of mods (`mods/.load_order.json`) | `modorder.compute`, `modorder.write`, `modorder.load`, `modorder.legacyPreferred` | `modorder.Compute`, `modorder.Write`, `modorder.Load`, `modorder.LegacyPreferred` |
| `sources` | Archive sources (directory, zip) | `sources.directory`, `sources.zip`, `ArchiveSource` | `sources.Directory`, `sources.Zip`, `sources.ArchiveSource` |
| `sources` | Git remote (User-Agent `git/2.0 (<appName>)`), in-memory object cache | `GitRemote.listRefs`, `GitRemote.listTree`, `GitRemote.fetchBlobs`, `GitRemote`, `ObjectCache` | `sources.GitRemote.ListRefs`, `sources.GitRemote.ListTree`, `sources.GitRemote.FetchBlobs`, `sources.GitRemote`, `sources.ObjectCache` |
| `host` | Host interfaces, hook confirmation, progress | `Host`, `GameProvider`, `CommandRunner`, `Reporter`, `Confirmer`, `Environment`, `Unattended`, `HookConfirmation`, `Progress` | `host.Host`, `host.GameProvider`, `host.CommandRunner`, `host.Reporter`, `host.Confirmer`, `host.Environment`, `host.Unattended`, `host.HookConfirmation`, `host.Progress` |
| every module | Errors (`ERR_*` codes) | `Error`, `codeOf` | `lip.Error`, `lip.CodeOf` |

### Common contracts

- **Errors** are returned as an `error`; SDK failures wrap or return `*lip.Error`, whose `Code` is one of the `lip.Code*` constants (inspectable via `lip.CodeOf(err)`). The codes, `ERR_*`, are one table in `lip-sdk(3)`, "Errors", the
  same in every SDK; a host maps them to its own texts and must not match the text of a message.
  A failure of the host's own interfaces keeps the code or the error that the host gave.
- **Progress** is one record, `host.Progress {ID, Stage, Package, Unit, Current, Total, Done}`,
  reported to the host's `host.Reporter`. Its stages are `task`, `resolve`, `git_fetch`, `download`,
  `extract`, `place`, `scripts`, `remove` and `cache_clean`; its units `packages`, `objects`,
  `blobs`, `bytes`, `files` and `commands`. A `Total` of 0 means unknown.
- **Cancellation**: every I/O operation has a `context.Context` as the first parameter. A cancelled operation fails with
  `ERR_PKG_TASK_CANCELLED`; a workspace operation that is cancelled while it changes the
  workspace is undone ([`lip-workspace(7)`](../../prot/lip-workspace.7.scd), "Atomicity").

## Dependency kinds

Each key of the `deps` of an entry, with its value, is classified by the first of these rules that
applies ([`lip-package(7)`](../../prot/lip-package.7.scd), "Dependency kinds"); `ids.ClassifyDependency`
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
([`lip-pkg(1)`](../../prot/lip-pkg.1.scd), "lip pkg export").

## The game

The game is not a package: an engine resolves only normal dependencies, and asks the host for the
virtual ones. When an installation, an update, or a setup needs a game that the workspace does not
have, the SDK asks `host.Confirmer.ConfirmGame` with the game the workspace has, or none, and the
game it needs. When the host agrees, the SDK calls `host.GameProvider.Install` before the operation
starts to change the workspace; otherwise the operation fails with
`ERR_PKG_GAME_VERSION_UNSUPPORTED` and changes nothing. Installing the game is not part of the
atomicity of the operation: when the operation fails after the game was installed, the new game
stays, and the state file records it. No operation removes the game: uninstalling packages, all of
them included, leaves the game, its files and its record
([`lip-workspace(7)`](../../prot/lip-workspace.7.scd), "The game").

## Game versions

The server and the client name their versions by one rule
([`lip-package(7)`](../../prot/lip-package.7.scd), "Game versions"), which `versions.ParseGame`
applies. `catalog.CatalogClient.GameVersions` gives the builds of the game of a side for a
platform, from levimc.org: for the server the builds list, for the client the versions of the
client.

## Version lists

- **The game**, `github.com/LiteLDev/minecraft` and `github.com/LiteLDev/bds`, is the only thing
  whose versions come from levimc.org: those of its builds. No program reads a repository of it.
- **Every other package** has the versions of its source: of a remote repository, its version
  tags; of a project of CurseForge, its files. So it is for the packages of `github.com/LiteLDev/`
  too, LeviLamina included: no package id has a rule of its own.
- `catalog.CatalogClient.VersionList` gives the versions that the file of a mod in the catalogue
  lists. It is a read for a user interface, not a rule of resolution.

## Host interfaces

The SDK is the platform-neutral part of lip: it computes no directory of the system, reads no
environment variable, setting, registry or file of the system, runs no program and starts no
process. It asks its host, which implements these interfaces; they are the same in the three SDKs
([`lip-sdk(3)`](../../prot/lip-sdk.3.scd), "Host interfaces"):

| Interface | Members | Is |
|---|---|---|
| `host.GameProvider` | `Installed(ctx, workspace) (*versions.GameVersion, error)`; `Install(ctx, workspace, version, build, progress) error` | The game of a workspace: which one it has, and installing it or upgrading it, `build` being the build hint (`""`, `windows` or `linux`). There is no member to uninstall the game. lip provides the server; a launcher, the client. |
| `host.CommandRunner` | `Run(ctx, dir, command, env, output) (int, error)` | Running a hook command in a workspace; lip runs it with `sh`, `cmd` or Wine. |
| `host.Reporter` | `Info`, `Success`, `Warning`, `Error`, `Progress` | Messages for people, and progress. It must be safe to call from several threads. |
| `host.Confirmer` | `ConfirmHooks(ctx, packages) (bool, error)`; `ConfirmGame(ctx, current *versions.GameVersion, wanted versions.GameVersion) (bool, error)` | Whether the user lets the hook commands of packages run, and whether the game of the workspace, or none, may be replaced by the game the operation needs. |
| `host.Environment` | `AppName`, `UserAgent`, `Platform`, `ConfigDir`, `CacheDir`, `DataDir`, `StateDir`, `TimeZone`, `Locales`, `ProxyFor`, `GetEnv`, `Transport` (an `http.RoundTripper`) | What the SDK knows of the system: the name of the host, its User-Agent and platform, the directories, the time zone and locales, the proxy of the system, the environment variables, and the HTTP transport of every request. |

A host that can ask nobody answers `ConfirmGame` with `false`, unless the user accepted the license
of the game beforehand (as `--accept-eula` does for lip), and `ConfirmHooks` as its setting to
assume yes says. `host.Unattended` is the ready-made confirmer of such a host: it answers
`ConfirmGame` with `false` and `ConfirmHooks` with `true`.

Of the effects in [`prot/effects.yaml`](../../prot/effects.yaml), an SDK uses only those that are
not marked `host (lip)`, and those only through its host. It never reads a git repository of
`github.com/LiteLDev/minecraft` or `github.com/LiteLDev/bds`.

## Tests

```shell
cd sdk/go
gofmt -l .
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
