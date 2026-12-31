# lip Conformance Fixtures

Language-agnostic golden fixtures for the lip protocol (`protocol/`). Every implementation of a
behavior that `protocol/` describes must pass the fixtures of that behavior: the C# SDK and the
`lip` CLI (`sdk/csharp/`, `cli/`), the Go SDK (`sdk/go/`) and the Java SDK (`sdk/java/`). A fixture that
disagrees with `protocol/` is wrong; fix the fixture, never the protocol to match it.

## Layout

```
tests/sdk/conformance/
├── catalog/
│   ├── heat.json                 # Popularity: k, percentile and heat (lip-catalog.md, "Popularity")
│   ├── heat-edge.json            # Popularity: reading stars, downloads and ids (lip-catalog.md, "Members", "Popularity")
│   ├── offered.json              # Offered variants, for lip and for a launcher (lip-catalog.md, "Offered variants")
│   ├── installvariant.json       # The variant a launcher asks for (lip-catalog.md, "Legacy client variants")
│   ├── loaderlist.json           # The loader list (lip-catalog.md, "Compatibility of the client")
│   ├── compat.json               # Compatibility of the server (lip-catalog.md, "Compatibility of the server")
│   ├── clientgame.json           # The game of an instance and the ranges it satisfies (lip-catalog.md, "Compatibility of the client")
│   ├── versionlist.json          # The versions that the catalogue lists for a package (lip-sdk.md, "Version lists")
│   └── mods/<id>/index.json      # Real files of the catalogue, as https://levimc.org/api/v5/mods/<id>/index.json serves them
├── server/
│   ├── bds-versions.json         # The real builds list (lip-package.md, "The server")
│   └── packages.json             # The packages of github.com/LiteLDev/bds that it names (lip-package.md, "The server")
├── mc/
│   ├── gdk-versions.json         # The real list of versions of the client for win-x64 (lip-catalog.md, "Versions of the client")
│   ├── android-versions.json     # The real list of versions of the client for Android (lip-catalog.md, "Versions of the client")
│   └── clientversions.json       # The versions of the client read from them (lip-catalog.md, "Versions of the client")
├── versions/
│   └── game.json                 # Game versions of the builds of the server and of the client (lip-package.md, lip-sdk.md, "Game versions")
├── ids/
│   ├── depkinds.json             # Dependency kinds of the keys of "deps" (lip-package.md, "Dependency kinds")
│   └── library.json              # Libraries: @library, declared or implicit (lip-package.md, "Dependency kinds")
├── sdk/
│   ├── errors.json               # The error codes of the SDKs (lip-sdk.md, "Errors")
│   └── progress.json             # The progress record, its stages and units (lip-sdk.md, "Progress")
├── config/
│   └── cases.json                # The configuration that the host stores, and the GitHub proxy of an engine (lip-sdk.md, "config", "engine")
├── engine/
│   ├── uninstall.json            # Uninstall, local dependency reuse and planning (lip-workspace(7), lip-sdk(3))
│   └── concurrency.json          # Concurrent operations and parallel fetching (lip-sdk(3), lip-workspace(7))
├── deeplink/
│   └── cases.json                # levimc:// links: reading and writing (lip-uri.md)
├── package-id/
│   └── cases.json                # Package ids: which strings are valid (lip-package.md, "Package ids")
├── modorder/
│   └── cases.json                # mods/.load_order.json: writing, reading, legacy files (lip-modorder.md)
├── migrate/
│   └── derive.jsonl.gz           # tooth.json -> package file derivation (lip-compatibility.md, "tooth.json")
└── parse/
    ├── templates.jsonl           # Package template rendering golden cases
    └── tomlparse.jsonl.gz        # TOML parsing golden cases
```

The files of `catalog/mods/` are, for `<id>`:

- `github.com/LiteLDev/LeviLamina`: the file of LeviLamina, which `index.json` does not list; the
  loader list, the versions of LeviLamina for a game, `builds`; versions of format 4 and versions
  read from a `tooth.json`, 0.4.0 and 0.4.1 with client entries and no `builds`.
- `github.com/amatouhake/Lamium`: versions of format 4 with a variant `"client"` of their own.
- `github.com/CoralFans-Dev/CoralMap`: versions read from a `tooth.json` whose `"client"` the
  catalogue folded into `""`; client entries only; `latest` names `""`.
