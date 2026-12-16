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
| `ids` | Package ids, variants, identities | `ids.isValidId`, `ids.isValidVariant`, `ids.packageKey`, `ids.identity`, `ids.displayId` | `Ids.isValidId`, `Ids.isValidVariant`, `Ids.packageKey`, `Ids.identity`, `Ids.displayId` |
| `ids` | Package specs `id[#variant][@version]` | `ids.parseSpec`, `PackageSpec` | `Ids.parseSpec`, `PackageSpec` |
| `ids` | Dependency kinds: fake, short, virtual, normal | `ids.classifyDependency`, `DependencyKey` | `Ids.classifyDependency`, `DependencyKey` |
| `ids` | `levimc://` links | `ids.parseLink`, `ids.formatLink`, `ids.isLink`, `ids.linkFromArgs`, `DeepLink.packageArgument`, `DeepLink` | `Ids.parseLink`, `Ids.formatLink`, `Ids.isLink`, `Ids.linkFromArgs`, `DeepLink.packageArgument`, `DeepLink` |
| `versions` | SemVer, ranges, prerelease and stable | `versions.parse`, `versions.compare`, `versions.isPrerelease`, `versions.isStable`, `versions.satisfies`, `SemVer` | `Versions.parse`, `Versions.compare`, `Versions.isPrerelease`, `Versions.isStable`, `Versions.satisfies`, `SemVer` |
| `versions` | Game versions | `versions.parseGame`, `versions.gameSatisfies`, `versions.gamesEqual`, `GameVersion` | `Versions.parseGame`, `Versions.gameSatisfies`, `Versions.gamesEqual`, `GameVersion` |
| `catalog` | Client, index, detail, stats, cache with a stale flag | `catalog.open`, `CatalogClient.load`, `CatalogClient.detail`, `CatalogClient.stats`, `CatalogClient`, `CatalogIndex`, `Package`, `Detail` | `Catalog.open`, `CatalogClient.load`, `CatalogClient.detail`, `CatalogClient.stats`, `CatalogClient`, `CatalogIndex`, `Package`, `Detail` |
| `catalog` | Search, sorts, facets (tags, featured tags, categories, licence families) | `catalog.search`, `catalog.facets`, `catalog.categories`, `catalog.licenseFamily`, `catalog.sorts`, `catalog.featuredTags`, `Query`, `FeaturedTag` | `Catalog.search`, `Catalog.facets`, `Catalog.categories`, `Catalog.licenseFamily`, `Catalog.SORTS`, `Catalog.FEATURED_TAGS`, `Query`, `FeaturedTag` |
| `catalog` | Offered variants, legacy client variants | `catalog.offeredVariants`, `catalog.installVariant`, `catalog.legacyClientBase` | `Catalog.offeredVariants`, `Catalog.installVariant`, `Catalog.legacyClientBase` |
| `catalog` | Compatibility, the loader list | `catalog.fits`, `catalog.runsOn`, `CatalogClient.loaderList`, `LoaderList` | `Catalog.fits`, `Catalog.runsOn`, `CatalogClient.loaderList`, `LoaderList` |
| `catalog` | Game versions of a side and platform | `CatalogClient.gameVersions` | `CatalogClient.gameVersions` |
| `catalog` | Versions a catalogue file lists (for user interfaces only) | `CatalogClient.versionList` | `CatalogClient.versionList` |
| `catalog` | Install planner, setup target | `catalog.decide`, `catalog.setupTarget`, `InstallPlan`, `SetupTarget` | `Catalog.decide`, `Catalog.setupTarget`, `InstallPlan`, `SetupTarget` |
| `curseforge` | Packages of CurseForge, with the API key the host gives | `curseforge.open`, `CurseForgeClient.packages`, `curseforge.fileVersion`, `curseforge.fileGroups` | `CurseForge.open`, `CurseForgeClient.packages`, `CurseForge.fileVersion`, `CurseForge.fileGroups` |
| `curseforge` | Browsing (pages of 50, at most 10000) | `CurseForgeClient.browse`, `CurseForgeFeed` | `CurseForgeClient.browse`, `CurseForgeFeed` |
| `packagefile` | `lip.toml`: parse, serialize, select an entry | `packagefile.parse`, `PackageFile.serialize`, `PackageFile.selectEntry`, `PackageFile`, `Entry` | `PackageFile.parse`, `PackageFile.serialize`, `PackageFile.selectEntry`, `PackageFile`, `Entry` |
| `packagefile` | `state.json`, journal and lock | `packagefile.readState`, `packagefile.stateFileName`, `packagefile.journalFileName`, `packagefile.lockFileName`, `StateFile`, `StateGame` | `PackageFile.readState`, `PackageFile.STATE_FILE_NAME`, `PackageFile.JOURNAL_FILE_NAME`, `PackageFile.LOCK_FILE_NAME`, `StateFile`, `StateGame` |
| `packagefile` | `init`, migrating `tooth.json` | `packagefile.init`, `packagefile.migrate` | `PackageFile.init`, `PackageFile.migrate` |
| `packagefile` | The editor of a package file | `Draft.check`, `Draft.set`, `Draft.save`, `Draft` | `Draft.check`, `Draft.set`, `Draft.save`, `Draft` |
| `engine` | Plan, install, update, uninstall (dry run, ignore scripts, no dependencies, may change the game) | `engine.open`, `Engine.plan`, `Engine.install`, `Engine.update`, `Engine.uninstall`, `OperationOptions` | `Engine.open`, `Engine.plan`, `Engine.install`, `Engine.update`, `Engine.uninstall`, `OperationOptions` |
| `engine` | Installed packages (explicit, implicit), the game | `Engine.list`, `Engine.packages`, `Engine.game` | `Engine.list`, `Engine.packages`, `Engine.game` |
| `engine` | Recovery | `Engine.hasJournal`, `Engine.recover` | `Engine.hasJournal`, `Engine.recover` |
| `engine` | Adoption and local content (`<workspace>/.lip/local/<sha256>`) | `Engine.adopt`, `engine.readLocal`, `Engine.store`, `Engine.importLocalMod`, `Engine.releaseLocalMod` | `Engine.adopt`, `Engine.readLocal`, `Engine.store`, `Engine.importLocalMod`, `Engine.releaseLocalMod` |
| `engine` | Cache | `Engine.cacheClean`, `Engine.cacheSize` | `Engine.cacheClean`, `Engine.cacheSize` |
| `engine` | Hook confirmation | `HookConfirmation` | `HookConfirmation` |
| `config` | `config.toml` of both scopes | `config.open`, `ConfigStore.get`, `ConfigStore.list`, `ConfigStore.set`, `ConfigStore.delete`, `Scope`, `config.language`, `config.runHooks`, `config.restart`, `config.githubProxy` | `Config.open`, `ConfigStore.get`, `ConfigStore.list`, `ConfigStore.set`, `ConfigStore.delete`, `Scope`, `Config.LANGUAGE`, `Config.RUN_HOOKS`, `Config.RESTART`, `Config.GITHUB_PROXY` |
| `config` | GitHub proxy | `config.normalizeGithubProxy`, `config.isValidGithubProxy`, `config.describeGithubProxy`, `config.effectiveGithubProxy`, `config.probe` | `Config.normalizeGithubProxy`, `Config.isValidGithubProxy`, `Config.describeGithubProxy`, `Config.effectiveGithubProxy`, `Config.probe` |
| `config` | Region and the proxy of environment variables (pure) | `config.isMainlandChina`, `config.proxyFromEnvironment` | `Config.isMainlandChina`, `Config.proxyFromEnvironment` |
| `modconfig` | Configuration files of mods | `modconfig.files`, `modconfig.read`, `modconfig.check`, `modconfig.save`, `SchemaSource`, `Report` | `ModConfig.files`, `ModConfig.read`, `ModConfig.check`, `ModConfig.save`, `SchemaSource`, `Report` |
| `modconfig` | Their editor | `ConfigEditor.set`, `ConfigEditor.addMember`, `ConfigEditor.addElement`, `ConfigEditor.remove`, `ConfigEditor.isReadOnly` | `ConfigEditor.set`, `ConfigEditor.addMember`, `ConfigEditor.addElement`, `ConfigEditor.remove`, `ConfigEditor.isReadOnly` |
| `serverfiles` | `server.properties`, typed properties | `serverfiles.parseProperties`, `ServerProperties.get`, `ServerProperties.set`, `ServerProperties.serialize`, `serverfiles.properties` | `ServerFiles.parseProperties`, `ServerProperties.get`, `ServerProperties.set`, `ServerProperties.serialize`, `ServerFiles.PROPERTIES` |
| `serverfiles` | `allowlist.json`, `permissions.json` (text edits) | `serverfiles.addPlayer`, `serverfiles.removePlayer`, `Player` | `ServerFiles.addPlayer`, `ServerFiles.removePlayer`, `Player` |
| `modpack` | Modpacks (kinds `mod`, `behaviorPack`, `resourcePack`, `skinPack`, `world`, `config`, `file`) | `modpack.plan`, `ModpackPlan.manifest`, `ModpackPlan.write`, `ModpackPlan`, `Kind` | `Modpack.plan`, `ModpackPlan.manifest`, `ModpackPlan.write`, `ModpackPlan`, `Kind` |
| `modorder` | Load order of mods (`mods/.load_order.json`) | `modorder.compute`, `modorder.write`, `modorder.load`, `modorder.legacyPreferred` | `ModOrder.compute`, `ModOrder.write`, `ModOrder.load`, `ModOrder.legacyPreferred` |
| `sources` | Archive sources (directory, zip) | `sources.directory`, `sources.zip`, `ArchiveSource` | `Sources.directory`, `Sources.zip`, `ArchiveSource` |
| `sources` | Git remote (User-Agent `git/2.0 (<appName>)`), object cache | `GitRemote.listRefs`, `GitRemote.listTree`, `GitRemote.fetchBlobs`, `GitRemote`, `ObjectCache` | `GitRemote.listRefs`, `GitRemote.listTree`, `GitRemote.fetchBlobs`, `GitRemote`, `ObjectCache` |
| `host` | Host interfaces (below) | `Host`, `GameProvider`, `CommandRunner`, `Reporter`, `Confirmer`, `Environment` | `Host`, `GameProvider`, `CommandRunner`, `Reporter`, `Confirmer`, `Environment` |
| every module | Errors (`ERR_*` codes) | `Error` | `LipException` |
| every module | Progress | `Progress` | `Progress` |

