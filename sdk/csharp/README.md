# Lip.Sdk

The C# SDK of [lip](https://github.com/LiteLDev/lip): the package format, the catalogue of
levimc.org, `levimc://` links, and the operations on a workspace of a Minecraft Bedrock server
with LeviLamina, as the `lip` command-line program carries them out. `lip` itself is built on
this SDK.

What the SDK does is what the lip protocol ([`protocol/`](https://github.com/LiteLDev/lip/tree/main/protocol))
defines, and the fixtures of [`conformance/`](https://github.com/LiteLDev/lip/tree/main/conformance)
check it. This file describes the API of the SDK, which the protocol does not.

```shell
dotnet add package Lip.Sdk
```

The package is for .NET 10. Its assembly is `Lip.Core`, and its namespaces start with
`Lip.Core`.

## API

### Commands: `Lip.Core.PublicApi`

`LipClient` carries out the commands of lip on a workspace: `Install`, `Update`, `Uninstall`,
`Setup`, `List`, `ListPackages`, the `Config*` commands, `Init`, `Migrate`, `PlanModpack` and
`ExportModpack`, `Run`, `CacheClean`, and what the interface of lip reads, such as
`GameVersions`, `LoaderVersions` and `PackageVersions`.

```csharp
using Lip.Core.Infrastructure;
using Lip.Core.PublicApi;

LipClient client = LipClient.Create(
    new System.IO.Abstractions.FileSystem(), userInteraction, hookOutput: null,
    workspace: "/srv/bedrock");
OperationResult result = await client.Install(["github.com/LiteLDev/LeviLamina"], dryRun: true);
```

- **The workspace** is the `workspace` given to `Create`, an absolute path; without it, the
  working directory of the current invocation (below).
- **The user** is reached through `IUserInteraction` (`Lip.Core.Infrastructure`): messages,
  progress, and the questions that a command asks. An implementation that cannot ask throws
  `CannotAskException`.
- **Dry run**: every operation takes `dryRun`, which plans the operation without changing
  anything. `OperationResult` says what the operation changed, or would change.
- **Confirmation**: `confirmed`, `assumeYes`, `noHooks`, `acceptEula` and
  `acceptRosettaLicense` are the options of the commands of the same names
  (`protocol/lip.md`).
- **Cancellation**: each operation takes a `CancellationToken`. A cancelled operation is
  undone as one that fails is (`protocol/lip-workspace.md`, "Atomicity").
- **Sessions**: an `OperationSession` lets operations that come one after another share what
  they read of the network.
- **Hooks**: the output of hook commands goes to the stream that `hookOutput` opens for each,
  or to the standard error of the invocation.

### The invocation: `Lip.Core.Infrastructure.Invocation`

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

### The catalogue: `Lip.Core.Catalog`

- `ModCatalogClient` reads the catalogue of levimc.org (`protocol/lip-catalog.md`), with its
  cache.
- `CatalogPopularity` ranks mods, `CatalogCompatibility` tells whether a version fits a
  workspace, `CatalogQuery` searches and filters.
- `CurseForgeCatalogClient` reads the projects of CurseForge.

### Links: `Lip.Core.Mcmod.LipUri`

`LipUri.TryParse` and `LipUri.Parse` read a `levimc://` link (`protocol/lip-uri.md`, "Reading a
link"); `LipUri.Format`, and `ToString` of a link that was read, write its canonical form
("Writing a link").

### Files

- `TomlJson` (`Lip.Core.Json`) reads and writes TOML as JSON values.
- `PackageTemplates` (`Lip.Core.Mcmod`) renders the templates of a `lip.toml`.
- `ToothCompat` (`Lip.Core.Mcmod.Compat`) reads a `tooth.json` as the package file it is read
  as (`protocol/lip-compatibility.md`).

### CurseForge

The SDK has no CurseForge API key of its own. A program that installs packages of CurseForge,
or lists its projects, sets one before it does:

```csharp
Lip.Core.Mcmod.CurseForge.ApiKey = "<key>";
```

or gives one to a `CurseForgeCatalogClient` (`apiKey`). Without a key, reading CurseForge
fails, and `CurseForgeCatalogClient.Available` is false.

## Versioning

The SDK has the version of `lip` that it is released with: `Lip.Sdk` X.Y.Z is the SDK of `lip`
X.Y.Z, released from the same tag `vX.Y.Z`, and the Go and Java SDKs of the same version are
of the same release. The protocol of a version is the `protocol/` of its tag.

Every type of the SDK is public, the commands of `LipClient` being the ones that `lip` itself
uses. A release changes the behaviour of the SDK only as the protocol, and its own release
notes, say.

## License

The SDK is licensed under the GNU Lesser General Public License, version 3 only
(`LGPL-3.0-only`): [`COPYING.LESSER`](https://github.com/LiteLDev/lip/blob/main/COPYING.LESSER),
which adds its terms to those of the GNU General Public License, version 3,
[`COPYING`](https://github.com/LiteLDev/lip/blob/main/COPYING). The `lip` command-line program
remains under the GPL-3.0.
