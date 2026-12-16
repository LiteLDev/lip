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
| `ids` | Package ids and specs `id[#variant][@version]` | `ids.parseSpec`, `ids.formatSpec`, `ids.packageKey`, `PackageSpec` | `ids.ParseSpec`, `ids.FormatSpec`, `ids.PackageKey`, `ids.PackageSpec` |
| `ids` | Dependency kinds: normal, short, virtual, fake | `ids.classify`, `ids.expandShort`, `Dependency`, `DependencyKind` | `ids.Classify`, `ids.ExpandShort`, `ids.Dependency`, `ids.DependencyKind` |
| `ids` | `levimc://` links | `ids.parseDeepLink`, `ids.formatDeepLink`, `ids.packageArgument`, `ids.fromArgs`, `DeepLink` | `ids.ParseDeepLink`, `ids.FormatDeepLink`, `ids.PackageArgument`, `ids.FromArgs`, `ids.DeepLink` |
| `versions` | SemVer, ranges, prerelease and stable | `versions.parse`, `versions.parseRange`, `versions.compare`, `versions.isPrerelease`, `Version`, `VersionRange` | `versions.Parse`, `versions.ParseRange`, `versions.Compare`, `versions.IsPrerelease`, `versions.Version`, `versions.VersionRange` |
| `versions` | Game versions | `versions.parseGame`, `versions.compareGames`, `GameVersion` | `versions.ParseGame`, `versions.CompareGames`, `versions.GameVersion` |
| `catalog` | Index, detail, readmes by language, stats, cache with a stale flag | `catalog.index`, `catalog.detail`, `catalog.readmes`, `catalog.stats`, `Package`, `Detail`, `Cached` | `catalog.Index`, `catalog.Detail`, `catalog.Readmes`, `catalog.Stats`, `catalog.Package`, `catalog.Detail`, `catalog.Cached` |
| `catalog` | Search, sorts, facets (tags, featured tags, categories, licence families) | `catalog.search`, `catalog.facets`, `Query`, `Sort`, `Facets`, `FeaturedTag` | `catalog.Search`, `catalog.Facets`, `catalog.Query`, `catalog.Sort`, `catalog.Facets`, `catalog.FeaturedTag` |
| `catalog` | Offered variants, legacy client variants | `catalog.offeredVariants`, `catalog.installVariant`, `catalog.displayIdentity` | `catalog.OfferedVariants`, `catalog.InstallVariant`, `catalog.DisplayIdentity` |
| `catalog` | The loader list | `catalog.loaderList`, `LoaderList` | `catalog.LoaderList`, `catalog.LoaderList` |
| `catalog` | Game version lists (server `mc/bds`, client `mc/gdk`, `mc/android`) | `catalog.gameVersions` | `catalog.GameVersions` |
| `catalog` | Install planner, setup target | `catalog.decide`, `catalog.setupTarget`, `Decision` | `catalog.Decide`, `catalog.SetupTarget`, `catalog.Decision` |
| `catalog` | Version list of a package | `catalog.packageVersions` | `catalog.PackageVersions` |
| `curseforge` | Packages of CurseForge, with an API key the host gives | `curseforge.fileVersion`, `curseforge.fileGroups` | `curseforge.FileVersion`, `curseforge.FileGroups` |
| `curseforge` | Browsing (page 50, limit 10000) | `curseforge.feed`, `CurseForgeFeed` | `curseforge.Feed`, `curseforge.CurseForgeFeed` |
| `packagefile` | `lip.toml`: parse, serialize, select an entry | `packagefile.parse`, `packagefile.serialize`, `packagefile.selectEntry`, `PackageFile`, `Entry` | `packagefile.Parse`, `packagefile.Serialize`, `packagefile.SelectEntry`, `packagefile.PackageFile`, `packagefile.Entry` |
| `packagefile` | `state.json`, journal and lock | `packagefile.parseState`, `packagefile.serializeState`, `State` | `packagefile.ParseState`, `packagefile.SerializeState`, `packagefile.State` |
| `packagefile` | `init`, migrating `tooth.json` | `packagefile.init`, `packagefile.migrate` | `packagefile.Init`, `packagefile.Migrate` |
| `packagefile` | Draft editor and its checks | `packagefile.check`, `Editor` | `packagefile.Check`, `packagefile.Editor` |
| `engine` | Plan, install, update, uninstall (dry run, ignore scripts, no dependencies) | `Engine.plan`, `Engine.install`, `Engine.update`, `Engine.uninstall`, `Engine`, `Options` | `engine.Engine.Plan`, `engine.Engine.Install`, `engine.Engine.Update`, `engine.Engine.Uninstall`, `engine.Engine`, `engine.Options` |
| `engine` | Installed packages (explicit, implicit) | `Engine.list`, `Engine.packages` | `engine.Engine.List`, `engine.Engine.Packages` |
| `engine` | Recovery | `Engine.recover`, `Engine.hasJournal` | `engine.Engine.Recover`, `engine.Engine.HasJournal` |
| `engine` | Adoption and local content (`<workspace>/.lip/local/<sha256>`) | `Engine.adopt`, `Engine.read`, `Engine.store`, `Engine.importLocalMod`, `Engine.releaseLocalMod` | `engine.Engine.Adopt`, `engine.Engine.Read`, `engine.Engine.Store`, `engine.Engine.ImportLocalMod`, `engine.Engine.ReleaseLocalMod` |
| `engine` | Cache | `Engine.cacheClean`, `Engine.cacheSize` | `engine.Engine.CacheClean`, `engine.Engine.CacheSize` |
| `engine` | Hook policy and confirmation | `HookPolicy`, `HookConfirmation` | `engine.HookPolicy`, `engine.HookConfirmation` |
| `config` | `config.toml` of both scopes (`language`, `run_hooks`, `restart`, ...) | `Store.get`, `Store.set`, `Store.delete`, `Store.list`, `Store`, `Scope` | `config.Store.Get`, `config.Store.Set`, `config.Store.Delete`, `config.Store.List`, `config.Store`, `config.Scope` |
| `config` | GitHub proxy | `config.normalizeGithubProxy`, `config.isValidGithubProxy`, `config.describeGithubProxy`, `config.effectiveGithubProxy`, `config.rewriteGithubUrl`, `config.probeGithubProxy` | `config.NormalizeGithubProxy`, `config.IsValidGithubProxy`, `config.DescribeGithubProxy`, `config.EffectiveGithubProxy`, `config.RewriteGithubUrl`, `config.ProbeGithubProxy` |
| `config` | Region (pure) | `config.isMainlandChina` | `config.IsMainlandChina` |
| `modconfig` | Configuration files of mods | `modconfig.files`, `modconfig.read`, `modconfig.check`, `modconfig.save`, `Report` | `modconfig.Files`, `modconfig.Read`, `modconfig.Check`, `modconfig.Save`, `modconfig.Report` |
| `modconfig` | Their editor | `Editor.set`, `Editor.addMember`, `Editor.addElement`, `Editor.remove`, `Editor.isReadOnly`, `Editor` | `modconfig.Editor.Set`, `modconfig.Editor.AddMember`, `modconfig.Editor.AddElement`, `modconfig.Editor.Remove`, `modconfig.Editor.IsReadOnly`, `modconfig.Editor` |
| `serverfiles` | `server.properties`, typed properties | `serverfiles.parseProperties`, `serverfiles.serializeProperties`, `ServerProperties` | `serverfiles.ParseProperties`, `serverfiles.SerializeProperties`, `serverfiles.ServerProperties` |
| `serverfiles` | `allowlist.json`, `permissions.json` (text edits) | `serverfiles.editAllowlist`, `serverfiles.editPermissions` | `serverfiles.EditAllowlist`, `serverfiles.EditPermissions` |
| `modpack` | Modpacks (kinds `mod`, `behaviorPack`, `resourcePack`, `skinPack`, `world`, `config`, `file`) | `modpack.plan`, `modpack.manifest`, `modpack.write`, `ModpackPlan`, `Kind` | `modpack.Plan`, `modpack.Manifest`, `modpack.Write`, `modpack.ModpackPlan`, `modpack.Kind` |
| `modorder` | Load order of mods (`mods/.load_order.json`) | `modorder.compute`, `modorder.write`, `modorder.load`, `modorder.legacyPreferred` | `modorder.Compute`, `modorder.Write`, `modorder.Load`, `modorder.LegacyPreferred` |
| `sources` | Archive sources (directory, zip) | `DirectorySource`, `ZipSource` | `sources.DirectorySource`, `sources.ZipSource` |
| `sources` | Git remote (User-Agent `git/2.0 (lip)`), object cache | `sources.listRefs`, `sources.listTree`, `sources.fetchBlobs`, `RemoteClient`, `ObjectCache` | `sources.ListRefs`, `sources.ListTree`, `sources.FetchBlobs`, `sources.RemoteClient`, `sources.ObjectCache` |
| `host` | Host interfaces (below) | `GameProvider`, `CommandRunner`, `Reporter`, `Confirmer`, `Environment` | `host.GameProvider`, `host.CommandRunner`, `host.Reporter`, `host.Confirmer`, `host.Environment` |
| every module | Errors (`ERR_*` codes) | `Error` | `lip.Error` |
| every module | Progress | `Progress` | `host.Progress` |

