# Lip.Sdk

The C# SDK of [lip](https://github.com/LiteLDev/lip): the package format, `levimc://` links, and the
operations on a workspace of a Minecraft Bedrock server or client, as `lip` carries them out. `lip`
itself is built on this SDK.

What the SDK does is what the lip protocol
([`protocol/`](https://github.com/LiteLDev/lip/tree/main/protocol)) defines, and the fixtures of
[`tests/sdk/conformance/`](https://github.com/LiteLDev/lip/tree/main/tests/sdk/conformance) check it.

```shell
dotnet add package Lip.Sdk
```

The package is for .NET 10. Everything public is in the namespace `Lip.Sdk`.

## Usage

`LipClient` is the SDK. Create one from a `Host`, and give each operation the workspace:

```csharp
using Lip.Sdk;

LipClient lip = new(new Host(
    new HostEnvironment("my-app", "my-app/1.0", cacheDirectory, new SocketsHttpHandler()),
    new HostProfile("server", "win-x64"),
    new HostConfig(GithubProxy: ""),
    Reporter: reporter,
    GameProvider: games));

await lip.InstallAsync(workspace, ["github.com/LiteLDev/LeviLamina"], new OperationOptions());
```

What needs no host is a static method:

```csharp
PackageSpec? spec = LipClient.ParseSpec("LeviLamina@1.0.0");
bool newer = LipClient.CompareVersions("1.2.0", "1.1.0") > 0;
StateFile? state = LipClient.ReadState(workspace);
```

A `LipClient` is immutable, holds nothing to release, and may be used for any number of workspaces
and from several threads at once. When a setting of the host changes, or when the progress of two
operations is to be told apart, create another one; that costs next to nothing.

## API

[`lip-sdk(3)`](https://github.com/LiteLDev/lip/blob/main/protocol/lip-sdk.3.scd) defines the API of every SDK of lip in neutral terms. It is
normative; this file only introduces it, and where the two disagree, `lip-sdk(3)` is right.
[`protocol/sdk/csharp/`](https://github.com/LiteLDev/lip/tree/main/protocol/sdk/csharp) declares the
C# spelling of each item. The C#, Go and Java SDKs have the same capabilities, names (in each
language's casing), data structures and effects.

Operations of a `LipClient`, each but the last row with the workspace first:

| Capability | Members |
|---|---|
| Plan, install, update, uninstall | `PlanAsync`, `InstallAsync`, `UpdateAsync`, `UninstallAsync` |
| Workspace setup (`lip setup`) | `PlanSetupAsync`, `SetupAsync` |
| Installed packages, the game | `ListAsync`, `PackagesAsync`, `GameAsync` |
| Recovery of an interrupted operation | `HasJournalAsync`, `RecoverAsync` |
| Adoption and local content | `AdoptAsync`, `StoreAsync`, `ReleaseLocalOwnerAsync` |
| Local content packages, the cache, refs of a git repository | `ReadLocalAsync`, `CacheCleanAsync`, `CacheSizeAsync`, `ListRefsAsync` |

Static methods of `LipClient`, and methods of the data types:

| Capability | Members |
|---|---|
| Package ids, variants, identities | `IsValidId`, `IsValidVariant`, `PackageKey`, `Identity`, `DisplayId` |
| Package specs and dependency kinds | `ParseSpec`, `ClassifyDependency` |
| `levimc://` links | `ParseLink`, `IsLink`, `LinkFromArgs`, `DeepLink.Format`, `DeepLink.PackageArgument` |
| SemVer and ranges | `ParseVersion`, `CompareVersions`, `IsPrerelease`, `IsStable`, `Satisfies` |
| Game versions | `ParseGameVersion`, `GamesEqual`, `GameVersion.Satisfies` |
| `lip.toml` | `ParsePackageFile`, `InitPackageAsync`, `MigratePackageAsync`, `PackageFile.Serialize`, `PackageFile.SelectEntry` |
| `state.json` and the files beside it | `ReadState`, `StateFileName`, `JournalFileName`, `LockFileName` |
| Directory and ZIP archives | `OpenDirectory`, `OpenZip` |
| GitHub proxy and region | `NormalizeGithubProxy`, `IsValidGithubProxy`, `RewriteGithubUrl`, `IsMainlandChina` |

### Common contracts

- **Errors** are thrown as `LipException`, whose `Code` is the code. The codes, `ERR_*`, are one table in `lip-sdk(3)`, "Errors", the
  same in every SDK; a host maps them to its own texts and must not match the text of a message.
  A failure of the host's own interfaces keeps the code or the error that the host gave.
- **Progress** is one record, `Progress {id, stage, package, unit, current, total, done}`,
  reported to the host's `IReporter`. Its stages are `task`, `resolve`, `git_fetch`, `download`,
  `extract`, `place`, `scripts`, `remove` and `cache_clean`; its units `packages`, `objects`,
  `blobs`, `bytes`, `files` and `commands`. A `total` of 0 means unknown.
- **Cancellation**: every I/O operation has a name that ends in `Async` and a final `CancellationToken`. A cancelled operation fails with
  `ERR_PKG_TASK_CANCELLED`; a workspace operation that is cancelled while it changes the
  workspace is undone ([`lip-workspace(7)`](https://github.com/LiteLDev/lip/blob/main/protocol/lip-workspace.7.scd), "Atomicity").

## Dependency kinds

Each key of the `deps` of an entry, with its value, is classified by the first of these rules that
applies ([`lip-package(7)`](https://github.com/LiteLDev/lip/blob/main/protocol/lip-package.7.scd), "Dependency kinds"); `LipClient.ClassifyDependency`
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
([`lip-pkg(1)`](https://github.com/LiteLDev/lip/blob/main/protocol/lip-pkg.1.scd), "lip pkg export").

## The game

The game is not a package: the SDK resolves only normal dependencies, and asks the host for the
virtual ones. When an installation or an update needs a game that the workspace does not have, the
SDK asks `IConfirmer.ConfirmGameAsync` with the game the workspace has, or none, and the game it needs. When the host
agrees, the SDK calls `IGameProvider.InstallAsync` before the operation starts to change the workspace; otherwise
the operation fails with `ERR_PKG_GAME_VERSION_UNSUPPORTED` and changes nothing. Installing the game
is not part of the atomicity of the operation: when the operation fails after the game was
installed, the new game stays, and the state file records it. No operation removes the game:
uninstalling packages, all of them included, leaves the game, its files and its record
([`lip-workspace(7)`](https://github.com/LiteLDev/lip/blob/main/protocol/lip-workspace.7.scd), "The game").

## Game versions

The server and the client name their versions by one rule
([`lip-package(7)`](https://github.com/LiteLDev/lip/blob/main/protocol/lip-package.7.scd), "Game versions"), which
`LipClient.ParseGameVersion` applies.

## Version lists

- **The game**, `github.com/LiteLDev/minecraft` and `github.com/LiteLDev/bds`, is the only thing
  whose versions come from levimc.org: those of its builds. No program reads a repository of it.
- **Every other package** has the versions of its source: of a remote repository, its version
  tags; of a project of CurseForge, its files. So it is for the packages of `github.com/LiteLDev/`
  too, LeviLamina included: no package id has a rule of its own.

## The host

The SDK is the platform-neutral part of lip: it computes no directory of the system, reads no
environment variable, setting, registry or file of the system, runs no program and starts no
process. What it needs of these it gets from its `Host`
([`lip-sdk(3)`](https://github.com/LiteLDev/lip/blob/main/protocol/lip-sdk.3.scd), "Host"). Three members are data:

| Member | Fields | Is |
|---|---|---|
| `HostEnvironment` | `AppName`, `UserAgent`, `CacheDir`, `Transport` | The name of the host, its User-Agent, the directory of the cache, and the `HttpMessageHandler` of every HTTP request, which also chooses the proxy. |
| `HostProfile` | `Side`, `Platform`, `LegacyRoleVariants`, `ProtectedDirs`, `Concurrent` | The environment of the workspaces of the host, such as `"server"` and `"win-x64"`. |
| `HostConfig` | `GithubProxy`, `IgnoreScripts` | The settings of the user that the SDK follows. The host stores them; without them, GitHub is reached directly and hook commands may run. |

The others are interfaces, each optional:

| Interface | Members | Is |
|---|---|---|
| `IGameProvider` | `InstalledAsync(workspace, cancellationToken) → GameVersion?`; `InstallAsync(workspace, version, build, progress, cancellationToken)` | The game of a workspace: which one it has, and installing it or upgrading it, `build` being the build hint (`""`, `windows` or `linux`). There is no member to uninstall the game. lip provides the server; a launcher, the client. |
| `ICommandRunner` | `RunAsync(directory, command, environment, output, cancellationToken) → int` | Running a hook command in a workspace; lip runs it with `sh`, `cmd` or Wine. |
| `IReporter` | `Info`, `Success`, `Warning`, `Error`, `Progress` | Messages for people, and progress. It must be safe to call from several threads. |
| `IConfirmer` | `ConfirmHooksAsync(packages, cancellationToken) → bool`; `ConfirmGameAsync(GameVersion? current, GameVersion wanted, cancellationToken) → bool` | Whether the user lets the hook commands of packages run, and whether the game of the workspace, or none, may be replaced by the game the operation needs. |
| `IAssetHandler` | `Handles(assetType) → bool`; `PlanInstallAsync(request, cancellationToken)`; `FinalizeAssetsAsync(request, cancellationToken)`; `ScanUnownedAsync(request, cancellationToken)` | The asset types other than `self` and `zip`, such as `mcmod`. Without it, a package with such an asset is not installed. |
| `ISourceProvider` | `HandlesLocation(location) → bool`; `ListVersionsAsync(query, cancellationToken)`; `ReadPackageAsync(query, version, cancellationToken)`; `ReadLocalAsync(path, side, platform, cancellationToken)` | The remote sources that are no git repository, such as projects of CurseForge, and local content that is no package of its own. |

A host that can ask nobody answers `confirmGame` with `false`, unless the user accepted the license
of the game beforehand (as `--accept-eula` does for lip), and `confirmHooks` as its setting to assume
yes says. `Unattended` is the ready-made confirmer of such a host: it answers `confirmGame` with
`false` and `confirmHooks` with `true`.

Of the effects in [`protocol/effects.yaml`](https://github.com/LiteLDev/lip/blob/main/protocol/effects.yaml), an SDK uses only those that are
not marked `host (lip)`, and those only through its host. It never reads a git repository of
`github.com/LiteLDev/minecraft` or `github.com/LiteLDev/bds`.

## Versioning

The SDK has the version of `lip` that it is released with: `Lip.Sdk` X.Y.Z is the SDK of `lip`
X.Y.Z, released from the same tag `vX.Y.Z`, and the Go and Java SDKs of the same version are of
the same release. The protocol of a version is the `protocol/` of its tag. A release changes the
behaviour of the SDK only as the protocol, and its own release notes, say.

## Tests

From the root of the repository:

```shell
dotnet test sdk/csharp/tests/Lip.Sdk.Tests
dotnet test sdk/csharp/tests/Lip.Sdk.RegressionTests
```

The tests read the fixtures of `tests/sdk/conformance/`.

## License

The SDK is licensed under the GNU Lesser General Public License, version 3 only
(`LGPL-3.0-only`): [`COPYING.LESSER`](https://github.com/LiteLDev/lip/blob/main/COPYING.LESSER),
which adds its terms to those of the GNU General Public License, version 3,
[`COPYING`](https://github.com/LiteLDev/lip/blob/main/COPYING). The `lip` command-line program
remains under the GPL-3.0.
