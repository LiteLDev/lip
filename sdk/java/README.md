# lip SDK for Java

The Java SDK of [lip](https://github.com/LiteLDev/lip): pure JVM code (Java 21 bytecode, Android API 28 compatible)
that LeviLauncher for Android uses for its packages. What it does is what the lip protocol ([`prot/`](../../prot))
defines, and the fixtures of [`conformance/`](../../conformance) check it.

## Using it

The SDK is published through [JitPack](https://jitpack.io) from the tags of this repository, with the version
number that lip and the other SDKs share:

```groovy
// settings.gradle
dependencyResolutionManagement {
    repositories {
        mavenCentral()
        maven { url 'https://jitpack.io' }
    }
}

// build.gradle
dependencies {
    implementation 'com.github.LiteLDev.lip:lip-sdk:vX.Y.Z'
}
```

`jitpack.yml` at the root of the repository builds it: `./gradlew publishToMavenLocal
-Pgroup=com.github.LiteLDev.lip -PlipVersion=<tag>` in this directory. Without these properties the coordinates
are `org.levimc:lip-sdk:0.0.0-SNAPSHOT`. The SDK depends on Gson and OkHttp (`api` dependencies).

Each module of `lip-sdk(3)` is the package `org.levimc.lip.<module>`, such as `org.levimc.lip.catalog`, with
camelCase names; failures are the checked `LipException`.

### Developing against a local copy

To build an app against a checkout of this repository instead, include this directory as a composite build and
substitute it for the published module, for example behind a property:

```groovy
// settings.gradle of the app
if (providers.gradleProperty('lip.local').getOrElse('false') == 'true') {
    includeBuild('../lip/sdk/java') {
        dependencySubstitution {
            substitute module('com.github.LiteLDev.lip:lip-sdk') using project(':')
        }
    }
}
```

and build with `-Plip.local=true`.

### Android

The SDK uses only what Android API level 28 has: `./gradlew check` runs Animal Sniffer against the signature of
API 28 (`net.sf.androidscents.signature:android-api-level-28`), and a check that no class refers to `android.*`
or to JVM-only packages such as `java.net.http`. It needs no core library desugaring at minSdk 28. Its JAR carries
consumer rules for R8 and ProGuard (`META-INF/proguard/lip-sdk.pro`) that keep the classes Gson maps JSON to.

## API

[`lip-sdk(3)`](../../prot/lip-sdk.3.scd) defines the API of every SDK of lip in neutral terms: its modules,
operations, data types, error codes, progress stages and host interfaces. It is normative; this
file only introduces it, and where the two disagree, `lip-sdk(3)` is right.
[`prot/sdk/java/`](../../prot/sdk/java) declares the Java spelling of each item.

The C#, Go and Java SDKs have the same capabilities: every item of `lip-sdk(3)` is in all three,
with the same names (in each language's casing), the same data structures and the same effects
on files and the network. lip, or a launcher such as LeviLauncher, could be built on any of
them. A public item that `lip-sdk(3)` does not declare is not part of the API, and may change in
any release.

### Capabilities

The same table is in the README of each SDK; the last column is the Java spelling.

| Module | Capability | `lip-sdk(3)` | Java |
|---|---|---|---|
| `ids` | Package ids and specs `id[#variant][@version]` | `ids.parseSpec`, `ids.formatSpec`, `ids.packageKey`, `PackageSpec` | `Ids.parseSpec`, `Ids.formatSpec`, `Ids.packageKey`, `PackageSpec` |
| `ids` | Dependency kinds: normal, short, virtual, fake | `ids.classify`, `ids.expandShort`, `Dependency`, `DependencyKind` | `Ids.classify`, `Ids.expandShort`, `Dependency`, `DependencyKind` |
| `ids` | `levimc://` links | `ids.parseDeepLink`, `ids.formatDeepLink`, `ids.packageArgument`, `ids.fromArgs`, `DeepLink` | `Ids.parseDeepLink`, `Ids.formatDeepLink`, `Ids.packageArgument`, `Ids.fromArgs`, `DeepLink` |
| `versions` | SemVer, ranges, prerelease and stable | `versions.parse`, `versions.parseRange`, `versions.compare`, `versions.isPrerelease`, `Version`, `VersionRange` | `Versions.parse`, `Versions.parseRange`, `Versions.compare`, `Versions.isPrerelease`, `Version`, `VersionRange` |
| `versions` | Game versions | `versions.parseGame`, `versions.compareGames`, `GameVersion` | `Versions.parseGame`, `Versions.compareGames`, `GameVersion` |
| `catalog` | Index, detail, readmes by language, stats, cache with a stale flag | `catalog.index`, `catalog.detail`, `catalog.readmes`, `catalog.stats`, `Package`, `Detail`, `Cached` | `Catalog.index`, `Catalog.detail`, `Catalog.readmes`, `Catalog.stats`, `Package`, `Detail`, `Cached` |
| `catalog` | Search, sorts, facets (tags, featured tags, categories, licence families) | `catalog.search`, `catalog.facets`, `Query`, `Sort`, `Facets`, `FeaturedTag` | `Catalog.search`, `Catalog.facets`, `Query`, `Sort`, `Facets`, `FeaturedTag` |
| `catalog` | Offered variants, legacy client variants | `catalog.offeredVariants`, `catalog.installVariant`, `catalog.displayIdentity` | `Catalog.offeredVariants`, `Catalog.installVariant`, `Catalog.displayIdentity` |
| `catalog` | The loader list | `catalog.loaderList`, `LoaderList` | `Catalog.loaderList`, `LoaderList` |
| `catalog` | Game version lists (server `mc/bds`, client `mc/gdk`, `mc/android`) | `catalog.gameVersions` | `Catalog.gameVersions` |
| `catalog` | Install planner, setup target | `catalog.decide`, `catalog.setupTarget`, `Decision` | `Catalog.decide`, `Catalog.setupTarget`, `Decision` |
| `catalog` | Version list of a package | `catalog.packageVersions` | `Catalog.packageVersions` |
| `curseforge` | Packages of CurseForge, with an API key the host gives | `curseforge.fileVersion`, `curseforge.fileGroups` | `CurseForge.fileVersion`, `CurseForge.fileGroups` |
| `curseforge` | Browsing (page 50, limit 10000) | `curseforge.feed`, `CurseForgeFeed` | `CurseForge.feed`, `CurseForgeFeed` |
| `packagefile` | `lip.toml`: parse, serialize, select an entry | `packagefile.parse`, `packagefile.serialize`, `packagefile.selectEntry`, `PackageFile`, `Entry` | `PackageFile.parse`, `PackageFile.serialize`, `PackageFile.selectEntry`, `PackageFile`, `Entry` |
| `packagefile` | `state.json`, journal and lock | `packagefile.parseState`, `packagefile.serializeState`, `State` | `PackageFile.parseState`, `PackageFile.serializeState`, `State` |
| `packagefile` | `init`, migrating `tooth.json` | `packagefile.init`, `packagefile.migrate` | `PackageFile.init`, `PackageFile.migrate` |
| `packagefile` | Draft editor and its checks | `packagefile.check`, `Editor` | `PackageFile.check`, `Editor` |
| `engine` | Plan, install, update, uninstall (dry run, ignore scripts, no dependencies) | `Engine.plan`, `Engine.install`, `Engine.update`, `Engine.uninstall`, `Engine`, `Options` | `Engine.plan`, `Engine.install`, `Engine.update`, `Engine.uninstall`, `Engine`, `Options` |
| `engine` | Installed packages (explicit, implicit) | `Engine.list`, `Engine.packages` | `Engine.list`, `Engine.packages` |
| `engine` | Recovery | `Engine.recover`, `Engine.hasJournal` | `Engine.recover`, `Engine.hasJournal` |
| `engine` | Adoption and local content (`<workspace>/.lip/local/<sha256>`) | `Engine.adopt`, `Engine.read`, `Engine.store`, `Engine.importLocalMod`, `Engine.releaseLocalMod` | `Engine.adopt`, `Engine.read`, `Engine.store`, `Engine.importLocalMod`, `Engine.releaseLocalMod` |
| `engine` | Cache | `Engine.cacheClean`, `Engine.cacheSize` | `Engine.cacheClean`, `Engine.cacheSize` |
| `engine` | Hook policy and confirmation | `HookPolicy`, `HookConfirmation` | `HookPolicy`, `HookConfirmation` |
| `config` | `config.toml` of both scopes (`language`, `run_hooks`, `restart`, ...) | `Store.get`, `Store.set`, `Store.delete`, `Store.list`, `Store`, `Scope` | `Store.get`, `Store.set`, `Store.delete`, `Store.list`, `Store`, `Scope` |
| `config` | GitHub proxy | `config.normalizeGithubProxy`, `config.isValidGithubProxy`, `config.describeGithubProxy`, `config.effectiveGithubProxy`, `config.rewriteGithubUrl`, `config.probeGithubProxy` | `Config.normalizeGithubProxy`, `Config.isValidGithubProxy`, `Config.describeGithubProxy`, `Config.effectiveGithubProxy`, `Config.rewriteGithubUrl`, `Config.probeGithubProxy` |
| `config` | Region (pure) | `config.isMainlandChina` | `Config.isMainlandChina` |
| `modconfig` | Configuration files of mods | `modconfig.files`, `modconfig.read`, `modconfig.check`, `modconfig.save`, `Report` | `ModConfig.files`, `ModConfig.read`, `ModConfig.check`, `ModConfig.save`, `Report` |
| `modconfig` | Their editor | `Editor.set`, `Editor.addMember`, `Editor.addElement`, `Editor.remove`, `Editor.isReadOnly`, `Editor` | `Editor.set`, `Editor.addMember`, `Editor.addElement`, `Editor.remove`, `Editor.isReadOnly`, `Editor` |
| `serverfiles` | `server.properties`, typed properties | `serverfiles.parseProperties`, `serverfiles.serializeProperties`, `ServerProperties` | `ServerFiles.parseProperties`, `ServerFiles.serializeProperties`, `ServerProperties` |
| `serverfiles` | `allowlist.json`, `permissions.json` (text edits) | `serverfiles.editAllowlist`, `serverfiles.editPermissions` | `ServerFiles.editAllowlist`, `ServerFiles.editPermissions` |
| `modpack` | Modpacks (kinds `mod`, `behaviorPack`, `resourcePack`, `skinPack`, `world`, `config`, `file`) | `modpack.plan`, `modpack.manifest`, `modpack.write`, `ModpackPlan`, `Kind` | `Modpack.plan`, `Modpack.manifest`, `Modpack.write`, `ModpackPlan`, `Kind` |
| `modorder` | Load order of mods (`mods/.load_order.json`) | `modorder.compute`, `modorder.write`, `modorder.load`, `modorder.legacyPreferred` | `ModOrder.compute`, `ModOrder.write`, `ModOrder.load`, `ModOrder.legacyPreferred` |
| `sources` | Archive sources (directory, zip) | `DirectorySource`, `ZipSource` | `DirectorySource`, `ZipSource` |
| `sources` | Git remote (User-Agent `git/2.0 (lip)`), object cache | `sources.listRefs`, `sources.listTree`, `sources.fetchBlobs`, `RemoteClient`, `ObjectCache` | `Sources.listRefs`, `Sources.listTree`, `Sources.fetchBlobs`, `RemoteClient`, `ObjectCache` |
| `host` | Host interfaces (below) | `GameProvider`, `CommandRunner`, `Reporter`, `Confirmer`, `Environment` | `GameProvider`, `CommandRunner`, `Reporter`, `Confirmer`, `Environment` |
| every module | Errors (`ERR_*` codes) | `Error` | `LipException` |
| every module | Progress | `Progress` | `Progress` |

### Common contracts

- **Errors** are the checked `LipException`, whose `code()` is the code. The codes, `ERR_*`, are one table in `lip-sdk(3)`, the same in
  every SDK; launchers map them to their own texts. Messages may change between releases; do not
  match their text.
- **Progress** is one record, `Progress {id, stage, package, unit, current, total, done}`. Its
  stages are `task`, `resolve`, `git_fetch`, `download`, `extract`, `place`, `scripts`,
  `remove` and `cache_clean`; its units `packages`, `objects`, `blobs` and `bytes`. A `total` of
  0 means unknown.
- **Cancellation**: a final `Cancel` parameter; a cancelled operation throws `LipException` with the code of a cancellation. A cancelled operation on a workspace is undone as one that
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
host reports for the workspace (`GameProvider`, below). Installing the game, or changing its
version, is a call to `GameProvider.install`, made outside the transaction of the SDK: before it when
installing, after it when uninstalling. A failed transaction after a successful game install
leaves the new game in place. `state.json` records the game as the game, not as a package.
Programs that write package files (`init`, migrating `tooth.json`, modpack export) write
`minecraft`; readers accept `bds`.

## Game versions

The server and the client name their versions by one rule. A build of 3 or 4 numbers, optionally
after `v` or `V`, is the release `a.b.c`, and also the patch `a.b.c-patch.d` when it has a `d`;
when `c` is 1000 or more, it is split into `c / 100` and `d = c % 100`. `Versions.parseGame`
applies it. `Catalog.gameVersions` reads the builds of a side and platform from levimc.org: the
server's from `mc/bds/versions/index.json`, the client's from `mc/gdk` and `mc/android`.

## Version lists

The versions of a package whose id is under `github.com/LiteLDev/` come only from the catalogue of
levimc.org: `https://levimc.org/api/v5/mods/<id>/index.json`, its `versions[].version`
(`Catalog.packageVersions`). The SDK never lists the refs or tags of a LiteLDev repository to learn its
versions; an id that the catalogue has no file for has no versions
(`ERR_PKG_VERSION_NOT_FOUND`). The versions of other packages are their git version tags.
Archives are still fetched from their source.

## Host interfaces

The SDK is the platform-neutral part of lip: it has no code that depends on the operating system.
What does is the host's: lip, LeviLauncher and LeviLauncher for Android implement these
interfaces and give them to the SDK.

| Interface | Members | Implemented by |
|---|---|---|
| `GameProvider` | `installed(workspace, cancel) → Optional<GameVersion>`; `install(workspace, version, buildHint, progress, cancel)`; `uninstall(workspace, progress, cancel)` | lip: the server (BDS: downloading a build, the EULA, preparing Wine, the Visual C++ runtime and Rosetta). The launchers: the client. |
| `CommandRunner` | `run(dir, command, env, output, cancel) → int` | Each host, with its shell (`sh`, Wine or `cmd`); runs hook commands. |
| `Reporter` | info, success, warning, error, progress(Progress) | Each host: messages and progress (`Progress`). |
| `Confirmer` | `confirmHooks(List<HookConfirmation>) → boolean`; a `HookConfirmation` is `{identity, version, uninstall, commands}` | Each host: asks the user to confirm hook commands. |
| `Environment` | appName, userAgent, platform, configDir, cacheDir, dataDir, stateDir, timeZone, locales, proxyFor(url), getEnv(name), the HTTP client | Each host: its name, the directories of config, cache, data and state, the time zone and locales, the proxy of a URL, environment variables and HTTP. |

The SDK keeps only pure helpers: it resolves the proxy of environment variables through
`getEnv`, and decides the region with `isMainlandChina(timeZone, locales)`. The system proxy, the
system time zone and locales, the directories of the operating system, process trees, Wine,
the Visual C++ runtime, Rosetta, running the server (`lip run`), restart policies and setting
up the system belong to the hosts. Of the effects in
[`prot/effects.yaml`](../../prot/effects.yaml), the SDK touches only those that are not marked
as the host's.

## Tests

```sh
./gradlew check
```

`check` runs the tests, Animal Sniffer and the check of the packages that the classes refer to.
[CONTRIBUTING.md](../../CONTRIBUTING.md) says how to run the tests of all three SDKs.

### Conformance

The tests read `../../conformance` through the system property `lip.conformance`, which `build.gradle` sets.
The cases that the SDK fails are listed, each with a reason, in `conformance-known-failures.txt`. The list may
only shrink: a test fails when a case that is not listed fails, when a listed case passes (remove its line) and
when a listed case does not exist.

## License

LGPL-3.0-only: see `LICENSE`, `../../COPYING.LESSER` and `../../COPYING`. Parts of the SDK originate from
LeviLauncher for Android under the Apache License, version 2.0; `NOTICE` lists them.