### Common contracts

- **Errors** are `*lip.Error`, whose `Code` is the code (`errors.As`). The codes, `ERR_*`, are one table in `lip-sdk(3)`, the same in
  every SDK; launchers map them to their own texts. Messages may change between releases; do not
  match their text.
- **Progress** is one record, `Progress {id, stage, package, unit, current, total, done}`. Its
  stages are `task`, `resolve`, `git_fetch`, `download`, `extract`, `place`, `scripts`,
  `remove` and `cache_clean`; its units `packages`, `objects`, `blobs` and `bytes`. A `total` of
  0 means unknown.
- **Cancellation**: a `context.Context` as the first parameter; a cancelled operation returns an error that matches `context.Canceled`. A cancelled operation on a workspace is undone as one that
  fails is ([`lip-workspace(7)`](../../prot/lip-workspace.7.scd), "Atomicity").

## Dependency kinds

Every key of the dependencies of a package is classified in this order
([`lip-package(7)`](../../prot/lip-package.7.scd), "Dependency kinds"):

| Kind | Key | Meaning |
|---|---|---|
| Fake | `@modpack` (value `"*"`) | Marks the package as a modpack; never resolved. |
| Short | a key without `/`, such as `LeviLamina` | Read as `github.com/LiteLDev/<key>` (with its `#variant`), then classified again. |
| Virtual | `github.com/LiteLDev/minecraft`; `github.com/LiteLDev/bds[#variant]` | The game of the workspace. `minecraft` is canonical; `bds` is a legacy alias, read as `minecraft` with the build hint of its variant (`windows`, `linux` or none). |
| Normal | anything else | A package, resolved from its source. |