### Common contracts

- **Errors** are the checked `LipException`, whose `code()` is the code. The codes, `ERR_*`, are one table in `lip-sdk(3)`, the same in
  every SDK; launchers map them to their own texts. Messages may change between releases; do not
  match their text.
- **Progress** is one record, `Progress {id, stage, package, unit, current, total, done}`. Its
  stages are `task`, `resolve`, `git_fetch`, `download`, `extract`, `place`, `scripts`,
  `remove` and `cache_clean`; its units `packages`, `objects`, `blobs`, `bytes`, `files` and
  `commands`. A `total` of
  0 means unknown.
- **Cancellation**: every I/O operation has a final `Cancel` parameter. A cancelled operation fails with
  `ERR_PKG_TASK_CANCELLED`; a cancelled operation on a workspace is undone as one that fails is ([`lip-workspace(7)`](../../prot/lip-workspace.7.scd), "Atomicity").

## Dependency kinds

`Ids.classifyDependency` classifies every key of the dependencies of a package, in this order
([`lip-package(7)`](../../prot/lip-package.7.scd), "Dependency kinds"):

| Kind | Key | Meaning |
|---|---|---|
| Fake | any key that starts with `@` | A marker, never resolved. `@modpack = "*"` marks a modpack; `@library = "*"` marks a prerequisite library, which the catalogue and the launchers may class as a library (it changes nothing in resolution). A defined fake dependency with a value other than `"*"` is invalid; any other `@` key is ignored, whatever its value. |
| Short | a key without `/`, such as `LeviLamina` | Read as `github.com/LiteLDev/<key>` (with its `#variant`), then classified again. |
| Virtual | `github.com/LiteLDev/minecraft[#variant]`; `github.com/LiteLDev/bds[#variant]` | The game of the workspace. `minecraft` is canonical; its variant, `""`, `windows` or `linux`, is the build of the server (the client takes only `""`), and any other variant is invalid. `bds` is a legacy alias of `minecraft` with the same variants: `bds#linux` is `minecraft#linux`. |
| Normal | anything else | A package, resolved from its source. |

