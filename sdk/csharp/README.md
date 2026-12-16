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
| `ids` | Package ids and specs `id[#variant][@version]` | `ids.parseSpec`, `ids.formatSpec`, `ids.packageKey`, `PackageSpec` | `Ids.ParseSpec`, `Ids.FormatSpec`, `Ids.PackageKey`, `PackageSpec` |
| `ids` | Dependency kinds: normal, short, virtual, fake | `ids.classify`, `ids.expandShort`, `Dependency`, `DependencyKind` | `Ids.Classify`, `Ids.ExpandShort`, `Dependency`, `DependencyKind` |
| `ids` | `levimc://` links | `ids.parseDeepLink`, `ids.formatDeepLink`, `ids.packageArgument`, `ids.fromArgs`, `DeepLink` | `Ids.ParseDeepLink`, `Ids.FormatDeepLink`, `Ids.PackageArgument`, `Ids.FromArgs`, `DeepLink` |
| `versions` | SemVer, ranges, prerelease and stable | `versions.parse`, `versions.parseRange`, `versions.compare`, `versions.isPrerelease`, `Version`, `VersionRange` | `Versions.Parse`, `Versions.ParseRange`, `Versions.Compare`, `Versions.IsPrerelease`, `Version`, `VersionRange` |
| `versions` | Game versions | `versions.parseGame`, `versions.compareGames`, `GameVersion` | `Versions.ParseGame`, `Versions.CompareGames`, `GameVersion` |
| `catalog` | Index, detail, readmes by language, stats, cache with a stale flag | `catalog.index`, `catalog.detail`, `catalog.readmes`, `catalog.stats`, `Package`, `Detail`, `Cached` | `Catalog.IndexAsync`, `Catalog.DetailAsync`, `Catalog.ReadmesAsync`, `Catalog.StatsAsync`, `Package`, `Detail`, `Cached` |
| `catalog` | Search, sorts, facets (tags, featured tags, categories, licence families) | `catalog.search`, `catalog.facets`, `Query`, `Sort`, `Facets`, `FeaturedTag` | `Catalog.Search`, `Catalog.Facets`, `Query`, `Sort`, `Facets`, `FeaturedTag` |
| `catalog` | Offered variants, legacy client variants | `catalog.offeredVariants`, `catalog.installVariant`, `catalog.displayIdentity` | `Catalog.OfferedVariants`, `Catalog.InstallVariant`, `Catalog.DisplayIdentity` |
| `catalog` | The loader list | `catalog.loaderList`, `LoaderList` | `Catalog.LoaderListAsync`, `LoaderList` |
| `catalog` | Game version lists (server `mc/bds`, client `mc/gdk`, `mc/android`) | `catalog.gameVersions` | `Catalog.GameVersionsAsync` |
| `catalog` | Install planner, setup target | `catalog.decide`, `catalog.setupTarget`, `Decision` | `Catalog.Decide`, `Catalog.SetupTarget`, `Decision` |
| `catalog` | Version list of a package | `catalog.packageVersions` | `Catalog.PackageVersionsAsync` |
| `curseforge` | Packages of CurseForge, with an API key the host gives | `curseforge.fileVersion`, `curseforge.fileGroups` | `CurseForge.FileVersionAsync`, `CurseForge.FileGroupsAsync` |
| `curseforge` | Browsing (page 50, limit 10000) | `curseforge.feed`, `CurseForgeFeed` | `CurseForge.FeedAsync`, `CurseForgeFeed` |
| `packagefile` | `lip.toml`: parse, serialize, select an entry | `packagefile.parse`, `packagefile.serialize`, `packagefile.selectEntry`, `PackageFile`, `Entry` | `PackageFile.Parse`, `PackageFile.Serialize`, `PackageFile.SelectEntry`, `PackageFile`, `Entry` |
| `packagefile` | `state.json`, journal and lock | `packagefile.parseState`, `packagefile.serializeState`, `State` | `PackageFile.ParseState`, `PackageFile.SerializeState`, `State` |
| `packagefile` | `init`, migrating `tooth.json` | `packagefile.init`, `packagefile.migrate` | `PackageFile.InitAsync`, `PackageFile.MigrateAsync` |
| `packagefile` | Draft editor and its checks | `packagefile.check`, `Editor` | `PackageFile.Check`, `Editor` |
| `engine` | Plan, install, update, uninstall (dry run, ignore scripts, no dependencies) | `Engine.plan`, `Engine.install`, `Engine.update`, `Engine.uninstall`, `Engine`, `Options` | `Engine.PlanAsync`, `Engine.InstallAsync`, `Engine.UpdateAsync`, `Engine.UninstallAsync`, `Engine`, `Options` |
| `engine` | Installed packages (explicit, implicit) | `Engine.list`, `Engine.packages` | `Engine.ListAsync`, `Engine.PackagesAsync` |
| `engine` | Recovery | `Engine.recover`, `Engine.hasJournal` | `Engine.RecoverAsync`, `Engine.HasJournal` |
| `engine` | Adoption and local content (`<workspace>/.lip/local/<sha256>`) | `Engine.adopt`, `Engine.read`, `Engine.store`, `Engine.importLocalMod`, `Engine.releaseLocalMod` | `Engine.AdoptAsync`, `Engine.ReadAsync`, `Engine.StoreAsync`, `Engine.ImportLocalModAsync`, `Engine.ReleaseLocalModAsync` |
| `engine` | Cache | `Engine.cacheClean`, `Engine.cacheSize` | `Engine.CacheCleanAsync`, `Engine.CacheSizeAsync` |
| `engine` | Hook policy and confirmation | `HookPolicy`, `HookConfirmation` | `HookPolicy`, `HookConfirmation` |
| `config` | `config.toml` of both scopes (`language`, `run_hooks`, `restart`, ...) | `Store.get`, `Store.set`, `Store.delete`, `Store.list`, `Store`, `Scope` | `Store.GetAsync`, `Store.SetAsync`, `Store.DeleteAsync`, `Store.ListAsync`, `Store`, `Scope` |
| `config` | GitHub proxy | `config.normalizeGithubProxy`, `config.isValidGithubProxy`, `config.describeGithubProxy`, `config.effectiveGithubProxy`, `config.rewriteGithubUrl`, `config.probeGithubProxy` | `Config.NormalizeGithubProxy`, `Config.IsValidGithubProxy`, `Config.DescribeGithubProxy`, `Config.EffectiveGithubProxy`, `Config.RewriteGithubUrl`, `Config.ProbeGithubProxyAsync` |
| `config` | Region (pure) | `config.isMainlandChina` | `Config.IsMainlandChina` |
| `modconfig` | Configuration files of mods | `modconfig.files`, `modconfig.read`, `modconfig.check`, `modconfig.save`, `Report` | `ModConfig.FilesAsync`, `ModConfig.ReadAsync`, `ModConfig.Check`, `ModConfig.SaveAsync`, `Report` |
| `modconfig` | Their editor | `Editor.set`, `Editor.addMember`, `Editor.addElement`, `Editor.remove`, `Editor.isReadOnly`, `Editor` | `Editor.Set`, `Editor.AddMember`, `Editor.AddElement`, `Editor.Remove`, `Editor.IsReadOnly`, `Editor` |
| `serverfiles` | `server.properties`, typed properties | `serverfiles.parseProperties`, `serverfiles.serializeProperties`, `ServerProperties` | `ServerFiles.ParseProperties`, `ServerFiles.SerializeProperties`, `ServerProperties` |
| `serverfiles` | `allowlist.json`, `permissions.json` (text edits) | `serverfiles.editAllowlist`, `serverfiles.editPermissions` | `ServerFiles.EditAllowlist`, `ServerFiles.EditPermissions` |
| `modpack` | Modpacks (kinds `mod`, `behaviorPack`, `resourcePack`, `skinPack`, `world`, `config`, `file`) | `modpack.plan`, `modpack.manifest`, `modpack.write`, `ModpackPlan`, `Kind` | `Modpack.PlanAsync`, `Modpack.Manifest`, `Modpack.WriteAsync`, `ModpackPlan`, `Kind` |
| `modorder` | Load order of mods (`mods/.load_order.json`) | `modorder.compute`, `modorder.write`, `modorder.load`, `modorder.legacyPreferred` | `ModOrder.ComputeAsync`, `ModOrder.WriteAsync`, `ModOrder.LoadAsync`, `ModOrder.LegacyPreferredAsync` |
| `sources` | Archive sources (directory, zip) | `DirectorySource`, `ZipSource` | `DirectorySource`, `ZipSource` |
| `sources` | Git remote (User-Agent `git/2.0 (lip)`), object cache | `sources.listRefs`, `sources.listTree`, `sources.fetchBlobs`, `RemoteClient`, `ObjectCache` | `Sources.ListRefsAsync`, `Sources.ListTreeAsync`, `Sources.FetchBlobsAsync`, `RemoteClient`, `ObjectCache` |
| `host` | Host interfaces (below) | `GameProvider`, `CommandRunner`, `Reporter`, `Confirmer`, `Environment` | `IGameProvider`, `ICommandRunner`, `IReporter`, `IConfirmer`, `IEnvironment` |
| every module | Errors (`ERR_*` codes) | `Error` | `LipException` |
| every module | Progress | `Progress` | `Progress` |

