# The Go SDK of lip

`github.com/LiteLDev/lip/sdk/go` is the Go SDK of [lip](https://github.com/LiteLDev/lip): the
generic, game-agnostic core of the package manager, as one package, `lip`. Its entry point is `lip.Lip`,
which carries out the operations on workspaces; the functions of the package handle package ids,
versions, links, archives, `lip.toml` and `state.json`. The SDK places `"self"` and `"zip"` assets itself,
and leaves what depends on a game or an application to its host (`lip.AssetHandler`,
`lip.SourceProvider`).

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

## Usage

```go
l, err := lip.New(lip.Host{
	Environment: lip.Environment{
		AppName:   "MyLauncher",
		UserAgent: "MyLauncher/1.0",
		CacheDir:  cacheDir,
		Transport: http.DefaultTransport,
	},
	Profile:   lip.Profile{Side: "server", Platform: "win-x64"},
	Confirmer: lip.Unattended,
})
if err != nil {
	return err
}
err = l.Install(ctx, workspace, []string{"github.com/LiteLDev/LeviLamina"}, lip.OperationOptions{})
```

One `Lip` serves any number of workspaces, from several goroutines at once. It is immutable and needs no
closing: to change a setting, or to tell the progress of one operation from that of another, create
another `Lip`.

## API

[`lip-sdk(3)`](../../protocol/lip-sdk.3.scd) defines the API of the SDKs of lip for C#, Go and Java in
neutral terms, and [`protocol/sdk/go/`](../../protocol/sdk/go) declares the Go spelling of each item, with
the fields and methods of every type. They are normative: where this file disagrees, they are right.
Everything below `internal/` is not part of the API.

| For | Go |
|---|---|
| Planning and changing packages | `Lip.Plan`, `Lip.Install`, `Lip.Update`, `Lip.Uninstall`, `OperationOptions`, `PlannedPackage` |
| Setting up a workspace in one transaction | `Lip.PlanSetup`, `Lip.Setup`, `SetupRequest`, `SetupPlan` |
| What a workspace has | `Lip.List`, `Lip.Packages`, `Lip.Game`, `ReadState` |
| Recovery | `Lip.HasJournal`, `Lip.Recover` |
| Local content (`<workspace>/.lip/local/<sha256>`) | `Lip.Adopt`, `Lip.ReadLocal`, `Lip.Store`, `Lip.ReleaseLocalOwner` |
| The cache | `Lip.CacheClean`, `Lip.CacheSize` |
| The refs of a git repository | `Lip.ListRefs` |
| Package ids, specs and dependency kinds | `IsValidID`, `IsValidVariant`, `PackageKey`, `Identity`, `DisplayID`, `ParseSpec`, `ClassifyDependency` |
| `levimc:` links | `ParseLink`, `DeepLink.Format`, `DeepLink.PackageArgument`, `IsLink`, `LinkFromArgs` |
| Versions and ranges | `ParseVersion`, `CompareVersions`, `IsPrerelease`, `IsStable`, `Satisfies` |
| Versions of the game | `ParseGameVersion`, `GameVersion.Satisfies`, `GamesEqual` |
| Archives | `OpenDirectory`, `OpenZip` |
| `lip.toml` | `ParsePackageFile`, `PackageFile.Serialize`, `PackageFile.SelectEntry`, `InitPackage`, `MigratePackage` |
| Rules for the settings of a host | `NormalizeGithubProxy`, `IsValidGithubProxy`, `RewriteGithubURL`, `IsMainlandChina` |
| Errors | `Error`, `CodeOf`, `Code*` |

- **Errors** are returned as an `error`; a failure of the SDK is a `*lip.Error`, whose `Code` is one of the
  30 `lip.Code*` constants (`lip.CodeOf(err)`). A failure of the host's own interfaces keeps the code or the
  error that the host gave.
- **Progress** is one record, `lip.Progress`, reported to the `Reporter` of the host.
- **Cancellation**: every operation that does I/O takes a `context.Context` first. A cancelled one fails
  with `ERR_PKG_TASK_CANCELLED`; when it was changing the workspace, its changes are undone
  ([`lip-workspace(7)`](../../protocol/lip-workspace.7.scd), "Atomicity").

## Host

The SDK computes no directory of the system, reads no environment variable, setting, registry or
file of the system, runs no program and starts no process. It asks its host through `lip.Host`:

- `Environment` (required): the name and the User-Agent of the host, its cache directory, and the
  `http.RoundTripper` that sends every HTTP request of the SDK and chooses its proxy.
- `Profile` (required): the side and the platform of the workspaces, and how the SDK treats them.
- `Config`: the settings of the user that the SDK follows, the GitHub proxy and whether hook commands are
  ignored. The host reads and stores them.
- `GameProvider`: reports and installs the game of a workspace.
- `CommandRunner`: runs hook commands in a workspace.
- `Reporter`: receives messages for the user and `Progress` records.
- `Confirmer`: confirms hook commands and game installations; `lip.Unattended` is a ready-made one.
- `AssetHandler`: plans and finishes the assets of types other than `"self"` and `"zip"`, and finds the
  content that `Lip.Adopt` adopts.
- `SourceProvider`: resolves remote sources that are no git repository, and local content that is no
  package.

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
