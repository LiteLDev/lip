# lip SDK for Java

The Java SDK of [lip](https://github.com/LiteLDev/lip): pure JVM code (Java 21 bytecode, Android API 28 compatible)
that LeviLauncher for Android uses for its packages. What it does is what the lip protocol ([`protocol/`](../../protocol))
defines, and the fixtures of [`tests/sdk/conformance/`](../../tests/sdk/conformance) check it.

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
    implementation 'com.github.LiteLDev:lip:vX.Y.Z'
}
```

`jitpack.yml` at the root of the repository builds it: `./gradlew publishToMavenLocal
-Pgroup=com.github.LiteLDev -PlipArtifactId=lip -PlipVersion=<tag>` in this directory. Without these properties the coordinates
are `org.levimc:lip-sdk:0.0.0-SNAPSHOT`. The SDK depends on Gson and OkHttp (`api` dependencies).

Each module of `lip-sdk(3)` is the package `org.levimc.lip.<module>`, such as `org.levimc.lip.catalog`, with
camelCase names; failures are the checked `LipException`.

When migrating callers of `Ids.formatLink(link)`, catch or declare `LipException` as for
`Ids.parseLink(uri)`. An invalid link, including one longer than 2048 characters after encoding,
fails with `ErrorCodes.ERR_PKG_INVALID_ARGUMENT`.

### Developing against a local copy

To build an app against a checkout of this repository instead, include this directory as a composite build and
substitute it for the published module, for example behind a property:

```groovy
// settings.gradle of the app
if (providers.gradleProperty('lip.local').getOrElse('false') == 'true') {
    includeBuild('../lip/sdk/java') {
        dependencySubstitution {
            substitute module('com.github.LiteLDev:lip') using project(':')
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

[`lip-sdk(3)`](../../protocol/lip-sdk.3.scd) defines the API of every SDK of lip in neutral terms: its modules,
operations, data types, error codes, progress stages and host interfaces. It is normative; this
file only introduces it, and where the two disagree, `lip-sdk(3)` is right.
[`protocol/sdk/java/`](../../protocol/sdk/java) declares the Java spelling of each item.

The C#, Go and Java SDKs have the same capabilities: every item of `lip-sdk(3)` is in all three,
with the same names (in each language's casing), the same data structures and the same effects
on files and the network. lip, or a launcher such as LeviLauncher, could be built on any of
them. A public item that `lip-sdk(3)` does not declare is not part of the API, and may change in
any release.

### Capabilities

The same table is in the README of each SDK. The `lip-sdk(3)` column names each item as
`lip-sdk(3)` does; the last column gives the public name that the Java SDK exports for it today,
and — marks an item that it does not have yet.

| Module | Capability | `lip-sdk(3)` | Java |
|---|---|---|---|
| `ids` | Package ids, variants, identities | `ids.isValidId`, `ids.isValidVariant`, `ids.packageKey`, `ids.identity`, `ids.displayId` | `Ids.isValidId`, `Ids.isValidVariant`, `Ids.packageKey`, `Ids.identity`, `Ids.displayId` |
| `ids` | Package specs `id[#variant][@version]` | `ids.parseSpec`, `PackageSpec` | `Ids.parseSpec`, `PackageSpec` |
| `ids` | Dependency kinds: fake, ignored, short, virtual, normal | `ids.classifyDependency`, `DependencyKey` | `Ids.classifyDependency`, `DependencyKey` |
| `ids` | `levimc://` links | `ids.parseLink`, `ids.formatLink`, `ids.isLink`, `ids.linkFromArgs`, `DeepLink.packageArgument`, `DeepLink` | `Ids.parseLink`, `Ids.formatLink`, `Ids.isLink`, `Ids.linkFromArgs`, `DeepLink.packageArgument`, `DeepLink` |
| `versions` | SemVer, ranges, prerelease and stable | `versions.parse`, `versions.compare`, `versions.isPrerelease`, `versions.isStable`, `versions.satisfies`, `SemVer` | `Versions.parse`, `Versions.compare`, `Versions.isPrerelease`, `Versions.isStable`, `Versions.satisfies`, `SemVer` |
| `versions` | Game versions | `versions.parseGame`, `versions.gameSatisfies`, `versions.gamesEqual`, `GameVersion` | `Versions.parseGame`, `Versions.gameSatisfies`, `Versions.gamesEqual`, `GameVersion` |
| `catalog` | Client, index, detail, stats, cache with a stale flag | `catalog.open`, `CatalogClient.load`, `CatalogClient.detail`, `CatalogClient.stats`, `CatalogClient`, `CatalogIndex`, `Package`, `Detail` | `Catalog.open`, `CatalogClient.load`, `CatalogClient.detail`, `CatalogClient.stats`, `CatalogClient`, `CatalogIndex`, `Package`, `Detail` |
| `catalog` | Search, sorts, facets (tags, featured tags, categories, licence families) | `catalog.search`, `catalog.facets`, `catalog.categories`, `catalog.licenseFamily`, `catalog.sorts`, `catalog.featuredTags`, `Query`, `FeaturedTag` | `Catalog.search`, `Catalog.facets`, `Catalog.categories`, `Catalog.licenseFamily`, `Catalog.SORTS`, `Catalog.FEATURED_TAGS`, `Query`, `FeaturedTag` |
| `catalog` | Offered variants, legacy client variants | `catalog.offeredVariants`, `catalog.installVariant`, `catalog.legacyClientBase` | `Catalog.offeredVariants`, `Catalog.installVariant`, `Catalog.legacyClientBase` |
| `catalog` | Compatibility, the loader list | `catalog.fits`, `catalog.runsOn`, `CatalogClient.loaderList`, `LoaderList` | `Catalog.fits`, `Catalog.runsOn`, `CatalogClient.loaderList`, `LoaderList` |
| `catalog` | Game versions of a side and platform | `CatalogClient.gameVersions` | `CatalogClient.gameVersions` |
| `catalog` | Versions that a file of the catalogue lists (for user interfaces only) | `CatalogClient.versionList` | `CatalogClient.versionList` |
| `catalog` | Install planner, setup target | `catalog.decide`, `catalog.setupTarget`, `InstallPlan`, `SetupTarget` | `Catalog.decide`, `Catalog.setupTarget`, `InstallPlan`, `SetupTarget` |
| `curseforge` | Packages of CurseForge, with the API key the host gives | `curseforge.open`, `CurseForgeClient.packages`, `curseforge.fileVersion`, `curseforge.fileGroups` | `CurseForge.open`, `CurseForgeClient.packages`, `CurseForge.fileVersion`, `CurseForge.fileGroups` |
| `curseforge` | Browsing (pages of 50, at most 10000) | `CurseForgeClient.browse`, `CurseForgeFeed` | `CurseForgeClient.browse`, `CurseForgeFeed` |
| `packagefile` | `lip.toml`: parse, serialize, select an entry | `packagefile.parse`, `PackageFile.serialize`, `PackageFile.selectEntry`, `PackageFile`, `Entry` | `PackageFile.parse`, `PackageFileDocument.serialize`, `PackageFileDocument.selectEntry`, `PackageFileDocument`, `Entry` |
| `packagefile` | `state.json`, journal and lock | `packagefile.readState`, `packagefile.stateFileName`, `packagefile.journalFileName`, `packagefile.lockFileName`, `StateFile`, `StateGame` | `PackageFile.readState`, `PackageFile.STATE_FILE_NAME`, `PackageFile.JOURNAL_FILE_NAME`, `PackageFile.LOCK_FILE_NAME`, `StateFile`, `StateGame` |
| `packagefile` | `init`, migrating `tooth.json` | `packagefile.init`, `packagefile.migrate` | `PackageFile.init`, `PackageFile.migrate` |
| `packagefile` | The editor of a package file | `packagefile.draft`, `Draft.check`, `Draft.set`, `Draft.save`, `Draft` | `PackageFile.draft`, `Draft.check`, `Draft.set`, `Draft.save`, `Draft` |
| `engine` | Plan, install, update, uninstall (dry run, ignore scripts, no dependencies) | `engine.open`, `Engine.plan`, `Engine.install`, `Engine.update`, `Engine.uninstall`, `Engine`, `EngineOptions`, `OperationOptions` | `EngineFactory.open`, `Engine.plan`, `Engine.install`, `Engine.update`, `Engine.uninstall`, `Engine`, `EngineOptions`, `OperationOptions` |
| `engine` | Single-transaction atomic workspace setup | `Engine.planSetup`, `Engine.setup`, `SetupRequest`, `SetupPlan` | `Engine.planSetup`, `Engine.setup`, `SetupRequest`, `SetupPlan` |
| `engine` | Installed packages (explicit, implicit), the game | `Engine.list`, `Engine.packages`, `Engine.game` | `Engine.list`, `Engine.packages`, `Engine.game` |
| `engine` | Recovery | `Engine.hasJournal`, `Engine.recover` | `Engine.hasJournal`, `Engine.recover` |
| `engine` | Adoption and local content (`<workspace>/.lip/local/<sha256>`) | `Engine.adopt`, `engine.readLocal`, `Engine.store`, `Engine.importLocalMod`, `Engine.releaseLocalMod` | `Engine.adopt`, `EngineFactory.readLocal`, `Engine.store`, `Engine.importLocalMod`, `Engine.releaseLocalMod` |
| `engine` | Mod folders | `Engine.importModFolder`, `Engine.releaseModFolder` | `Engine.importModFolder`, `Engine.releaseModFolder` |
| `engine` | Cache | `Engine.cacheClean`, `Engine.cacheSize` | `Engine.cacheClean`, `Engine.cacheSize` |
| `engine` | Hook confirmation | `HookConfirmation` | `host.HookConfirmation` |
| `config` | The configuration of both scopes, which the host stores | `config.open`, `ConfigStore.get`, `ConfigStore.list`, `ConfigStore.set`, `ConfigStore.delete`, `Scope`, `config.language`, `config.runHooks`, `config.restart`, `config.githubProxy` | `Config.open`, `ConfigStore.get`, `ConfigStore.list`, `ConfigStore.set`, `ConfigStore.delete`, `Scope`, `Config.LANGUAGE`, `Config.RUN_HOOKS`, `Config.RESTART`, `Config.GITHUB_PROXY` |
| `config` | GitHub proxy | `config.normalizeGithubProxy`, `config.isValidGithubProxy`, `config.describeGithubProxy`, `config.effectiveGithubProxy`, `config.rewrite`, `config.probe` | `Config.normalizeGithubProxy`, `Config.isValidGithubProxy`, `Config.describeGithubProxy`, `Config.effectiveGithubProxy`, `Config.rewrite`, `Config.probe` |
| `config` | Region and the proxy of environment variables (pure) | `config.isMainlandChina`, `config.proxyFromEnvironment` | `Config.isMainlandChina`, `Config.proxyFromEnvironment` |
| `modconfig` | Configuration files of mods | `modconfig.files`, `modconfig.read`, `modconfig.check`, `modconfig.save`, `SchemaSource`, `Report` | `ModConfig.files`, `ModConfig.read`, `ModConfig.check`, `ModConfig.save`, `SchemaSource`, `Report` |
| `modconfig` | Their editor | `modconfig.edit`, `ConfigEditor.set`, `ConfigEditor.addMember`, `ConfigEditor.addElement`, `ConfigEditor.remove`, `ConfigEditor.isReadOnly` | `ModConfig.edit`, `ConfigEditor.set`, `ConfigEditor.addMember`, `ConfigEditor.addElement`, `ConfigEditor.remove`, `ConfigEditor.isReadOnly` |
| `serverfiles` | `server.properties`, typed properties | `serverfiles.parseProperties`, `ServerProperties.get`, `ServerProperties.set`, `ServerProperties.serialize`, `serverfiles.properties` | `ServerFiles.parseProperties`, `ServerProperties.get`, `ServerProperties.set`, `ServerProperties.serialize`, `ServerFiles.PROPERTIES` |
| `serverfiles` | `allowlist.json`, `permissions.json` (text edits) | `serverfiles.addPlayer`, `serverfiles.removePlayer`, `Player` | `ServerFiles.addPlayer`, `ServerFiles.removePlayer`, `Player` |
| `modpack` | Modpacks (kinds `mod`, `behaviorPack`, `resourcePack`, `skinPack`, `world`, `config`, `file`) | `modpack.plan`, `ModpackPlan.manifest`, `ModpackPlan.write`, `ModpackPlan`, `Kind` | `Modpack.plan`, `ModpackPlan.manifest`, `ModpackPlan.write`, `ModpackPlan`, `Kind` |
| `modorder` | Load order of mods (`mods/.load_order.json`) | `modorder.compute`, `modorder.write`, `modorder.load`, `modorder.legacyPreferred` | `ModOrder.compute`, `ModOrder.write`, `ModOrder.load`, `ModOrder.legacyPreferred` |
| `sources` | Archive sources (directory, zip) | `sources.directory`, `sources.zip`, `ArchiveSource` | `Sources.directory`, `Sources.zip`, `ArchiveSource` |
| `sources` | Git remote (User-Agent `git/2.0 (<appName>)`), in-memory object cache | `GitRemote.listRefs`, `GitRemote.listTree`, `GitRemote.fetchBlobs`, `GitRemote`, `ObjectCache` | `GitRemote.listRefs`, `GitRemote.listTree`, `GitRemote.fetchBlobs`, `GitRemote`, `ObjectCache` |
| `host` | Host interfaces (below) | `Host`, `GameProvider`, `CommandRunner`, `Reporter`, `Confirmer`, `ConfigProvider`, `Environment`, `Unattended` | `Host`, `GameProvider`, `CommandRunner`, `Reporter`, `Confirmer`, `ConfigProvider`, `Environment`, `Confirmer.UNATTENDED` |
| every module | Errors (`ERR_*` codes) | `Error` | `LipException`, `ErrorCodes` |
| every module | Progress | `Progress` | `Progress`, `ProgressStage`, `ProgressUnit` |

### Common contracts

- **Errors** are thrown as the checked `org.levimc.lip.LipException`, whose `code()` is the code. The codes, `ERR_*`, are one table in `lip-sdk(3)`, "Errors", the
  same in every SDK; a host maps them to its own texts and must not match the text of a message.
  A failure of the host's own interfaces keeps the code or the error that the host gave.
- **Progress** is one record, `Progress {id, stage, package, unit, current, total, done}`,
  reported to the host's `Reporter`. Its stages are `task`, `resolve`, `git_fetch`, `download`,
  `extract`, `place`, `scripts`, `remove` and `cache_clean`; its units `packages`, `objects`,
  `blobs`, `bytes`, `files` and `commands`. A `total` of 0 means unknown.
- **Cancellation**: every I/O operation has a final `org.levimc.lip.Cancel` parameter. A cancelled operation fails with
  `ERR_PKG_TASK_CANCELLED`; a workspace operation that is cancelled while it changes the
  workspace is undone ([`lip-workspace(7)`](../../protocol/lip-workspace.7.scd), "Atomicity").

## Dependency kinds

Each key of the `deps` of an entry, with its value, is classified by the first of these rules that
applies ([`lip-package(7)`](../../protocol/lip-package.7.scd), "Dependency kinds"); `Ids.classifyDependency`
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
([`lip-pkg(1)`](../../protocol/lip-pkg.1.scd), "lip pkg export").

## The game

The game is not a package: an engine resolves only normal dependencies, and asks the host for the
virtual ones. When an installation or an update needs a game that the workspace does not have, the
SDK asks `Confirmer.confirmGame` with the game the workspace has, or none, and the game it needs. When the host
agrees, the SDK calls `GameProvider.install` before the operation starts to change the workspace; otherwise
the operation fails with `ERR_PKG_GAME_VERSION_UNSUPPORTED` and changes nothing. Installing the game
is not part of the atomicity of the operation: when the operation fails after the game was
installed, the new game stays, and the state file records it. No operation removes the game:
uninstalling packages, all of them included, leaves the game, its files and its record
([`lip-workspace(7)`](../../protocol/lip-workspace.7.scd), "The game").

## Game versions

The server and the client name their versions by one rule
([`lip-package(7)`](../../protocol/lip-package.7.scd), "Game versions"), which `Versions.parseGame`
applies. `CatalogClient.gameVersions` gives the builds of the game of a side for a platform, from levimc.org:
for the server the builds list, for the client the versions of the client.

## Version lists

- **The game**, `github.com/LiteLDev/minecraft` and `github.com/LiteLDev/bds`, is the only thing
  whose versions come from levimc.org: those of its builds. No program reads a repository of it.
- **Every other package** has the versions of its source: of a remote repository, its version
  tags; of a project of CurseForge, its files. So it is for the packages of `github.com/LiteLDev/`
  too, LeviLamina included: no package id has a rule of its own.
- `CatalogClient.versionList` gives the versions that the file of a mod in the catalogue lists. It is a read
  for a user interface, not a rule of resolution.

## Host interfaces

The SDK is the platform-neutral part of lip: it computes no directory of the system, reads no
environment variable, setting, registry or file of the system, runs no program and starts no
process. It asks its host, which implements these interfaces; they are the same in the three SDKs
([`lip-sdk(3)`](../../protocol/lip-sdk.3.scd), "Host interfaces"):

| Interface | Members | Is |
|---|---|---|
| `GameProvider` | `installed(workspace, cancel) → GameVersion (null for none)`; `install(workspace, version, build, progress, cancel)` | The game of a workspace: which one it has, and installing it or upgrading it, `build` being the build hint (`""`, `windows` or `linux`). There is no member to uninstall the game. lip provides the server; a launcher, the client. |
| `CommandRunner` | `run(directory, command, env, output, cancel) → int` | Running a hook command in a workspace; lip runs it with `sh`, `cmd` or Wine. |
| `Reporter` | `info`, `success`, `warning`, `error`, `progress` | Messages for people, and progress. It must be safe to call from several threads. |
| `Confirmer` | `confirmHooks(packages, cancel) → boolean`; `confirmGame(current, wanted, cancel) → boolean (current null for none)` | Whether the user lets the hook commands of packages run, and whether the game of the workspace, or none, may be replaced by the game the operation needs. |
| `ConfigProvider` | `get(workspace, key, cancel) → String (null for none)`; `list(workspace, cancel) → Map<String, String>`; `set(workspace, key, value, cancel)`; `delete(workspace, key, cancel)` | The configuration as the host stores it: of the user when `workspace` is null, otherwise of that workspace. The SDK checks keys and values and uses no configuration file. lip keeps it in `config.toml`. |
| `Environment` | `appName`, `userAgent`, `platform`, `cacheDir`, `dataDir`, `stateDir`, `timeZone`, `locales`, `proxyFor`, `getEnv`, `transport` (an `OkHttpClient`) | What the SDK knows of the system: the name of the host, its User-Agent and platform, the directories, the time zone and locales, the proxy of the system, the environment variables, and the HTTP transport of every request. |

A host that can ask nobody answers `confirmGame` with `false`, unless the user accepted the license
of the game beforehand (as `--accept-eula` does for lip), and `confirmHooks` as its setting to assume
yes says. `Confirmer.UNATTENDED` is the ready-made confirmer of such a host: it answers `confirmGame` with
`false` and `confirmHooks` with `true`.

Of the effects in [`protocol/effects.yaml`](../../protocol/effects.yaml), an SDK uses only those that are
not marked `host (lip)`, and those only through its host. It never reads a git repository of
`github.com/LiteLDev/minecraft` or `github.com/LiteLDev/bds`.

## Tests

```sh
./gradlew check
```

`check` runs the tests, Animal Sniffer and the check of the packages that the classes refer to.

### Conformance

The tests read `../../conformance` through the system property `lip.conformance`, which `build.gradle` sets.
The cases that the SDK fails are listed, each with a reason, in `conformance-known-failures.txt`. The list may
only shrink: a test fails when a case that is not listed fails, when a listed case passes (remove its line) and
when a listed case does not exist.

## License

LGPL-3.0-only: see `LICENSE`, `../../COPYING.LESSER` and `../../COPYING`. Parts of the SDK originate from
LeviLauncher for Android under the Apache License, version 2.0; `NOTICE` lists them.
