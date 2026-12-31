# The Go SDK of lip

`github.com/LiteLDev/lip/sdk/go` is the Go SDK of [lip](https://github.com/LiteLDev/lip): the
generic, game-agnostic core of the package manager protocol — package identifiers, SemVer and
game version matching, archives and Git remotes, `lip.toml` and `state.json`, configuration, host
interfaces, and transactional workspace operations supporting built-in `"self"` and `"zip"`
assets. Game- and application-specific capabilities integrate through `host.AssetHandler` and
`host.SourceProvider`.

What the SDK does is what the lip protocol ([`protocol/`](../../protocol)) defines, and the fixtures of
[`tests/sdk/conformance/`](../../tests/sdk/conformance) check it.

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

Each core module of `lip-sdk(3)` is the package of the same name, such as
`github.com/LiteLDev/lip/sdk/go/engine`; functions that do I/O take a `context.Context` first
and return an `error` last.

## API

[`lip-sdk(3)`](../../protocol/lip-sdk.3.scd) defines the API of every SDK of lip in neutral terms: its
7 core modules, operations, data types, error codes, progress stages and host interfaces. It is
normative; this file only introduces it, and where the two disagree, `lip-sdk(3)` is right.
[`protocol/sdk/go/`](../../protocol/sdk/go) declares the Go spelling of each item.

When migrating from the single-result `ids.FormatLink`, use `uri, err := ids.FormatLink(link)`
and check `err` before using `uri`. An invalid link, including one longer than 2048 characters
after encoding, returns `""` and an error with code `lip.CodeInvalidArgument`.

The C#, Go and Java SDKs have the same capabilities: every item of `lip-sdk(3)` is in all three,
with the same names (in each language's casing), the same data structures and the same effects
on files and the network. Every non-`lip-sdk(3)` helper lives under `internal/` and is not part of
the public API.

### Capabilities

| Module | Capability | `lip-sdk(3)` | Go |
|---|---|---|---|
| `ids` | Package ids, variants, identities | `ids.isValidId`, `ids.isValidVariant`, `ids.packageKey`, `ids.identity`, `ids.displayId` | `ids.IsValidID`, `ids.IsValidVariant`, `ids.PackageKey`, `ids.Identity`, `ids.DisplayID` |
| `ids` | Package specs `id[#variant][@version]` | `ids.parseSpec`, `PackageSpec` | `ids.ParseSpec`, `ids.PackageSpec` |
| `ids` | Dependency kinds: fake, ignored, short, virtual, normal | `ids.classifyDependency`, `DependencyKey` | `ids.ClassifyDependency`, `ids.DependencyKey` |
| `ids` | `levimc://` links | `ids.parseLink`, `ids.formatLink`, `ids.isLink`, `ids.linkFromArgs`, `DeepLink.packageArgument`, `DeepLink` | `ids.ParseLink`, `ids.FormatLink`, `ids.IsLink`, `ids.LinkFromArgs`, `ids.DeepLink.PackageArgument`, `ids.DeepLink` |
| `versions` | SemVer, ranges, prerelease and stable | `versions.parse`, `versions.compare`, `versions.isPrerelease`, `versions.isStable`, `versions.satisfies`, `SemVer` | `versions.Parse`, `versions.Compare`, `versions.IsPrerelease`, `versions.IsStable`, `versions.Satisfies`, `versions.SemVer` |
| `versions` | Game versions | `versions.parseGame`, `versions.gameSatisfies`, `versions.gamesEqual`, `GameVersion` | `versions.ParseGame`, `versions.GameSatisfies`, `versions.GamesEqual`, `versions.GameVersion` |
| `sources` | Archive sources (directory, zip) | `sources.directory`, `sources.zip`, `ArchiveSource` | `sources.Directory`, `sources.Zip`, `sources.ArchiveSource` |
| `sources` | Git remote (User-Agent `git/2.0 (<appName>)`), in-memory object cache | `GitRemote.listRefs`, `GitRemote.listTree`, `GitRemote.fetchBlobs`, `GitRemote`, `ObjectCache` | `sources.GitRemote.ListRefs`, `sources.GitRemote.ListTree`, `sources.GitRemote.FetchBlobs`, `sources.GitRemote`, `sources.ObjectCache` |
| `packagefile` | `lip.toml`: parse, serialize, select an entry | `packagefile.parse`, `PackageFile.serialize`, `PackageFile.selectEntry`, `PackageFile`, `Entry` | `packagefile.Parse`, `packagefile.Document.Serialize`, `packagefile.Document.SelectEntry`, `packagefile.Document`, `packagefile.Entry` |
| `packagefile` | `state.json`, journal and lock | `packagefile.readState`, `packagefile.stateFileName`, `packagefile.journalFileName`, `packagefile.lockFileName`, `StateFile`, `StateGame` | `packagefile.ReadState`, `packagefile.StateFileName`, `packagefile.JournalFileName`, `packagefile.LockFileName`, `packagefile.StateFile`, `packagefile.StateGame` |
| `packagefile` | `init`, migrating `tooth.json` | `packagefile.init`, `packagefile.migrate` | `packagefile.Init`, `packagefile.Migrate` |
| `config` | The configuration of both scopes, which the host stores | `config.open`, `ConfigStore.get`, `ConfigStore.list`, `ConfigStore.set`, `ConfigStore.delete`, `Scope`, `config.language`, `config.runHooks`, `config.restart`, `config.githubProxy` | `config.Open`, `config.ConfigStore.Get`, `config.ConfigStore.List`, `config.ConfigStore.Set`, `config.ConfigStore.Delete`, `config.Scope`, `config.Language`, `config.RunHooks`, `config.Restart`, `config.GithubProxy` |
| `config` | GitHub proxy | `config.normalizeGithubProxy`, `config.isValidGithubProxy`, `config.describeGithubProxy`, `config.effectiveGithubProxy`, `config.rewrite`, `config.probe` | `config.NormalizeGithubProxy`, `config.IsValidGithubProxy`, `config.DescribeGithubProxy`, `config.EffectiveGithubProxy`, `config.Rewrite`, `config.Probe` |
| `config` | Region and the proxy of environment variables (pure) | `config.isMainlandChina`, `config.proxyFromEnvironment` | `config.IsMainlandChina`, `config.ProxyFromEnvironment` |
| `host` | Host interfaces, extensibility, hook confirmation, progress | `Host`, `GameProvider`, `CommandRunner`, `Reporter`, `Confirmer`, `AssetHandler`, `SourceProvider`, `ArchiveReader`, `ConfigProvider`, `Environment`, `Unattended`, `HookConfirmation`, `Progress` | `host.Host`, `host.GameProvider`, `host.CommandRunner`, `host.Reporter`, `host.Confirmer`, `host.AssetHandler`, `host.SourceProvider`, `host.ArchiveReader`, `host.ConfigProvider`, `host.Environment`, `host.Unattended`, `host.HookConfirmation`, `host.Progress` |
| `engine` | Plan, install, update, uninstall (dry run, ignore scripts, no dependencies) | `engine.open`, `Engine.plan`, `Engine.install`, `Engine.update`, `Engine.uninstall`, `Engine`, `EngineOptions`, `OperationOptions` | `engine.Open`, `engine.Engine.Plan`, `engine.Engine.Install`, `engine.Engine.Update`, `engine.Engine.Uninstall`, `engine.Engine`, `engine.EngineOptions`, `engine.OperationOptions` |
| `engine` | Single-transaction atomic workspace setup | `Engine.planSetup`, `Engine.setup`, `SetupRequest`, `SetupPlan` | `engine.Engine.PlanSetup`, `engine.Engine.Setup`, `engine.SetupRequest`, `engine.SetupPlan` |
| `engine` | Installed packages (explicit, implicit), the game | `Engine.list`, `Engine.packages`, `Engine.game` | `engine.Engine.List`, `engine.Engine.Packages`, `engine.Engine.Game` |
| `engine` | Recovery | `Engine.hasJournal`, `Engine.recover` | `engine.Engine.HasJournal`, `engine.Engine.Recover` |
| `engine` | Adoption, local content and ownership (`<workspace>/.lip/local/<sha256>`) | `Engine.adopt`, `Engine.readLocal`, `Engine.store`, `Engine.releaseLocalOwner` | `engine.Engine.Adopt`, `engine.Engine.ReadLocal`, `engine.Engine.Store`, `engine.Engine.ReleaseLocalOwner` |
| `engine` | Cache | `Engine.cacheClean`, `Engine.cacheSize` | `engine.Engine.CacheClean`, `engine.Engine.CacheSize` |
| every module | Errors (`ERR_*` codes) | `Error`, `codeOf` | `lip.Error`, `lip.CodeOf` |

### Common contracts

- **Errors** are returned as an `error`; SDK failures wrap or return `*lip.Error`, whose `Code` is
  one of the 30 `lip.Code*` constants (inspectable via `lip.CodeOf(err)`). A failure of the host's
  own interfaces keeps the code or the error that the host gave.
- **Progress** is one record, `host.Progress {ID, Stage, Package, Unit, Current, Total, Done}`,
  reported to the host's `host.Reporter`.
- **Cancellation**: every I/O operation takes `context.Context` as its first parameter. A
  cancelled operation fails with `ERR_PKG_TASK_CANCELLED`; a workspace operation cancelled while
  modifying the workspace is undone ([`lip-workspace(7)`](../../protocol/lip-workspace.7.scd),
  "Atomicity").

## Host interfaces

The SDK computes no directory of the system, reads no environment variable, setting, registry or
file of the system, runs no program and starts no process. It asks its host through `host.Host`:

- `host.GameProvider`: reports and installs the game of a workspace.
- `host.CommandRunner`: runs hook commands in a workspace.
- `host.Reporter`: receives user-facing messages and `host.Progress` records.
- `host.Confirmer`: confirms hook commands and game installations (`host.Unattended` is provided).
- `host.AssetHandler`: two-phase transactional handler (`PlanInstall`, `FinalizeAssets`) for
  non-built-in asset types (anything other than `"self"` and `"zip"`) and `ScanUnowned` for
  `Engine.Adopt`.
- `host.SourceProvider`: resolves third-party remote sources and unrecognized local content
  packages.
- `host.ConfigProvider`: stores the configuration of the user and of each workspace, in the host's own
  settings; the SDK checks keys and values and uses no configuration file.
- `host.Environment`: provides system directories, locale/timezone, env vars, proxy lookup, and
  `http.RoundTripper`.

## Tests

```shell
cd sdk/go
gofmt -l .
go vet ./...
go test ./...
```

Some tests read the fixtures of `tests/sdk/conformance/` at the root of the repository, so they run in a
checkout of the whole repository.

## License

The SDK (this directory, the module `github.com/LiteLDev/lip/sdk/go`) is free software: you can
redistribute it and/or modify it under the terms of the GNU Lesser General Public License,
version 3 only (`LGPL-3.0-only`), as published by the Free Software Foundation. The text of that
license is in [LICENSE](LICENSE); it supplements the GNU General Public License, version 3,
whose text is in [COPYING](COPYING). Both files are in the module, so they come with every copy
of it. The `lip` command-line program in `cli/` is not covered by this notice: it is licensed
under the GPL, version 3.