A virtual dependency is never resolved from a repository and has no archives: the SDK never
reads the repositories LiteLDev/minecraft and LiteLDev/bds. It is satisfied by the game that the
host reports for the workspace (`host.GameProvider`, below). Installing the game, or changing its
version, is a call to `GameProvider.Install`, made outside the transaction of the SDK: before it when
installing, after it when uninstalling. A failed transaction after a successful game install
leaves the new game in place. `state.json` records the game as the game, not as a package.
Programs that write package files (`init`, migrating `tooth.json`, modpack export) write
`minecraft`; readers accept `bds`.

## Game versions

The server and the client name their versions by one rule. A build of 3 or 4 numbers, optionally
after `v` or `V`, is the release `a.b.c`, and also the patch `a.b.c-patch.d` when it has a `d`;
when `c` is 1000 or more, it is split into `c / 100` and `d = c % 100`. `versions.ParseGame`
applies it. `catalog.GameVersions` reads the builds of a side and platform from levimc.org: the
server's from `mc/bds/versions/index.json`, the client's from `mc/gdk` and `mc/android`.

## Version lists

The versions of a package whose id is under `github.com/LiteLDev/` come only from the catalogue of
levimc.org: `https://levimc.org/api/v5/mods/<id>/index.json`, its `versions[].version`
(`catalog.PackageVersions`). The SDK never lists the refs or tags of a LiteLDev repository to learn its
versions; an id that the catalogue has no file for has no versions
(`ERR_PKG_VERSION_NOT_FOUND`). The versions of other packages are their git version tags.
Archives are still fetched from their source.

## Host interfaces

The SDK is the platform-neutral part of lip: it has no code that depends on the operating system.
What does is the host's: lip, LeviLauncher and LeviLauncher for Android implement these
interfaces and give them to the SDK.

| Interface | Members | Implemented by |
|---|---|---|
| `host.GameProvider` | `Installed(ctx, workspace) (*versions.GameVersion, error)`; `Install(ctx, workspace, version, buildHint, progress) error`; `Uninstall(ctx, workspace, progress) error` | lip: the server (BDS: downloading a build, the EULA, preparing Wine, the Visual C++ runtime and Rosetta). The launchers: the client. |
| `host.CommandRunner` | `Run(ctx, dir, command, env, output) (exitCode int, err error)` | Each host, with its shell (`sh`, Wine or `cmd`); runs hook commands. |
| `host.Reporter` | Info, Success, Warning, Error, Progress(Progress) | Each host: messages and progress (`Progress`). |
| `host.Confirmer` | `ConfirmHooks(ctx, []HookConfirmation) (bool, error)`; a `HookConfirmation` is `{identity, version, uninstall, commands}` | Each host: asks the user to confirm hook commands. |
| `host.Environment` | AppName, UserAgent, Platform, ConfigDir, CacheDir, DataDir, StateDir, TimeZone, Locales, ProxyFor(url), Getenv(name), Transport | Each host: its name, the directories of config, cache, data and state, the time zone and locales, the proxy of a URL, environment variables and HTTP. |

The SDK keeps only pure helpers: it resolves the proxy of environment variables through
`getEnv`, and decides the region with `isMainlandChina(timeZone, locales)`. The system proxy, the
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