- `github.com/Unny984/Zoomidy`: `"client_26_10"` and `"client_26_51"` folded into `"26_10"` and
  `"26_51"`.
- `github.com/LiteLDev/mimalloc`: `"client"` folded into `""`, its server entry left out;
  prereleases.
- `github.com/GroupMountain/FuckNetherHeight`: a variant `"client"` read from a `tooth.json`
  without client entries, which the catalogue keeps and `latest` names, and which lip does not
  offer although it has a server entry.

## Sources

The files of `catalog/mods/`, `server/bds-versions.json` and `mc/*-versions.json` are real files
of version 5 of the API of levimc.org, kept byte for byte as levimc.org served them on
2026-12-15 at 04:08 UTC (`Last-Modified: Tue, 15 Dec 2026 02:49:23 GMT`; Lamium and `mc/android-versions.json` 02:49:24 GMT).
Do not edit them; to update them, download them again and recompute every fixture that reads
them.

| Fixture | URL |
|---|---|
| `catalog/mods/<id>/index.json` | `https://levimc.org/api/v5/mods/<id>/index.json` |
| `server/bds-versions.json` | `https://levimc.org/api/v5/mc/bds/versions/index.json` |
| `mc/gdk-versions.json` | `https://levimc.org/api/v5/mc/gdk/versions/index.json` |
| `mc/android-versions.json` | `https://levimc.org/api/v5/mc/android/versions/index.json` |

Every other fixture is written for the behavior it tests; its mods, ids and versions need not
exist. The expected values of `catalog/offered.json`, `catalog/installvariant.json`,
`catalog/loaderlist.json`, `server/packages.json` and `mc/clientversions.json`, and the cases of
`catalog/compat.json` that read real versions, and the `files` of `versions/game.json` and the
`versions` of `catalog/versionlist.json`, were computed from the real files by the rules of
`protocol/`.

## Fixture Formats

- **`catalog/heat.json`**: an object with `"mods"`, an array of `{id, stars, downloads?, k,
  percentile, heat}` in the order of `index.json`. Ranking the mods by their `stars` and
  `downloads` (a missing `downloads` is no download count) must give each its `k`, `percentile`
  and `heat` as lip-catalog(7), "Popularity", defines them.
- **`catalog/heat-edge.json`**: an object with `"cases"`, an array of `{description, mods,
  ranks}`: `mods` is the `mods` of an `index.json`, its members as the file may have them
  (fractional, negative, missing or non-number `stars` and `downloads`, which are read as
  missing, and integers written with a zero fraction or an exponent, such as `3.0` and `1e2`,
  which are not; missing, empty, non-string, white-space and repeated `id`s), and `ranks` an
  array of `{id, k, percentile, heat}`, one for each mod that reading leaves in, in their
  order. Each case is ranked on its own.
- **`catalog/mods/<id>/index.json`**: a file of the catalogue (lip-catalog(7), "Files"), as
  levimc.org serves it.
- **`catalog/offered.json`**: an object with `"mods"`, an array of `{description, file,
  latestVersion, lipFirst, versions}`: `file` is the path of a file of `catalog/mods/`, relative
  to `catalog/`; `latestVersion` the `version` of its latest version; `lipFirst` the variant that
  `lip` offers first (`null` for none); and `versions` an array of `{version, lip, launcher}`,
  one for each version of the file, in its order: `lip` the variants that the version offers to
  `lip`, in order, and `launcher` an object mapping the platforms `win-x64` and `android-arm64`
  of an instance to the variants that the version offers to a launcher on that platform, in
  order.
- **`catalog/installvariant.json`**: an object with `"cases"`, an array of `{description, file,
  version, variant, request, fallback}`: when a launcher installs `variant` of the version
  `version` of the file `file` (relative to `catalog/`), it asks for the variant `request`;
  `fallback` is `true` when it asks for `variant` instead if the release has no variant
  `request`, and `false` when it asks for `request` alone.
- **`catalog/loaderlist.json`**: an object with `file`, the path of the file of LeviLamina
  relative to `catalog/`; `games`, an object mapping each game of the loader list, as the file
  writes it, to its versions of LeviLamina in order; and `lookups`, an array of `{description,
  game, versions}`: the versions of LeviLamina, in order, that the loader list has for the game
  of an instance `game`.
