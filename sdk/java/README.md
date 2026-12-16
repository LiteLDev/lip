# lip SDK for Java

The Java SDK of lip: pure JVM code (Java 21 bytecode, Android API 28 compatible) that LeviLauncher for Android
uses for its packages. Its behaviour follows `prot/` and is checked against the shared fixtures of
`conformance/`. Its API is declared in `prot/sdk/java/`; this file introduces it.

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

The API of the SDK is declared in [`prot/sdk/java/`](../../prot/sdk/java): what the clients of the SDKs of lip need, the
launchers and `lip` itself (the C# and Go SDKs provide the same capabilities). A public class or member that it does
not declare is not part of the API and may change in any release. By capability:

| Capability | API |
|---|---|
| Install, update, uninstall, dry run | `EngineFactory.open` (`EngineOptions`, `host.Host`), `Engine.install`, `update`, `uninstall` (`OperationOptions`), `plan` (`PlannedPackage`); `Engine.Plan` |
| Installed packages, the game, recovery | `Engine.packages` (`InstalledPackage`), `list` (`InstalledList`), `state`, `State.parse`, `game` (`versions.GameVersion`), `recover`, `hasJournal` |
| Package arguments and sources | `engine.Source`, `ClientGame` |
| Hooks, messages, progress, cancellation | `host.Host` (`Reporter`, `Confirmer`, `CommandRunner`), `Hooks.Request`, `lip.Cancel`, `PackageException` |
| The catalogue: index, details, readmes, cache | `CatalogEnv`, `Catalog` (`load`, `cached`, `fetchDetail`, `findPackage`, `readmes`, `readme`), `CatalogModels` |
| Version lists, game versions | `Catalog.versionList`, `versionSource`, `gameVersions`; `versions.Versions`, `GameVersion` |
| Ids, dependency kinds | `ids.PackageId`, `PackageSpec`, `Dependency`, `DependencyKind` |
| Search, filters, popularity | `Catalog.Search`, `CatalogFacets`, `Popularity` |
| Variants, compatibility, install decisions | `InstallPlanner.decide`, `fitsLoader`, `LegacyVariants`, `CatalogModels.Versions`, `ServerCompatibility` |
| The loader list, the versions of the game, setting up an instance | `LoaderDbClient`, `LoaderDb`, `ClientVersions`, `GameRelease`, `GameReleases`, `InstallPlanner.setupTarget` |
| CurseForge packages | `engine.CurseForge`, `Engine.curseForge` |
| Browsing CurseForge | `curseforge.CurseForgeCatalog`, `CurseForgeFeed` |
| `levimc://` links | `ids.DeepLink` |
| Errors | `LipException` (`code()`) |
| Configuration files of mods | `modconfig.ModConfig` (`files`, `read`, `check`, `save`), `SchemaSource`; `ModConfigManager`, `ModConfigService`, `ConfigEditor`, `ConfigReport`, `JsonValues` |
| The load order of mods | `modorder.ModOrder` (`compute`, `write`, `load`) |
| Modpacks | `modpack.Modpack` (`plan`), `ModpackPlan` (`manifest`, `write`); importing: `Engine.readPackage`, `checkPackageFile` |
| Local content | `content.LocalSources`, `ContentPackages`, `ContentAdoption`, `McmodCheck`, `EngineFactory.readLocal` (`LocalPackage`), `Engine.store`, `adopt`, `importLocalMod`, `releaseLocalMod`, `importModFolder`, `releaseModFolder` |
| Configuration of lip, GitHub proxy, region | `config.Config` (`open`, `probe`, the GitHub proxy), `ConfigStore`, `Region`, `Engine.githubProxied` |
| The files of a server | `serverfiles.ServerFiles` (`PROPERTIES`, `parseProperties`, `addPlayer`, `removePlayer`) |
| Archives and Git remotes | `sources.Sources` (`directory`, `zip`), `ArchiveSource`, `GitRemote` |
| Cache | `engine.Config` (`cacheClean`, `cacheSize`, `cacheDir`) |
| The application | `host.Host`, `Environment`, `GameProvider`, `CommandRunner`, `Confirmer`; `Host.setAppName`, `CatalogEnv.Builder.userAgent` |
| Cancellation and failures | `org.levimc.lip.Cancel`, `LipException` |

The Java SDK has no API for running a server, for writing package files (`lip init`, `lip migrate`, `lip pkg`), for
the configuration of a server, or for mapping the mods of an instance to the catalogue.

### Packages

| Package | What it holds |
|---|---|
| `org.levimc.lip.engine` | Workspaces of the client: resolving, installing and uninstalling packages, the state file, TOML, templates. |
| `org.levimc.lip.ids` | Package ids and specs, the kinds of the keys of "deps", and `levimc://` links (lip-uri(7)). |
| `org.levimc.lip.versions` | SemVer versions and ranges, and game versions of the server and of the client. |
| `org.levimc.lip.curseforge` | Browsing CurseForge with an API key that the application gives. |
| `org.levimc.lip.catalog` | The catalogue of levimc.org (lip-catalog(7)): loading it, search and filters, popularity, legacy client variants, compatibility of the client, the loader list, the versions of the client, installing from it and setting up an instance for a modpack. |
| `org.levimc.lip.content` | Content packages (`levimc.internal/...`), adoption of content no package owns, the local store of picked files, and the check of a `.mcmod`. |
| `org.levimc.lip.modpack` | Exporting a client instance or a server workspace as a `.mcmodpack`. |
| `org.levimc.lip.modorder` | The load order of the mods of an instance, `mods/.load_order.json` (lip-modorder(5)), and the preferred order of the earlier files of LeviLauncher for Android. |
| `org.levimc.lip.modconfig` | The configuration files of a mod: finding them, reading and editing JSON and TOML while keeping their layout, and their JSON schemas. |
| `org.levimc.lip.config` | `config.toml` and `.lip/config.toml` (config.toml(5)), whether the user is in mainland China, and the GitHub proxy. |
| `org.levimc.lip.serverfiles` | `server.properties`, `allowlist.json` and `permissions.json` of a server. |
| `org.levimc.lip.sources` | Reading the files of a folder or a zip, and the refs, trees and files of a Git remote. |
| `org.levimc.lip.host` | What the application that embeds the SDK supplies (`Host`): its environment, its name, the game, commands, progress and confirmations. |

## What a launcher supplies

The SDK reads no global state of an app; a launcher passes what it needs:

- **The host.** `EngineFactory.open` takes the workspace and a `host.Host`: its `GameProvider`, `CommandRunner`,
  `Reporter` and `Confirmer`, and the `Environment` whose config and cache directories and HTTP client
  (`transport()`) the engine uses.
- **Directories.** `engine.Config` takes the config and cache directories, `CatalogEnv`
  the data directory of the catalogue, `config.Config.open` the workspace (the config directory comes from the
  `host.Environment`), `ModConfigManager.open` the directory of cached schemas (`modconfig.SchemaSource` uses the
  cache directory of the `host.Environment`).
- **HTTP.** An `OkHttpClient` for `CatalogEnv` and `ModConfigManager.open`, and as `host.Environment.transport()` for
  the engine, `config`, `modconfig` and `sources`; it carries the caches, timeouts and interceptors of the app.
- **Threads and logs.** `CatalogEnv` takes an `Executor` and a logger; the `Reporter` and `Confirmer` of the
  `host.Host` that opens an engine receive the logs, progress and hook confirmations of its operations. The
  operations of `engine`, `config`, `modconfig`, `modorder`, `modpack` and `sources` take an `org.levimc.lip.Cancel`
  last and fail with a `LipException`.
- **The game.** `catalog.GameRelease` is a build of the game that the launcher can set up an instance with;
  `catalog.ClientVersions` reads the versions of the client of levimc.org as such builds, and
  `ClientVersions.releases` gives those that are not previews. `engine.BedrockLayout` says where the content of an
  instance goes.
- **Files picked by the user.** `content.LocalSources.Node` and `Opener` copy a folder, file or document (such as
  one of the Storage Access Framework) into the local store.
- **Its name.** `host.Host.setAppName("LeviLauncher")`, once at start-up, names the application in the messages of the
  SDK that a user reads ("This build of LeviLauncher has no CurseForge API key"); without it they say `lip`.
- **Region and proxy.** The SDK reads no time zone, locale or system proxy: the launcher gives them as a
  `host.Environment`, and `config.Region.isMainlandChina(env)` decides from them; a launcher with
  its own setting (always or never use the mirror) passes its own decision to
  `ConfigStore.inMainlandChina(...)` or `Config.effectiveGithubProxy(...)`, and gives the result to `EngineOptions.githubProxy` as its
  default GitHub proxy.

## The catalogue

`Catalog` reads nothing from global state. A program builds a `CatalogEnv` once and builds the catalogue over it:

```java
CatalogEnv env = CatalogEnv.builder(platform)   // the platform of the instances, e.g. "android-arm64"
        .dataDir(dataDir)                        // where catalog.v5.json is kept; null: memory only
        .http(cachedHttp)                        // an OkHttpClient with an HTTP cache
        .executor(executor)                      // runs several tasks at once
        .logger((message, error) -> log.warn(message, error))
        .userAgent("MyLauncher")
        .build();
Catalog catalog = Catalog.init(env);             // also the default one: Catalog.get()
LoaderDbClient loaders = catalog.loaderDb();     // the loader list, from the file of LeviLamina
ClientVersions clients = catalog.clientVersions(); // the versions of the client of the platform
```

LeviLauncher for Android supplies these from its `PackageService`: `EXECUTOR`, `dataDir()`, `cachedHttp()`,
`rid()` and its `warn` log. `CatalogEnv.get` performs a GET with the same client and User-Agent, for other files the
launcher reads alongside the catalogue (such as READMEs).

Every file is read from version 5 of the API of levimc.org. The loader list (`LoaderDbClient`, `LoaderDb.fromDetail`)
is read from the file of LeviLamina of the catalogue,
`https://levimc.org/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json`; the versions of the client
(`ClientVersions`) from `https://levimc.org/api/v5/mc/gdk/versions/index.json` for `win-x64` and
`https://levimc.org/api/v5/mc/android/versions/index.json` for Android. These files go through the HTTP cache of the
client, and are read from it when levimc.org does not answer.

Failures of the catalogue are `CatalogException`s, `LipException`s whose `code()` is one of `ERR_PKG_INDEX_UNAVAILABLE`,
`ERR_PKG_INDEX_TIMEOUT`, `ERR_PKG_NOT_FOUND`, `ERR_PKG_VERSION_NOT_FOUND`, `ERR_PKG_TASK_CANCELLED` and `ERR_FETCH_LL_DB` (the file of LeviLamina cannot be read).
`Catalog.versionList` gives the versions that the file of a package in the catalogue lists, for interfaces; a
package is still resolved from its source (`Catalog.versionSource`: git tags, the game aside).
`InstallPlanner.Plan.blocker` holds the error codes of the launchers.

## The load order of mods

Before it starts the game of an instance, a launcher writes `mods/.load_order.json`:

```java
List<String> preferred = ...;                     // the order the user chose, or null
ModOrder.write(instanceDir, preferred, new Cancel()); // a failure must not keep the game from starting
```

The mods of a package come after those of the packages it depends on, as the state file of the instance records
them; mods that depend on none of each other keep the preferred order. An instance set up by an earlier version of
LeviLauncher for Android kept its preferred order in `mods_load_order.json` or `mods_config.json`:
`ModOrder.legacyPreferred(modsDir)` reads it, and the launcher then keeps it its own way.

## Configuration and the GitHub proxy

```java
ConfigStore store = Config.open(host, workspaceDir)   // the region of the host; a launcher with its own setting:
        .inMainlandChina(() -> mirrorMode == ON || mirrorMode == AUTO && Region.isMainlandChina(host.environment()));
String proxy = store.effectiveGithubProxy();      // "" for none: configured empty, or not configured outside China
store.set(Scope.USER, Config.GITHUB_PROXY, Config.normalizeGithubProxy(input), new Cancel());
```

`github_proxy` that is not configured (`githubProxy()` is null) differs from one configured empty (""), which sends
the GitHub requests directly even in mainland China. `Config.normalizeGithubProxy` is the input rule of the settings pages
of the launchers; its failure has the code `ERR_PKG_INVALID_GITHUB_PROXY`. Reading `config.toml` converts a
`liprc.json` of lip v0.x.

## Tests

```sh
./gradlew check
```

`check` runs the tests, Animal Sniffer and the check of the packages that the classes refer to.

### Conformance

The tests read `../../conformance` through the system property `lip.conformance`, which `build.gradle` sets: the
`levimc://` links, popularity (`heat.json`, `heat-edge.json`), the offered variants (`offered.json`), the variant a
launcher asks for (`installvariant.json`), the loader list (`loaderlist.json`) and the real files of the catalogue
(`catalog/mods/`), the game of an instance (`clientgame.json`), the versions of the client (`mc/`), the compatibility
of the server (`compat.json`) and its builds list (`server/`), the load order of mods, TOML (`parse/tomlparse.jsonl.gz`), templates (`parse/templates.jsonl`) and `tooth.json`
(`migrate/derive.jsonl.gz`).

The TOML reader and the template engine of `engine` implement subsets of what lip reads. The cases of TOML and
templates that the SDK fails are listed, each with a reason, in `conformance-known-failures.txt`; the reading of a
`tooth.json` passes every case of `migrate/derive.jsonl.gz`, so none of them is listed. The list may only shrink: a
test fails when a case that is not listed fails, when a listed case passes (remove its line) and when a listed case
does not exist.

## License

LGPL-3.0-only: see `LICENSE`, `../../COPYING.LESSER` and `../../COPYING`. Parts of the SDK originate from
LeviLauncher for Android under the Apache License, version 2.0; `NOTICE` lists them.
