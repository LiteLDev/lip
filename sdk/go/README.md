# The Go SDK of lip

`github.com/LiteLDev/lip/sdk/go` is the Go SDK of [lip](https://github.com/LiteLDev/lip): the
package format, the operations on a workspace (install, update, uninstall, list), the catalogue
of levimc.org, modpacks, the load order of mods, the configuration files of mods and of lip,
and `levimc://` links. LeviLauncher is built on it.

What the SDK does is what the lip protocol ([`prot/`](../../prot)) defines, and the
fixtures of [`conformance/`](../../conformance) check it. The API of the SDK is declared in
[`prot/sdk/go/`](../../prot/sdk/go); this file introduces it.

## Installing

```shell
go get github.com/LiteLDev/lip/sdk/go@vX.Y.Z
```

The module lives in a subdirectory of the lip repository, so its versions are the tags
`sdk/go/vX.Y.Z`. They have the same version numbers as lip: the SDK of lip `vX.Y.Z` is the tag
`sdk/go/vX.Y.Z`, made by the release of lip. A plain `vX.Y.Z` tag is not a version of this
module. From version 2 on, the module path must end in `/v2` (`.../sdk/go/v2`), as Go requires.

The module needs Go 1.25 or later. Between two releases, depend on a commit
(`go get github.com/LiteLDev/lip/sdk/go@<commit>`), and develop against a local copy with a
`go.work` that is not committed (`go work use ../lip/sdk/go`).

## License

The SDK (this directory, the module `github.com/LiteLDev/lip/sdk/go`) is free software: you can
redistribute it and/or modify it under the terms of the GNU Lesser General Public License,
version 3 only (`LGPL-3.0-only`), as published by the Free Software Foundation. The text of that
license is in [LICENSE](LICENSE); it supplements the GNU General Public License, version 3,
whose text is in [COPYING](COPYING). Both files are in the module, so they come with every copy
of it. The `lip` command-line program in `cli/` is not covered by this notice: it is licensed
under the GPL, version 3.

## API

The API is what the clients of the SDKs of lip need: the commands of `lip`, and what the
launchers need of every SDK of lip (the C# and Java SDKs provide the same capabilities). By
capability:

| Capability | API |
|---|---|
| Install, update, uninstall, plan, dry run | `engine.Open` (`EngineOptions`, `host.Host`), `engine.New`, `Engine.Install`, `Update`, `Uninstall` (`engine.OperationOptions`), `Plan` (`[]engine.PlannedPackage`, the game first), `Close` |
| Installed packages and the game | `Engine.List` (`InstalledList`), `Engine.Packages`, `Engine.Game`, `pkgfile.LoadWorkspace`, `install.LockedIdentity` |
| Package arguments and sources | `ref.ParsePackageSpec`, `ParsePackageSpecLenient`, `PackageKey`, `Identity`, `IsValidVariant` |
| Hooks | `engine.ConfirmHooksFor`, `SkipHooks`, `WithHookPolicy`, `HookPolicy` |
| Messages and progress | `host.Reporter`, `report.Progress` |
| Errors | `engine.Error`, `FormatError`, `engine.Err*`, `txn.BusyError`, the stable error codes (below) |
| The catalogue: index, details, cache | `catalog.NewClient`, `NewClientWithHTTP`, `Client.FetchDetails`, `FetchDetail`, `Source.Load` |
| Search, filters, popularity | `catalog.Search`, `Visible`, `Options`, `TagFacet`, `CategoryValues`, `LicenseValues`, `Sorts`, `Client.FetchIndexStats`, `Package.SetStats` |
| Variants, compatibility, install decisions | `catalog.InstallVariant`, `ChooseVariant`, `Decide`, `UpdateTarget`, `PickTargetVersion`, `CompareVersions` and the other version helpers |
| The loader list, the versions of the game, setting up an instance | `Client.FetchLoaderDB`, `Source.LoaderDB`, `LoaderDB`, `Client.Fetch*Versions`, `Source.ClientVersions`, `SetupGames`, `CanSetUp`, `SetupTarget`, `GameSetupTarget` |
| The mods of an instance in the catalogue | `catalog.NewMapper`, `Mapper.Map`, `BuildListing`, `Candidates`, `LookupKey` |
| CurseForge packages | `Options.CurseForgeAPIKey`, `engine.CurseForgeFileGroups`, `CurseForgeFileVersion` |
| `levimc://` links | `deeplink.Parse`, `FromArgs`, `IsDeepLink`, `IsURIFlag`, `Request` |
| Configuration files of mods | `modconfig.Files`, `Read`, `Check`, `Save`, `SchemaSource` |
| The load order of mods | `modorder.Compute`, `ComputePreferred`, `Write`, `WritePreferred`, `Load`, `LegacyPreferred` |
| Modpacks | `modpack.BuildPlan`, `Exclude`, `Plan.Manifest`, `Plan.Write`; importing: `localcontent.LocalPackageArgument` |
| Local content | `engine.ReadLocal`, `Engine.Store`, `Engine.ImportLocalMod`, `ReleaseLocalMod`, `Engine.ImportModFolder`, `ReleaseModFolder`, `Engine.Adopt`, `localcontent.Read`, `ZipIsPackage`, `archive.NewDirectorySource`, `OpenZipFile`, `install.FindWorld`, `WorldName` |
| Configuration of lip | `config.Store` (`Get`, `Set`, `Delete`, `List`, `RunHooks`) |
| GitHub proxy, region | `config.EffectiveGithubProxy`, `NormalizeGithubProxy`, `IsValidGithubProxy`, `DescribeGithubProxy`, `IsMainlandChina`, `InMainlandChina`, `githubproxy.Rewrite` |
| Network proxy | `httpclient.Transport`, `Proxy`, `ProxyFunc` |
| Cache | `Engine.CacheClean`, `dirs.CacheDir`, `SetCacheDirProvider`, `ErrNoCacheDir` |
| The application | `host.SetAppName`, `gitproto.SetUserAgent`, `httpclient.CheckRedirect` (below) |

The Go SDK has no API for running a server, for writing package files (`lip init`,
`lip migrate`, `lip pkg`), for the configuration of a server, for browsing CurseForge, or for
the size of the cache.

The root package (`lip`) holds only documentation; the API is in its sub-packages:

| Package | What it holds |
|---|---|
| `engine` | `Engine`: Install, Update, Uninstall, List, Packages, Plan and CacheClean on one workspace; the hook policy. |
| `report` | `Progress`: the stages, units and updates of the progress bars given to `host.Reporter`. |
| `config` | `config.toml` of both scopes, the region rule (`IsMainlandChina`) and the GitHub proxy choice. |
| `githubproxy` | Requests to GitHub through the GitHub proxy. |
| `catalog` | The catalogue of levimc.org: client, cache, search, popularity, compatibility, install plans. |
| `localcontent` | Local paths (`LocalPackageArgument`), content packages of mods, packs, add-ons and worlds. |
| `modpack` | Planning and writing `.mcmodpack` modpacks. |
| `modorder` | The load order of mods (`mods/.load_order.json`). |
| `modconfig` | Reading, checking and writing the configuration files of mods. |
| `deeplink` | `levimc://` links. |
| `ref` | Sources, package arguments, `ParsePackageSpec`, `PackageKey`. |
| `pkgmodel`, `pkgfile` | The package file and the state file. |
| `dirs`, `host`, `httpclient`, `gitproto` | The knobs of the application (below). |
| `archive`, `install`, `txn` | Types and errors that the API above takes or returns. |

Of the other packages (`compat`, `doc`, `fetch`, `graph`, ...), and of the identifiers that
`prot/sdk/go/` does not declare, nothing is part of the API: they may change in any release.

## Settings of the application

These are process-wide: each one applies to every use of the SDK in the process, including
other libraries that use it, and none can be scoped to one engine or client. Call each of them
once at start-up, before the SDK does anything, and do not change them afterwards:

```go
import (
	"path/filepath"

	"github.com/LiteLDev/lip/sdk/go/dirs"
	"github.com/LiteLDev/lip/sdk/go/gitproto"
	"github.com/LiteLDev/lip/sdk/go/host"
)

func init() {
	host.SetAppName("MyLauncher")
	gitproto.SetUserAgent("git/2.0 (MyLauncher)")
	dirs.SetCacheDirProvider(func() string {
		return filepath.Join(myCacheDir(), dirs.PackagesDirName)
	})
}
```

- **`host.SetAppName(name)`**: process-wide; call it once at start-up. The name of the
  application in the messages of the SDK, such as "This is a bug in MyLauncher." or "choose
  another one in MyLauncher's settings". The default is `lip`; `""` restores it.
- **`gitproto.SetUserAgent(ua)`**: process-wide; call it once at start-up. The `User-Agent` of
  git requests. The default is `git/2.0 (lip)` (`gitproto.DefaultUserAgent`).
  `gitproto.RemoteClient.UserAgent` overrides it for one client.
- **`dirs.SetCacheDirProvider(fn)`**: process-wide; call it once at start-up. Where the package
  cache is (downloads and git objects). `fn` is called each time the SDK needs the directory;
  `nil`, or `fn` returning a blank string, means the default: lip's own cache directory
  (`prot/lip-userspace.7.scd`, "Directories"), `%LOCALAPPDATA%\lip\Cache` on Windows and
  `$XDG_CACHE_HOME/lip` (default `~/.cache/lip`) elsewhere, macOS included, which the SDK
  shares with `lip`. When that directory is not known (no `LOCALAPPDATA` on Windows; neither
  `XDG_CACHE_HOME` nor a home directory elsewhere), `dirs.CacheDir()` is `""` and what needs
  the cache (downloads, git packs, `CacheClean`) fails with `dirs.ErrNoCacheDir`; the system
  temporary directory is never used. An application with its own cache directory sets this, for example to
  `<its cache>/Packages` (`dirs.PackagesDirName`). Otherwise the cache moves to the default
  directory without any error.
- **`catalog.NewClientWithHTTP(hc)`**: the catalogue client sends its requests with `hc`.
  Use it to apply the application's proxy settings and its `User-Agent` (set by the transport
  of `hc`). `catalog.NewClient()` uses a `net/http` client with `httpclient.Transport` and
  `RequestTimeout` and sends `catalog.DefaultUserAgent`; `NewClientWithHTTP` sends no
  `User-Agent` of its own, so set `Client.UserAgent` when the transport of `hc` does not set
  one. `Client.Side` and
  `Client.Platform` choose the environment that packages are offered for (default: the client
  side and the platform of the process, `catalog.DefaultPlatform()`). The package-level
  `catalog.ParsePackage` and `catalog.Build` use those defaults; `ParsePackageFor` and
  `BuildFor` take the side and the platform. The catalogue keeps no mutable platform of its
  own.

## The catalogue of levimc.org: `catalog`

The SDK reads version 5 of the API of levimc.org, and no other (`prot/lip-catalog.7.scd`):

| What | URL | Client | Source (cached) |
|---|---|---|---|
| The catalogue | `https://levimc.org/api/v5/mods/index.json` and `<id>/index.json` | `FetchDetails`, `FetchDetail` | `Load` |
| The loader list | `https://levimc.org/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json` | `FetchLoaderDB` | `LoaderDB` |
| The versions of the client for `win-x64` | `https://levimc.org/api/v5/mc/gdk/versions/index.json` | `FetchGDKVersions`, `FetchClientVersions` | `GDKVersions`, `ClientVersions` |
| The versions of the client for Android | `https://levimc.org/api/v5/mc/android/versions/index.json` | `FetchAndroidVersions`, `FetchClientVersions` | `AndroidVersions`, `ClientVersions` |

- Every request goes through the HTTP client of the `catalog.Client` (`NewClientWithHTTP`).
  `Client.BaseURL` and `Client.MCBaseURL` move the files elsewhere, for tests.
- A `catalog.Source` keeps every file in its `Cache` by the rules of the catalogue: a file read
  less than `MaxAge` ago (10 minutes) is read from the cache; an older one is asked for again
  with its `ETag` and `Last-Modified`, a 304 keeping it; and when it cannot be read again, the
  cached copy is used, however old, with `stale` set and the error. A cache written by an
  earlier SDK, for another version of the API, is not read.
- The variants and the `latest` of a file are read as the catalogue gives them: it folds the
  legacy client variants (`client`, `client_<y>`) of the versions read from a `tooth.json`, and
  the SDK folds nothing. `catalog.InstallVariant` gives the variant to ask the package engine
  for, which is the legacy one for such a version; `catalog.DisplayIdentity` hides it again.
  `catalog.OfferedVariants` lists the variants a version offers to a launcher or to a server.
- A mod is a modpack when its `kinds` say so (`Package.Kinds`, `Package.Modpack`); the game
  versions a package is filtered by (`Package.GameVersions`) are the `games` of its side.
- `catalog.LoaderDBFromDetail` reads the loader list from LeviLamina's file: the client builds
  (`builds.client`) of each of its versions, each build that is a game a key as the file
  writes it; `LoaderDB.Versions` gives a game the versions of every key equal to it
  (`catalog.GamesEqual`). A launcher passes it as `PlanInput.DB`, or `nil`
  when it cannot be read (`ERR_FETCH_LL_DB`).
- `catalog.SetupGames` and `catalog.CanSetUp` give the versions of the client a launcher can
  set up for a modpack (its non-preview versions), for `GameSetupTarget` and `SetupTarget`.

## Operations on a workspace: `engine`

```go
e := engine.New("/path/to/instance", engine.Options{
	GithubProxy:   proxy,          // see "Configuration" below
	HTTPClient:    myHTTPClient,   // nil: the default client
	Side:          "client",       // "" is "client"
	BedrockLayout: &clientLayout,  // where packs and worlds go; nil: the server layout
	Confirmer:     myConfirmer,    // asks before hook commands and before installing the game
	Game:          myGameProvider, // installs the game (minecraft, bds)
	Runner:        myRunner,       // runs hook commands
}, myReporter)
defer e.Close()

err := e.Install(ctx, []string{"github.com/LiteLDev/LeviLamina"},
	engine.OperationOptions{IgnoreScripts: engine.SkipHooks(ctx, runHooks)})
```

`engine.Options`:

- `GithubProxy`: the proxy of the GitHub requests, as `config.EffectiveGithubProxy` gives it;
  `""` sends them directly. The engine does not read `config.toml` itself.
- `HTTPClient`: the client of git requests and downloads; redirects are limited as
  `httpclient.CheckRedirect` does. A client without a transport of its own (and `nil`) uses
  `httpclient.Transport`, whose proxy is `httpclient.Proxy`: `http_proxy`, `https_proxy`,
  `all_proxy` and `no_proxy` (or their uppercase names; `HTTP_PROXY` not when
  `GATEWAY_INTERFACE` is set), else the proxy of the system. `httpclient.ProxyFunc(lookupEnv)`
  reads another environment, such as that of a daemon's client.
- `Side`, `Platform`: the environment of the workspace. `Platform` `""` is the platform that
  the state file records, else `host.Platform()`, the platform of the host's `Environment`.
- `BedrockLayout`: where assets of the types `mcpack`, `mcaddon` and `mcworld` go.
- `Game`: the `host.GameProvider` that reports and installs the game of the workspace, which
  satisfies the game dependencies (`minecraft`, `bds`). The SDK never removes the game; the
  state file records the game it installed last.
- `Runner`: the `host.CommandRunner` that runs hook commands; `nil` fails any hook command.
- `CurseForgeAPIKey`: the application's API key of the CurseForge API; `""` means packages of
  `curseforge.com/<project>` cannot be read.
- `LegacyRoleVariants`: LeviLauncher's reading of `#client` dependencies of `tooth.json`
  packages (`prot/lip-workspace.7.scd`, "Role variants"). Off by default.
- `Confirmer`: see "Callbacks". `nil` is `host.Unattended`, the ready-made confirmer of a host
  that can ask nobody: hook commands run, and no game is installed.

The `Engine` methods take a `context.Context`. Each operation is atomic
(`prot/lip-workspace.7.scd`, "Atomicity"): when it fails or `ctx` is cancelled, the engine
undoes its changes to the workspace and returns the error, which matches `context.Canceled` or
`context.DeadlineExceeded` for a cancellation. An operation that changes a workspace holds its
workspace lock (`prot/lip-workspace.7.scd`, "Workspace lock"). When another operation, of any
process, holds it, the operation fails at once with a `*txn.BusyError` (`errors.As`) and does
not wait. An application that runs operations at the same time should run them one at a time
per workspace.

### Callbacks

- **Messages and progress**: the `host.Reporter` given to `engine.New` (and to the other
  packages that report) gets `Info`, `Success`, `Warning` and `Error` messages, and
  structured `report.Progress` updates: a stage
  (`resolve`, `git_fetch`, `download`, `extract`, `place`, `scripts`, `remove`, ...), the
  package, and `Current`/`Total` in a `Unit`, all from counted work. A Reporter must be safe
  for concurrent use. `nil` reports nothing.
- **Cancellation**: cancel the `ctx` of the operation.
- **Confirmation of the game**: `Options.Confirmer.ConfirmGame` is asked before an install or
  update installs or upgrades the game; `false` fails the operation with
  `ERR_PKG_GAME_VERSION_UNSUPPORTED` and changes nothing.
- **Confirmation of hook commands**: `Options.Confirmer.ConfirmHooks` is called at most once per
  operation, with every package whose hook commands need the user's confirmation
  (`prot/lip-workspace.7.scd`, "Confirming hook commands"). Answering `false` skips their hook
  commands and the operation goes on; an error ends the operation. `nil` answers yes, as lip
  does without a terminal. It is never called in a dry run or when the operation runs no hooks.
- **Hook policy**: `engine.WithHookPolicy(ctx, engine.HookPolicy{NoHooks, Confirm})` carries the
  options `--no-hooks` and `--yes` of one operation in its context.
  `engine.SkipHooks(ctx, runHooks)` merges `NoHooks` with `run_hooks` (no hook runs when
  either says so) into the `ignoreScripts` argument. `engine.ConfirmHooksFor(ctx, fallback)`
  gives the `Options.Confirmer` of the operation: the policy's `Confirm`, else `fallback`
  (such as a dialog of the application), else `nil`.

### Errors

`Engine` errors are `*engine.Error`. Its `Error()` is a message for the user, and
`engine.FormatError(err)` adds the causes and the hints. Match the kind of failure with
`errors.Is`: `engine.ErrAlreadyExplicitlyInstalled`, `engine.ErrNoPackageFound`, and the
errors of `LegacyRoleVariants` (`ErrClientVariantNotInPackageToml`,
`ErrClientVariantNotInToothJSON`, `ErrClientBuildInRoleVariant`, `ErrRoleBuildClash`).
Messages may change between releases; do not match their text.

## Stable error codes

The following `ERR_*` codes are stable: they keep their meaning in every release of this major
version, and the launchers map them to their own texts. Each is the text of an error value, or
the first word of it before `": "`, or the value of a constant:

| Code | Where |
|---|---|
| `ERR_PKG_INDEX_TIMEOUT` | `catalog.ErrIndexTimeout`: the catalogue did not respond in time. |
| `ERR_PKG_INDEX_UNAVAILABLE` | `catalog.ErrIndexUnavailable`: the catalogue cannot be read. |
| `ERR_PKG_NOT_FOUND` | `catalog.ErrPackageNotFound`: the catalogue has no such mod. |
| `ERR_FETCH_LL_DB` | `catalog.BlockLoaderDBUnavailable`: the loader list, LeviLamina's file of the catalogue, cannot be read. |
| `ERR_PKG_GAME_VERSION_UNSUPPORTED` | `catalog.BlockGameUnsupported`: no version of the mod fits the game. |
| `ERR_PKG_QUERY_FAILED` | `catalog.BlockLoaderCheckFailed`: the installed loader cannot be checked. |
| `ERR_LL_NO_COMPATIBLE_VERSION` | `catalog.BlockNoCompatibleLoader`: no LeviLamina fits. |
| `ERR_LL_VERSION_UNSUPPORTED` | `catalog.BlockLoaderVersionInvalid`: the installed LeviLamina is not supported. |
| `ERR_PKG_VERSION_NOT_FOUND` | `catalog.BlockVersionNotFound`: the requested version does not exist. |
| `ERR_PKG_LOCAL_NOT_FOUND` | `localcontent.ErrLocalNotFound`: a local path names nothing. |
| `ERR_PKG_LOCAL_NOT_A_PACKAGE` | `localcontent.ErrNotAPackage`: a local path is no LeviMC package. |
| `ERR_NOT_A_MODPACK` | `localcontent.ErrNotAModpack`: a `.mcmodpack` file is no modpack. |
| `ERR_PKG_INVALID_GITHUB_PROXY` | `config.ErrInvalidGithubProxy`: `config.NormalizeGithubProxy` rejected the input. |
| `ERR_MODCFG_PATH`, `ERR_MODCFG_READ`, `ERR_MODCFG_PARSE`, `ERR_MODCFG_VALUE`, `ERR_MODCFG_WRITE` | `modconfig.Code*`, the `Code` of a `*modconfig.Error`. |

## Configuration: `config`

`config.Store` reads and writes `config.toml` (`prot/config.toml.5.scd`), both scopes:

```go
s := &config.Store{OnIgnored: func(err error) { log.Print(err) }}
proxy, err := s.EffectiveGithubProxy()
runHooks, err := s.RunHooks()
err = s.Set(config.ScopeUser, config.GithubProxyKey, "https://proxy.example/")
```

- A missing, unreadable or invalid file gives no key a value. An unreadable or invalid file is
  also reported to `OnIgnored`, and it is not an error.
- A `liprc.json` of lip v0.x is converted to `config.toml` (`prot/lip-compatibility.7.scd`).
  `Store.DryRun` reads it without converting it.
- `Set` and `Delete` validate the key and the value (`*config.KeyError`,
  `*config.ValueError`). Each rewrites the file atomically, without the keys that are at their
  default.
- `config.EffectiveGithubProxy(value, configured, inMainlandChina)` chooses the proxy: the
  configured value (`""` is direct), else the automatic proxy `config.AutomaticGithubProxy`
  when the user is in mainland China, else direct.
- `config.IsMainlandChina(timeZone, locales)` is the rule of `prot/config.toml.5.scd`,
  "Region". `config.InMainlandChina()` applies it to `SystemTimeZone()` and `SystemLocales()`.
- `config.NormalizeGithubProxy` is the input rule of a launcher's proxy setting. It accepts an
  `http(s)` URL with a host, and an empty input means `config.DefaultGithubProxy`. To validate
  a `github_proxy` value of `config.toml`, use `config.IsValidGithubProxy` instead.

## Other helpers

- `ref.ParsePackageSpec(s)` splits a remote repository source `<id>[#<variant>][@<ref>]` and
  accepts only valid sources. `ref.ParsePackageSpecLenient(s)` also splits text that is not a
  source, such as a list entry with an invalid variant. Use it only for text that a program
  wrote. `ref.PackageKey(id)` is the key of a package id in a map: trimmed and folded ASCII
  case-insensitively.
- `localcontent.LocalPackageArgument(path, side, platform)` tells whether a local path is a
  LeviMC package (`prot/lip-package.7.scd`, "Local paths"). On success it returns the package
  argument; otherwise one of the stable errors above. With `ErrNotAPackage`, the caller may
  install the path as content (`engine.ReadLocal`, `Engine.Store`, or `Engine.ImportLocalMod`).
- `modconfig.Read`, `Check` and `Save` edit the configuration files of a mod
  (`prot/lip-tui.1.scd`, "Configuration"). `modconfig.SchemaSource.Fetch` gets schema URLs,
  and `CacheDir` keeps their `http-<H>` cache entries.
- `deeplink.Parse` reads a `levimc://` link (`prot/lip-uri.7.scd`), its parameters in any
  order, and `Request.String` writes it back in canonical form, with the parameters `variant`,
  `version` and `side` in this order, such as
  `levimc://install/github.com/IceBlcokMC/PLand?variant=headless&version=0.26.1&side=server`.

## Tests

```shell
cd sdk/go
go vet ./...
go test ./...
```

Some tests read the fixtures of `conformance/` at the root of the repository. The files of
`catalog/testdata/` are real files of levimc.org (`catalog/testdata/README.md`).
