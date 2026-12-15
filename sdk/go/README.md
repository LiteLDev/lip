# The Go SDK of lip

`github.com/LiteLDev/lip/sdk/go` is the Go SDK of [lip](https://github.com/LiteLDev/lip): the
package format, the operations on a workspace (install, update, uninstall, list), the catalogue
of levimc.org, modpacks, the load order of mods, the configuration files of mods and of lip,
and `levimc://` links. LeviLauncher is built on it.

What the SDK does is what the lip protocol ([`protocol/`](../../protocol)) defines, and the
fixtures of [`conformance/`](../../conformance) check it. This file describes the API of the
SDK, which the protocol does not.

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

## Packages

The root package (`lip`) holds only documentation; the API is in its sub-packages:

| Package | What it holds |
|---|---|
| `engine` | `Engine`: Install, Update, Uninstall, List and Plan on one workspace; the hook policy. |
| `report` | `Reporter`: how the SDK reports messages and progress. |
| `config` | `config.toml` of both scopes, the region rule (`IsMainlandChina`) and the GitHub proxy choice. |
| `catalog` | The catalogue of levimc.org: client, cache, search, popularity, compatibility, install plans. |
| `localcontent` | Local paths (`LocalPackageArgument`), content packages of mods, packs, add-ons and worlds. |
| `modpack` | Planning and writing `.mcmodpack` modpacks. |
| `modorder` | The load order of mods (`mods/.load_order.json`). |
| `modconfig` | Reading, checking and writing the configuration files of mods. |
| `deeplink` | `levimc://` links. |
| `ref` | Sources, package arguments, `ParsePackageSpec`, `PackageKey`. |
| `pkgmodel`, `pkgfile` | The package file and the state file. |
| `dirs`, `host`, `httpclient`, `gitproto` | The knobs of the application (below). |

The other packages (`archive`, `compat`, `doc`, `fetch`, `graph`, `install`, `txn`, ...) are
what these are built on. They are exported, but their API may change in any release.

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
  (`protocol/lip-userspace.md`, "Directories"), `%LOCALAPPDATA%\lip\Cache` on Windows and
  `$XDG_CACHE_HOME/lip` (default `~/.cache/lip`) elsewhere, macOS included, which the SDK
  shares with `lip`. An application with its own cache directory sets this, for example to
  `<its cache>/Packages` (`dirs.PackagesDirName`). Otherwise the cache moves to the default
  directory without any error.
- **`catalog.NewClientWithHTTP(hc)`**: the catalogue client sends its requests with `hc`.
  Use it to apply the application's proxy settings and its `User-Agent` (set by the transport
  of `hc`). `catalog.NewClient()` uses a plain `net/http` client with `RequestTimeout` and
  sends `catalog.DefaultUserAgent`; `NewClientWithHTTP` sends no `User-Agent` of its own, so
  set `Client.UserAgent` when the transport of `hc` does not set one. `Client.Side` and
  `Client.Platform` choose the environment that packages are offered for (default: the client
  side and the platform of the process, `catalog.DefaultPlatform()`). The package-level
  `catalog.ParsePackage` and `catalog.Build` use those defaults; `ParsePackageFor` and
  `BuildFor` take the side and the platform. The catalogue keeps no mutable platform of its
  own.

## The catalogue of levimc.org: `catalog`

The SDK reads version 5 of the API of levimc.org, and no other (`protocol/lip-catalog.md`):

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
	ConfirmHooks:  engine.ConfirmHooksFor(ctx, askTheUser),
}, myReporter)
defer e.Close()

err := e.Install(ctx, []string{"github.com/LiteLDev/LeviLamina"}, false /* dryRun */,
	engine.SkipHooks(ctx, runHooks) /* ignoreScripts */, false /* noDependencies */)
```

`engine.Options`:

- `GithubProxy`: the proxy of the GitHub requests, as `config.EffectiveGithubProxy` gives it;
  `""` sends them directly. The engine does not read `config.toml` itself.
- `HTTPClient`: the client of git requests and downloads; redirects are limited as
  `httpclient.CheckRedirect` does.
- `Side`, `Platform`: the environment of the workspace. `Platform` `""` is the platform that
  the state file records, else `engine.CurrentPlatform()`.
- `BedrockLayout`: where assets of the types `mcpack`, `mcaddon` and `mcworld` go.
- `GameVersion`: the game version of a client instance, which satisfies the game dependency of
  its entries.
- `RunCommand`: how hook commands are run; `nil` runs them with the shell of the system.
- `ReadCurseForge`: reads the CurseForge API with the application's API key; `nil` means
  packages of `curseforge.com/<project>` cannot be read.
- `LegacyRoleVariants`: LeviLauncher's reading of `#client` dependencies of `tooth.json`
  packages (`protocol/lip-workspace.md`, "Role variants"). Off by default.
