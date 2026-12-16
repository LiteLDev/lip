# Lip.Sdk

The C# SDK of [lip](https://github.com/LiteLDev/lip): the package format, the catalogue of
levimc.org, `levimc://` links, and the operations on a workspace of a Minecraft Bedrock server
with LeviLamina, as the `lip` command-line program carries them out. `lip` itself is built on
this SDK.

What the SDK does is what the lip protocol ([`prot/`](https://github.com/LiteLDev/lip/tree/main/prot))
defines, and the fixtures of [`conformance/`](https://github.com/LiteLDev/lip/tree/main/conformance)
check it. The API of the SDK is declared in
[`prot/sdk/csharp/`](https://github.com/LiteLDev/lip/tree/main/prot/sdk/csharp); this file introduces it.

```shell
dotnet add package Lip.Sdk
```

The package is for .NET 10. Its assembly is `Lip.Sdk`, and its namespaces start with
`Lip.Sdk`.

## API

The API is what the clients of the SDKs of lip need: the commands of `lip` itself, and the
capabilities that the launchers need of every SDK of lip (the Go and Java SDKs provide the same
ones). By capability:

| Capability | API |
|---|---|
| Install, update, uninstall, dry run | `LipClient.Install`, `Update`, `Uninstall`, `UpdateMods`; `OperationResult` |
| Installed packages | `LipClient.List`, `ListPackages`; `InstalledPackage`, `LockedPackage`, `LockStore` |
| Setting up a workspace | `LipClient.Setup` (`SetupRequest`, `GameBuild`), `GameVersions`, `LoaderVersions`, `PackageVersions` |
| Running the server | `LipClient.Run` (`ServerRunOptions`, `IProgramStarter`) |
| Package arguments and sources | `Ref`, `PackageArguments`, `PackageNames`, `GitRef`, `VersionRange` |
| The user: messages, progress, questions, hooks | `IUserInteraction` (`ReportProgress`: `Progress`, `ProgressStage`, `ProgressUnit`), `SilentUserInteraction`; `noHooks`, `assumeYes`, `confirmed` |
| Errors | `LipException` (`Code`), `ErrorCodes` |
| The invocation | `Invocation` (below) |
| The catalogue: index, detail, readmes | `ModCatalogClient`, `CatalogIndex`, `CatalogMod`, `CatalogDetail`, `CatalogVersion` |
| Search, filters, popularity | `CatalogQuery`, `CatalogFilter`, `CatalogSort`, `FeaturedTag`, `CatalogPopularity` |
| Compatibility with a workspace, the loader | `CatalogCompatibility`, `CatalogWorkspace`, `LoaderSupport` |
| CurseForge | `CurseForgeCatalogClient` (browsing), `Mcmod.CurseForge` (packages) |
| `levimc://` links | `LipUri` |
| Configuration files of mods | `LipClient.ListModConfigs`, `ReadConfigFile`, `LoadConfigSchema`, `WriteConfigFile`; `ConfigSchema`, `SchemaReport`, `TomlJson` |
| Server configuration | `ServerProperties`, `PlayerLists` |
| Modpacks | `LipClient.PlanModpack`, `ExportModpack`; a modpack file is installed by `Install` |
| Local content | `Install` with a path; `LocalContent.Read`, `IsPackage`, `ZipSource`, `DirectorySource` |
| Package files | `LipClient.Init`, `Migrate`; `PackageFile.PackageFiles`; the editor of `lip pkg` (`PackageFile`) |
| Configuration of lip, GitHub proxy, region | `LipClient.ConfigGet`, `ConfigSet`, `ConfigList`, `ConfigDelete`, `GithubProxy`, `EffectiveGithubProxy`, `AutomaticGithubProxy`; `MainlandChina` |
| Cache | `LipClient.CacheClean`, `CacheService`, `LipDirectories` |

The C# SDK has no API for the load order of mods, for mapping the mods of an instance to the
catalogue, for the size of the cache, or for the name of the application in its messages.

### Commands: `Lip.Sdk.PublicApi`

`LipClient` carries out the commands of lip on a workspace.

```csharp
using Lip.Sdk.Infrastructure;
using Lip.Sdk.PublicApi;

LipClient client = LipClient.Create(
    new System.IO.Abstractions.FileSystem(), userInteraction, hookOutput: null,
    workspace: "/srv/bedrock");
OperationResult result = await client.Install(["github.com/LiteLDev/LeviLamina"], dryRun: true);
```

- **The workspace** is the `workspace` given to `Create`, an absolute path; without it, the
  working directory of the current invocation (below).
- **The user** is reached through `IUserInteraction` (`Lip.Sdk.Infrastructure`): messages,
  progress, and the questions that a command asks. An implementation that cannot ask throws
  `CannotAskException`.
- **Dry run**: every operation takes `dryRun`, which plans the operation without changing
  anything. `OperationResult` says what the operation changed, or would change.
- **Confirmation**: `confirmed`, `assumeYes`, `noHooks`, `acceptEula` and
  `acceptRosettaLicense` are the options of the commands of the same names
  (`prot/lip.1.scd`).
- **Cancellation**: each operation takes a `CancellationToken`. A cancelled operation is
  undone as one that fails is (`prot/lip-workspace.7.scd`, "Atomicity").
- **Sessions**: an `OperationSession` lets operations that come one after another share what
  they read of the network.
- **Hooks**: the output of hook commands goes to the stream that `hookOutput` opens for each,
  or to the standard error of the invocation.

### The invocation: `Lip.Sdk.Infrastructure.Invocation`

An `Invocation` is the context of one call into the SDK: the working directory, environment
variables and standard streams that its operations use, and what asks them to stop, to detach
or to cancel. A host that carries out one call at a time needs nothing more than the default,
the process itself (`Invocation.Process`). A host that carries out several calls at once, each
for a different caller (as `lip` does for the clients of its daemon), creates an `Invocation`
for each and makes it current with `Invocation.Use`; the current one flows with the
asynchronous work of the call, so that concurrent calls do not share a working directory, a
console or a cancellation. `RequestStop`, `RequestDetach`, `RequestCancellation` and `Abandon`
ask the operations of an invocation to end. The SDK registers no handler of the signals of the
process: which signals ask for which is for the host to decide.

### The catalogue: `Lip.Sdk.Catalog`

- `ModCatalogClient` reads the catalogue of levimc.org (`prot/lip-catalog.7.scd`), with its
  cache.
- `CatalogPopularity` ranks mods, `CatalogCompatibility` tells whether a version fits a
  workspace, `CatalogQuery` searches and filters.
- `CurseForgeCatalogClient` reads the projects of CurseForge.

### Links: `Lip.Sdk.Mcmod.LipUri`

`LipUri.TryParse` and `LipUri.Parse` read a `levimc://` link (`prot/lip-uri.7.scd`, "Reading a
link"); `LipUri.Format`, and `ToString` of a link that was read, write its canonical form
("Writing a link").

### CurseForge

The SDK has no CurseForge API key of its own. A program that installs packages of CurseForge,
or lists its projects, sets one before it does:

```csharp
Lip.Sdk.Mcmod.CurseForge.ApiKey = "<key>";
```

or gives one to a `CurseForgeCatalogClient` (`apiKey`). Without a key, reading CurseForge
fails, and `CurseForgeCatalogClient.Available` is false.

## Versioning

The SDK has the version of `lip` that it is released with: `Lip.Sdk` X.Y.Z is the SDK of `lip`
X.Y.Z, released from the same tag `vX.Y.Z`, and the Go and Java SDKs of the same version are
of the same release. The protocol of a version is the `prot/` of its tag.

Every type of the SDK is public, the commands of `LipClient` being the ones that `lip` itself
uses; its API is the part of them that `prot/sdk/csharp/` declares. A release changes the behaviour of the SDK only as the protocol, and its own release
notes, say.

## License

The SDK is licensed under the GNU Lesser General Public License, version 3 only
(`LGPL-3.0-only`): [`COPYING.LESSER`](https://github.com/LiteLDev/lip/blob/main/COPYING.LESSER),
which adds its terms to those of the GNU General Public License, version 3,
[`COPYING`](https://github.com/LiteLDev/lip/blob/main/COPYING). The `lip` command-line program
remains under the GPL-3.0.