- **`catalog/compat.json`**: an object with `"server"`, an array of `{description, version,
  variant, game, loader, fits}`: whether `variant` of `version` fits a workspace of the server
  whose game and loader versions are `game` and `loader` (`null` for none). Some cases hold a
  real version of a file of `catalog/mods/`.
- **`catalog/clientgame.json`**: an object with `"cases"`, an array of `{description, game,
  range, satisfies}`: whether the game of an instance `game` satisfies `range`, the range of a
  dependency on `github.com/LiteLDev/minecraft`.
- **`server/bds-versions.json`**: a builds list (lip-package(7), "The server"), as levimc.org
  serves it.
- **`server/packages.json`**: an object with `file`, `"server/bds-versions.json"`, and
  `packages`, an array of `{version, variants}`, one for each package of
  `github.com/LiteLDev/bds` that the builds list names, from the highest version to the
  lowest: `variants` maps each of its variants (`""`, `"windows"`, `"linux"`) to the build B of
  its entry.
- **`mc/gdk-versions.json`**, **`mc/android-versions.json`**: files of the versions of the
  client (lip-catalog(7), "Versions of the client"), as levimc.org serves them.
- **`mc/clientversions.json`**: an object with
  - `"files"`: `{platform, file, versions}`: the versions of the client of the platform
    `platform` read from `file`, relative to `tests/sdk/conformance/`;
  - `"cases"`: `{description, platform, document, versions}`: the same for a file whose value
    is `document`;

  where `versions` is an array of `{version, preview}` in order: each version of the client as
  the file writes it, and whether it is a preview.
- **`versions/game.json`**: an object with
  - `"parse"`: `{description, build, release, patch}`: the game versions of the build `build`, one
    rule for the server and the client: a build of three or four decimal numbers, optionally
    after `v` or `V`, has the release `a.b.c` and, when it has a fourth number d, the patch
    `a.b.c-patch.d`, the numbers written without leading zeros; when c is 1000 or more, c' = c / 100
    (rounded down) and d' = c % 100 stand for c and d, so that the build has a patch even of three
    numbers. `release` and `patch` are `null` for none; a string that is not a build has neither;
  - `"files"`: `{side, platform, file, members, builds, versions}`, one for each list of builds
    of the real files: the builds of `side` (`"server"` or `"client"`) for `platform`, read from
    the arrays `members` of `file` (relative to `tests/sdk/conformance/`) in this order: `builds` is an
    array of `{build, preview, release, patch}`, one for each build as the file writes it, in
    order (`preview` is `true` for a build of `"preview"` of `mc/gdk-versions.json` and for one
    whose `beta` is `true` in `mc/android-versions.json`); `versions` is an array of `{version,
    build}`, one for each release and patch of these builds, from the highest version to the
    lowest by SemVer precedence, `build` being the first build of `builds` that has it.

  The versions of the server agree with `server/packages.json`: those of `server/win-x64` with
  its variants `""` and `"windows"`, those of `server/linux-x64` with its variant `"linux"`.
- **`ids/depkinds.json`**: an object with
  - `"cases"`: `{description, key, value, kind, short, expanded, id, variant, buildHint,
    canonical}`: the kind of the key `key` of `deps` whose value is `value`. `kind` is
    - `"fake"`: `@modpack` (a modpack) or `@library` (a prerequisite library), each with the
      value `"*"`; a marker that is never resolved;
    - `"ignored"`: any other key that starts with `@`, whatever its value;
    - `"virtual"`: the game, `github.com/LiteLDev/minecraft[#v]`, or its legacy alias
      `github.com/LiteLDev/bds[#v]`, compared ASCII case-insensitively, v being `""`,
      `"windows"` or `"linux"`;
    - `"normal"`: any other key.

    `short` is `true` for a short key, one without `/` that does not start with `@`, which is
    first `expanded` to `github.com/LiteLDev/<key>` (its `#variant` kept) and then classified;
    `expanded` is `key` itself otherwise. `id` is the package id that the key depends on,
    `github.com/LiteLDev/minecraft` for every virtual key, `null` for a fake or ignored one;
    `variant` the variant of a normal key (`""` for the default), `null` otherwise; `buildHint`
    the variant v of a virtual key (`""` without one), `null` otherwise; `canonical` the key that
    a writer writes for a virtual key, `github.com/LiteLDev/minecraft` or
    `github.com/LiteLDev/minecraft#<v>` (so `bds#linux` is `minecraft#linux`), `null` otherwise;
  - `"invalid"`: `{description, key, value}`: entries of `deps` that must be rejected: `@modpack`
    or `@library` with a value other than `"*"`, `minecraft` or `bds` with a variant other than
    `""`, `"windows"` and `"linux"`, and any key with an empty variant after `#`, short keys
    included.

  Keys that start with `@` are compared case-sensitively: `@Modpack` and `@LIBRARY` are ignored.