- `ConfirmHooks`: see "Callbacks".

The `Engine` methods take a `context.Context`. Each operation is atomic
(`protocol/lip-workspace.md`, "Atomicity"): when it fails or `ctx` is cancelled, the engine
undoes its changes to the workspace and returns the error, which matches `context.Canceled` or
`context.DeadlineExceeded` for a cancellation. An operation that changes a workspace holds its
workspace lock (`protocol/lip-workspace.md`, "Workspace lock"). When another operation, of any
process, holds it, the operation fails at once with a `*txn.BusyError` (`errors.As`) and does
not wait. An application that runs operations at the same time should run them one at a time
per workspace.

### Callbacks

- **Messages and progress**: the `report.Reporter` given to `engine.New` (and to the other
  packages that report) gets `Info`, `Success`, `Warning` and `Error` messages, and
  `Progress(id, message, percentage)`. A reporter that also implements
  `report.ProgressReporter` gets structured `report.Progress` updates instead: a stage
  (`resolve`, `git_fetch`, `download`, `extract`, `place`, `scripts`, `remove`, ...), the
  package, and `Current`/`Total` in a `Unit`, all from counted work. A Reporter must be safe
  for concurrent use. `nil` reports nothing.
- **Cancellation**: cancel the `ctx` of the operation.
- **Confirmation of hook commands**: `Options.ConfirmHooks` is called at most once per
  operation, with every package whose hook commands need the user's confirmation
  (`protocol/lip-workspace.md`, "Confirming hook commands"). Answering `false` skips their hook
  commands and the operation goes on; an error ends the operation. `nil` answers yes, as lip
  does without a terminal. It is never called in a dry run or when the operation runs no hooks.
- **Hook policy**: `engine.WithHookPolicy(ctx, engine.HookPolicy{NoHooks, Confirm})` carries the
  options `--no-hooks` and `--yes` of one operation in its context.
  `engine.SkipHooks(ctx, runHooks)` merges `NoHooks` with `run_hooks` (no hook runs when
  either says so) into the `ignoreScripts` argument. `engine.ConfirmHooksFor(ctx, fallback)`
  gives the `Options.ConfirmHooks` of the operation: the policy's `Confirm`, else `fallback`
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

`config.Store` reads and writes `config.toml` (`protocol/config.toml.md`), both scopes:

```go
s := &config.Store{OnIgnored: func(err error) { log.Print(err) }}
proxy, err := s.EffectiveGithubProxy()
runHooks, err := s.RunHooks()
err = s.Set(config.ScopeUser, config.GithubProxyKey, "https://proxy.example/")
```

- A missing, unreadable or invalid file gives no key a value. An unreadable or invalid file is
  also reported to `OnIgnored`, and it is not an error.
- A `liprc.json` of lip v0.x is converted to `config.toml` (`protocol/lip-compatibility.md`).
  `Store.DryRun` reads it without converting it.
- `Set` and `Delete` validate the key and the value (`*config.KeyError`,
  `*config.ValueError`). Each rewrites the file atomically, without the keys that are at their
  default.
- `config.EffectiveGithubProxy(value, configured, inMainlandChina)` chooses the proxy: the
  configured value (`""` is direct), else the automatic proxy `config.AutomaticGithubProxy`
  when the user is in mainland China, else direct.
- `config.IsMainlandChina(timeZone, locales)` is the rule of `protocol/config.toml.md`,
  "Region". `config.InMainlandChina()` applies it to `SystemTimeZone()` and `SystemLocales()`.
  `config.AppleLocale()` is the macOS locale, which the protocol does not read. An application
  started from the Finder may append it to the locales.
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
  LeviMC package (`protocol/lip-package.md`, "Local paths"). On success it returns the package
  argument; otherwise one of the stable errors above. With `ErrNotAPackage`, the caller may
  install the path as content (`localcontent.Read`).
- `modconfig.Read`, `Check` and `Save` edit the configuration files of a mod
  (`protocol/lip-tui.md`, "Configuration"). `modconfig.SchemaSource.Fetch` gets schema URLs,
  and `CacheDir` keeps their `http-<H>` cache entries.
- `deeplink.Parse` reads a `levimc://` link (`protocol/lip-uri.md`), its parameters in any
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