A virtual dependency is never resolved from a repository and has no archives: the SDK never
reads the repositories LiteLDev/minecraft and LiteLDev/bds. It is satisfied by the game that the
host reports for the workspace (`GameProvider`, below). Programs that write package files (`init`,
migrating `tooth.json`, modpack export, setting up) write `minecraft[#variant]`; readers accept
both.

## The game

The game is bound to its workspace and is not a package. When installing or updating needs a game
that the workspace does not have, or a newer one, the SDK first asks the host
(`Confirmer.confirmGame`). If the host agrees, the SDK calls `GameProvider.install` before its transaction
starts; if it declines, the operation fails with `ERR_PKG_GAME_VERSION_UNSUPPORTED` and changes
nothing. A failed transaction after a successful game install leaves the new game in place. The
SDK never removes the game: uninstalling packages, even all of them, leaves the game, its files
and its record unchanged. `state.json` records the game as `game {build, build_hint}`, not as a
package; a `bds` package record of an older state file is read as the game.

## Game versions

The server and the client name their versions by one rule. A build of 3 or 4 numbers, optionally
after `v` or `V`, is the release `a.b.c`, and also the patch `a.b.c-patch.d` when it has a `d`;
when `c` is 1000 or more, it is split into `c / 100` and `d = c % 100`. `Versions.parseGame`
applies it.

