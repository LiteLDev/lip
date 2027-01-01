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

```java
import java.util.List;
import okhttp3.OkHttpClient;
import org.levimc.lip.*;

Lip lip = new Lip(new Host(
        new Environment("MyLauncher", "MyLauncher/1.0", cacheDir, new OkHttpClient()),
        new Profile("client", "android-arm64")));
lip.install(workspace, List.of("github.com/LiteLDev/LeviLamina"), new OperationOptions(false, false, false), new Cancel());
```

One `Lip` serves any number of workspaces, from several threads at once. It is immutable and needs no closing: to
change a setting, or to tell the progress of one operation from that of another, create another `Lip`.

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

[`lip-sdk(3)`](../../protocol/lip-sdk.3.scd) defines the API of the SDKs of lip for C#, Go and Java in neutral terms,
and [`protocol/sdk/java/`](../../protocol/sdk/java) declares the Java spelling of each item, with the members of every
type. They are normative: where this file disagrees, they are right. The API is the package `org.levimc.lip`; everything
below `org.levimc.lip.internal` is not part of it, and may change in any release.

| For | Java |
|---|---|
| Planning and changing packages | `Lip.plan`, `Lip.install`, `Lip.update`, `Lip.uninstall`, `OperationOptions`, `PlannedPackage` |
| Setting up a workspace in one transaction | `Lip.planSetup`, `Lip.setup`, `SetupRequest`, `SetupPlan` |
| What a workspace has | `Lip.list`, `Lip.packages`, `Lip.game`, `Lip.readState` |
| Recovery | `Lip.hasJournal`, `Lip.recover` |
| Local content (`<workspace>/.lip/local/<sha256>`) | `Lip.adopt`, `Lip.readLocal`, `Lip.store`, `Lip.releaseLocalOwner` |
| The cache | `Lip.cacheClean`, `Lip.cacheSize` |
| The refs of a git repository | `Lip.listRefs` |
| Package ids, specs and dependency kinds | `Lip.isValidId`, `Lip.isValidVariant`, `Lip.packageKey`, `Lip.identity`, `Lip.displayId`, `Lip.parseSpec`, `Lip.classifyDependency` |
| `levimc:` links | `Lip.parseLink`, `DeepLink.format`, `DeepLink.packageArgument`, `Lip.isLink`, `Lip.linkFromArgs` |
| Versions and ranges | `Lip.parseVersion`, `Lip.compareVersions`, `Lip.isPrerelease`, `Lip.isStable`, `Lip.satisfies` |
| Versions of the game | `Lip.parseGameVersion`, `GameVersion.satisfies`, `Lip.gamesEqual` |
| Archives | `Lip.openDirectory`, `Lip.openZip` |
| `lip.toml` | `Lip.parsePackageFile`, `PackageFile.serialize`, `PackageFile.selectEntry`, `Lip.initPackage`, `Lip.migratePackage` |
| Rules for the settings of a host | `Lip.normalizeGithubProxy`, `Lip.isValidGithubProxy`, `Lip.rewriteGithubUrl`, `Lip.isMainlandChina` |
| Errors | `LipException`, `ErrorCodes` |

- **Errors** are thrown as the checked `LipException`, whose `code()` is one of the 30 constants of `ErrorCodes`. A
  failure of the host's own interfaces keeps the code or the error that the host gave. Match the code, never the text
  of the message.
- **Progress** is one record, `Progress`, reported to the `Reporter` of the host.
- **Cancellation**: every operation that does I/O takes a `Cancel` last. A cancelled one fails with
  `ERR_PKG_TASK_CANCELLED`; when it was changing the workspace, its changes are undone
  ([`lip-workspace(7)`](../../protocol/lip-workspace.7.scd), "Atomicity").

## Host

The SDK computes no directory of the system, reads no environment variable, setting, registry or file of the system,
runs no program and starts no process. It asks its host through `Host`:

- `Environment` (required): the name and the User-Agent of the host, its cache directory, and the `OkHttpClient` that
  sends every HTTP request of the SDK and chooses its proxy.
- `Profile` (required): the side and the platform of the workspaces, and how the SDK treats them.
- `Config`: the settings of the user that the SDK follows, the GitHub proxy and whether hook commands are ignored. The
  host reads and stores them.
- `GameProvider`: reports and installs the game of a workspace.
- `CommandRunner`: runs hook commands in a workspace.
- `Reporter`: receives messages for the user and `Progress` records.
- `Confirmer`: confirms hook commands and game installations; `Confirmer.UNATTENDED`, the default, asks nobody.
- `AssetHandler`: plans and finishes the assets of types other than `"self"` and `"zip"`, and finds the content that
  `Lip.adopt` adopts.
- `SourceProvider`: resolves remote sources that are no git repository, and local content that is no package.

Of the effects in [`protocol/effects.yaml`](../../protocol/effects.yaml), an SDK uses only those that are not marked
`host (lip)`, and those only through its host.

## Tests

```sh
./gradlew check
```

`check` runs the tests, Animal Sniffer and the check of the packages that the classes refer to.

### Conformance

The tests read `../../tests/sdk/conformance` through the system property `lip.conformance`, which `build.gradle` sets.
The cases that the SDK fails are listed, each with a reason, in `conformance-known-failures.txt`. The list may
only shrink: a test fails when a case that is not listed fails, when a listed case passes (remove its line) and
when a listed case does not exist.

## License

LGPL-3.0-only: see `LICENSE`, `../../COPYING.LESSER` and `../../COPYING`. Parts of the SDK originate from
LeviLauncher for Android under the Apache License, version 2.0; `NOTICE` lists them.