- **`ids/library.json`**: an object with `"implicitLibrary"`, the GitHub addresses whose package
  files are read as if they declared `"@library" = "*"` (an implicit `@library`; transitional,
  until those packages declare it), and `"cases"`, an array of `{description, id, deps,
  library}`: whether the package `id`, whose entry has the `deps` `deps`, is a library: it
  declares `"@library" = "*"`, or `id` equals an address of `implicitLibrary`, compared ASCII
  case-insensitively as package ids are.
- **`catalog/versionlist.json`**: an object with `"cases"`, an array of `{description, id, url,
  file, versions}`: the versions that the catalogue lists for the package `id`, the `version` of
  each member of `versions` of the file of the catalogue at `url` (`file`, relative to
  `catalog/`), in its order. This is a read for user interfaces; it says nothing about where an
  engine takes the versions of a package from when it resolves one.
- **`sdk/errors.json`**: an object with `"codes"`, an array of `{code, meaning}`, every error
  code that an SDK reports, each SDK reporting exactly these, with its meaning as lip-sdk(3),
  "Errors", writes it; `"fallback"`, the code of a failure that no other code names (a failure
  of the host's own interfaces keeps the host's code); and `"retired"`, an object mapping
  spellings that no SDK may report to the code that replaces each.
- **`sdk/progress.json`**: an object with `"fields"`, the members of the progress record in
  its JSON form; `"stages"` and `"units"`, the values of its `stage` and `unit`, each SDK having
  exactly these; `"stageUnits"`, an object mapping each stage to the units that its records
  count in; and `"unknownTotal"`, the `total` that means an unknown total.
- **`config/cases.json`**: an object with
  - `"store"`: `{description, stored, operation, scope, key?, value?, noWorkspace?, result?,
    error?, warnings?, after?}`: `operation` (`"get"`, `"list"`, `"set"` or `"delete"`) of a
    `ConfigStore` in `scope`, opened with a workspace unless `noWorkspace` is `true`, on a host
    whose `ConfigProvider` holds `stored`, the values of `"user"` and `"workspace"`, or that has
    none when `stored` is `null`. `result` is the value of a `get` (`null` for none) or the
    values by key of a `list`; `error` the code of the failure, before which a provider is not
    called; `warnings` the keys that the warnings name, one for each, none when absent; and
    `after` what the provider then holds, `stored` when absent;
  - `"githubProxy"`: `{description, option, provider, stored, timeZone, host}`: the host of the
    URL of the first request that an engine sends when it plans the installation of a package of
    `github.com`, with `EngineOptions.githubProxy` `option`, on a host in `timeZone` without
    locales, whose `ConfigProvider`, when `provider` is `true`, holds the `github_proxy`
    `stored`. `null` is no value.