## Version lists

- **The game** is the only thing whose versions come from levimc.org: `CatalogClient.gameVersions` reads
  the builds of the server from `https://levimc.org/api/v5/mc/bds/versions/index.json`, and those
  of the client from `mc/gdk` and `mc/android`.
- **Every other package**, LiteLDev packages such as LeviLamina included, takes its versions and
  archives from its source, as a third-party package does: the version tags of its git
  repository, or CurseForge for its own ids. LeviLamina has no special case in resolution or
  installation.
- `CatalogClient.versionList` gives the versions that a file of the catalogue lists. It is a read for user
  interfaces, never a rule of resolution.

## Host interfaces

The SDK is the platform-neutral part of lip: it has no code that depends on the operating system.
What does is the host's: lip, LeviLauncher and LeviLauncher for Android implement these
interfaces and give them to the SDK. The interfaces are the same in the three SDKs.

| Interface | Members | Implemented by |
|---|---|---|
| `GameProvider` | `installed(workspace, cancel) → GameVersion (null when none)`; `install(workspace, version, buildHint, progress, cancel)` | lip: the server (BDS: downloading a build, the EULA, preparing Wine, the Visual C++ runtime and Rosetta; `minecraft#linux` is the Linux build). The launchers: the client. There is no member to remove the game. |
| `CommandRunner` | `run(dir, command, env, output, cancel) → int` | Each host, with its shell (`sh`, Wine or `cmd`), on the platform of the workspace, which it knows; runs hook commands. |
| `Reporter` | info, success, warning, error, progress(Progress) | Each host: messages and progress (`Progress`). |
| `Confirmer` | `confirmHooks(List<HookConfirmation>, cancel) → boolean`; `confirmGame(GameVersion current, GameVersion wanted, cancel) → boolean (current may be null)`. A `HookConfirmation` is `{identity, version, uninstall, commands}` | Each host: asks the user to confirm hook commands, and whether to install or upgrade the game. |
| `Environment` | appName, userAgent, platform, configDir, cacheDir, dataDir, stateDir, timeZone, locales, proxyFor(url), getEnv(name), the HTTP client | Each host: its name, the directories of config, cache, data and state, the time zone and locales, the proxy of a URL, environment variables and HTTP. |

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