### Common contracts

- **Errors** are `LipException`, whose `Code` is the code. The codes, `ERR_*`, are one table in `lip-sdk(3)`, the same in
  every SDK; launchers map them to their own texts. Messages may change between releases; do not
  match their text.
- **Progress** is one record, `Progress {id, stage, package, unit, current, total, done}`. Its
  stages are `task`, `resolve`, `git_fetch`, `download`, `extract`, `place`, `scripts`,
  `remove` and `cache_clean`; its units `packages`, `objects`, `blobs` and `bytes`. A `total` of
  0 means unknown.
- **Cancellation**: methods that do I/O end in `Async` and take a final `CancellationToken`; a cancelled operation throws `OperationCanceledException`. A cancelled operation on a workspace is undone as one that
  fails is ([`lip-workspace(7)`](https://github.com/LiteLDev/lip/blob/main/prot/lip-workspace.7.scd), "Atomicity").

## Dependency kinds

Every key of the dependencies of a package is classified in this order
([`lip-package(7)`](https://github.com/LiteLDev/lip/blob/main/prot/lip-package.7.scd), "Dependency kinds"):

| Kind | Key | Meaning |
|---|---|---|
| Fake | `@modpack` (value `"*"`) | Marks the package as a modpack; never resolved. |
| Short | a key without `/`, such as `LeviLamina` | Read as `github.com/LiteLDev/<key>` (with its `#variant`), then classified again. |
| Virtual | `github.com/LiteLDev/minecraft`; `github.com/LiteLDev/bds[#variant]` | The game of the workspace. `minecraft` is canonical; `bds` is a legacy alias, read as `minecraft` with the build hint of its variant (`windows`, `linux` or none). |
| Normal | anything else | A package, resolved from its source. |

A virtual dependency is never resolved from a repository and has no archives: the SDK never
reads the repositories LiteLDev/minecraft and LiteLDev/bds. It is satisfied by the game that the
host reports for the workspace (`IGameProvider`, below). Installing the game, or changing its
version, is a call to `IGameProvider.InstallAsync`, made outside the transaction of the SDK: before it when
installing, after it when uninstalling. A failed transaction after a successful game install
leaves the new game in place. `state.json` records the game as the game, not as a package.
Programs that write package files (`init`, migrating `tooth.json`, modpack export) write
`minecraft`; readers accept `bds`.

## Game versions

The server and the client name their versions by one rule. A build of 3 or 4 numbers, optionally
after `v` or `V`, is the release `a.b.c`, and also the patch `a.b.c-patch.d` when it has a `d`;
when `c` is 1000 or more, it is split into `c / 100` and `d = c % 100`. `Versions.ParseGame`
applies it. `Catalog.GameVersionsAsync` reads the builds of a side and platform from levimc.org: the
server's from `mc/bds/versions/index.json`, the client's from `mc/gdk` and `mc/android`.

## Version lists

The versions of a package whose id is under `github.com/LiteLDev/` come only from the catalogue of
levimc.org: `https://levimc.org/api/v5/mods/<id>/index.json`, its `versions[].version`
(`Catalog.PackageVersionsAsync`). The SDK never lists the refs or tags of a LiteLDev repository to learn its
versions; an id that the catalogue has no file for has no versions
(`ERR_PKG_VERSION_NOT_FOUND`). The versions of other packages are their git version tags.
Archives are still fetched from their source.

## Host interfaces

The SDK is the platform-neutral part of lip: it has no code that depends on the operating system.
What does is the host's: lip, LeviLauncher and LeviLauncher for Android implement these
interfaces and give them to the SDK.

| Interface | Members | Implemented by |
|---|---|---|
| `IGameProvider` | `InstalledAsync(workspace, cancellationToken) → GameVersion?`; `InstallAsync(workspace, version, buildHint, progress, cancellationToken)`; `UninstallAsync(workspace, progress, cancellationToken)` | lip: the server (BDS: downloading a build, the EULA, preparing Wine, the Visual C++ runtime and Rosetta). The launchers: the client. |
| `ICommandRunner` | `RunAsync(dir, command, env, output, cancellationToken) → int` | Each host, with its shell (`sh`, Wine or `cmd`); runs hook commands. |
| `IReporter` | Info, Success, Warning, Error, Progress(Progress) | Each host: messages and progress (`Progress`). |
| `IConfirmer` | `ConfirmHooksAsync(IReadOnlyList<HookConfirmation>, cancellationToken) → bool`; a `HookConfirmation` is `{identity, version, uninstall, commands}` | Each host: asks the user to confirm hook commands. |
| `IEnvironment` | AppName, UserAgent, Platform, ConfigDir, CacheDir, DataDir, StateDir, TimeZone, Locales, ProxyFor(url), GetEnv(name), HttpHandler | Each host: its name, the directories of config, cache, data and state, the time zone and locales, the proxy of a URL, environment variables and HTTP. |

The SDK keeps only pure helpers: it resolves the proxy of environment variables through
`getEnv`, and decides the region with `isMainlandChina(timeZone, locales)`. The system proxy, the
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