- **`engine/uninstall.json`**: an object with `"cases"`, each an engine operation on a prepared
  workspace (lip-workspace(7), "Valid states", "Operations", "The game"; lip-sdk(3), "Planning").
  `"requirements"` names the requirements of `protocol/behavior.md` that the case covers.
  - Workspace: `side` (default `"server"`), platform `"win-x64"`, `legacyRoleVariants` (default
    false), and `game` (default `"1.26.60.6"`, `null` for none; build hint `"windows"` on the
    server, `""` on the client), recorded in `.lip/state.json`. A `GameProvider` reports
    `reportedGame` (default: `game`; `null` for none) with the same build hint.
  - A package `{id, version, variant?, deps?, assets?, hook?}` has one entry for the environment.
    `n` is the last element of `id`. Its assets are, in order, a `"self"` asset placing `data`
    at `pkgs/<n>/data`, then for each type in `assets` an asset of that type with the URL
    `https://assets.example/<n>-<type>.zip` (a `"zip"` asset places `data` at
    `pkgs/<n>/zip`). `hook` is its only `post_install` command.
  - `installed` packages are written to the state file in order, with `explicit` and the file
    `pkgs/<n>/data`, which exists. By `source`: `git` records `ref` (default the identity) and
    `commit`; `provided` records the identity and no commit; `url` records
    `https://files.example/<n>.zip`; `local` records the `file:` URI of a directory outside the
    workspace holding the package; `store` records the `file:` URI of a ZIP of the package at
    `.lip/local/<sha256>`.
  - Host: a `SourceProvider` handles every location starting with `provided.example/` and serves
    `available` in order and no local content; an `AssetHandler` handles only `"mcpack"` and plans no writes; the
    `Confirmer` agrees to hooks and refuses game changes; a `CommandRunner` succeeds. The
    transport serves every `https://assets.example/` URL as a ZIP holding `data` and, for
    `planSetup` only, `server/bds-versions.json` as the builds list; every other request fails.
  - `operation`: `install`, `update`, `uninstall` (with `dryRun` and `noDependencies`), `plan`,
    `planUpdate`, or `planSetup` (the workspace game's build and build hint, no loader, `requests` as extra requests).
  - `expect`: `error` is the error code, and the state is unchanged. Otherwise `packages` is the
    resulting state as `{identity, version, explicit}`, in order for `uninstall` (unless
    `unordered`) and as a set otherwise; the files of removed packages are gone and the game record is unchanged.
    `offline`: no transport request and no `listVersions` or `readPackage` call. `noNetwork`: no
    transport request. `queried` / `notQueried`: locations that the `SourceProvider` was / was
    not asked for. `plan`: the planned packages. `noAssets`: no asset URL requested and no
    `planInstall` call. `assetsUsed`: both happened. `reports`: text in some reporter message.
    No uninstall case may call `confirmGame` or `GameProvider.install`.
- **`engine/concurrency.json`**: an object with `"cases"` of operations run at the same time on
  one workspace (lip-sdk(3), "Concurrent operations"; lip-workspace(7), "Installing and
  uninstalling").
  - Workspace: side `"server"`, platform `"win-x64"`, game `"1.26.60.6"` (build hint
    `"windows"`), recorded and reported by a `GameProvider`. Engines use `concurrent`; each call
    has its own engine unless `sharedEngine`. All share one cache directory and transport.
  - A package `{name, version, deps?, asset?, dest?, missing?, badPlace?, hook?}` has the id
    `provided.example/<name>`, served by a thread-safe `SourceProvider`. Each of `deps` is a
    dependency with range `"*"`. Its only asset is a `"zip"` at
    `https://assets.example/<asset>.zip` (`asset` defaults to `name`) placing `data` (or
    `absent` with `badPlace`) at `dest` (default `pkgs/<name>/data`). The ZIP holds `data`. With
    `missing` the URL answers 404. `hook` is a `post_install` command; the `Confirmer` agrees
    and the `CommandRunner` exits 1 for `fail`. `installed` packages are installed beforehand.
    The transport also serves `server/bds-versions.json` as the builds list.
  - `calls` start together. `requests` are package names; `setup` keeps the workspace game,
    without loader, with `requests` as extra requests.
  - `barrier`: the transport holds requests for these assets until all of them have arrived
    (failing the test after a generous timeout). Calls with `cancel` are cancelled once the
    barrier is reached, and the held requests are released after that call has returned.
    `delay`: these assets answer after every other asset has answered.
  - `expect.outcomes`: `"ok"` or the error code of each call, compared as a sorted list.
    `installed`: the resulting `<name>@<version>` set, or one of `installedOneOf`; each
    installed package's file exists, no other file below `pkgs/` exists, and no journal is left.
    `sameAsSerial`: with the outcome `"*"`, the error code equals that of installing only the
    first request.
- **`package-id/cases.json`**: an object with `"valid"`, strings that are package ids, and
  `"invalid"`, strings that are not (lip-package(7), "Package ids"). Each SDK must accept exactly
  the strings of `"valid"` as a package id.
- **`deeplink/cases.json`**: an object with
  - `"maxLength"`: `2048`;
  - `"valid"`: links with what reading each gives: `action`, `modulePath`, `version` (`null`
    for none), `variant` (`""` for the default), `side` (`null` for none) and
    `packageArgument`;
  - `"invalid"`: links that must be rejected, white space at either end included;
  - `"format"`: `{modulePath, version, variant, side}` with the canonical form `uri` that
    writing a link of them must give, its parameters in the order `variant`, `version`,
    `side`, which reading `uri` must give back.
- **`modorder/cases.json`**: an object with
  - `"cases"`: `{directories, state, preferred?, order}`: the mod directories of an instance,
    its state file (`null` for none) and its preferred order (absent for none), with the load
    order that writing must give;
  - `"reading"`: `{directories, file, load}`: the mod directories and the text of
    `mods/.load_order.json` (`null` for none), with the order in which a reader loads them;
  - `"legacy"`: `{files, preferred}`: the earlier files of LeviLauncher for Android in `mods/`,
    by name, with the preferred order read from them.
- **`parse/tomlparse.jsonl.gz`**: gzipped JSON Lines of `{in (base64 TOML), kind ("OK"|"ERR"),
  out}`.
- **`parse/templates.jsonl`**: JSON Lines of `{template, model (JSON string), want, err}`.
- **`migrate/derive.jsonl.gz`**: gzipped JSON Lines of `{name, tooth, results}`: `tooth` is the
  text of a `tooth.json`, and `results` an array of `{side, platform, tag?, toml?, err?}`: the
  package file derived from it for the environment (`side`, `platform`), with the version of
  `tag` when given, written as TOML in `toml`; or, in `err`, `"format"` for a package format
  error and `"other"` for any other failure.

## Consuming Fixtures

The fixtures are read from this directory: implementations keep no copies of them, in their
test resources or elsewhere. Each SDK reads every fixture of the behaviors it implements:

| Fixture | C# (`lip`) | Go | Java |
|---|---|---|---|
| `catalog/heat.json`, `catalog/heat-edge.json` | yes | yes | yes |
| `catalog/offered.json` (C#: `lip`, `lipFirst` and `launcher`; Go and Java: `launcher`, and `lip` and `lipFirst` when they offer variants to a server) | yes | yes | yes |
| `catalog/installvariant.json` (the client) | yes | yes | yes |
| `catalog/loaderlist.json` (the client) | yes | yes | yes |
| `catalog/mods/**` (through the fixtures above that name them) | yes | yes | yes |
| `catalog/compat.json` (the server: `lip` and the Java SDK) | yes | no | yes |
| `catalog/clientgame.json` (the client) | yes | yes | yes |
| `server/bds-versions.json`, `server/packages.json` (the server: `lip` and the Java SDK) | yes | no | yes |
| `mc/gdk-versions.json`, `mc/android-versions.json`, `mc/clientversions.json` (the client) | yes | yes | yes |
| `versions/game.json` (`parse`, and `files` of both sides) | yes | yes | yes |
| `ids/depkinds.json`, `ids/library.json` | yes | yes | yes |
| `catalog/versionlist.json` | yes | yes | yes |
| `sdk/errors.json`, `sdk/progress.json` | yes | yes | yes |
| `config/cases.json` | yes | yes | yes |
| `engine/uninstall.json`, `engine/concurrency.json` | yes | yes | yes |
| `deeplink/cases.json` | yes | yes | yes |
| `package-id/cases.json` | yes | yes | yes |
| `modorder/cases.json` | yes | yes | yes |
| `migrate/derive.jsonl.gz` | yes | yes | yes |
| `parse/templates.jsonl`, `parse/tomlparse.jsonl.gz` | yes | yes | yes |

So C# and Java read every fixture, and Go reads every fixture except those of the server
(`catalog/compat.json`, `server/`). A new fixture is added to this table.

- **C# (`sdk/csharp/tests/Lip.Sdk.Tests/`)**: `Lip.Sdk.Tests.csproj` links each fixture from
  `..\..\..\..\tests\sdk\conformance\...` into the test output directory under `tests/sdk/conformance/`, and the tests
  read them from `AppContext.BaseDirectory`.
- **Go (`sdk/go`)**: a test reads a fixture by its path relative to the directory of its
  package, `../../../tests/sdk/conformance/...` for a package directly in `sdk/go/`, such as
  `sdk/go/ids`.
- **Java (`sdk/java`)**: `build.gradle` sets the system property `lip.conformance` of the test
  task to the absolute path of `../../tests/sdk/conformance`, and the tests read the fixtures below it.
