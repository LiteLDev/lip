# Behavioral Specification — `lip`

## Purpose

`lip` (the CLI host and the C#, Go, and Java SDKs) manages Minecraft Bedrock workspaces, resolves and installs versioned packages atomically, parses and migrates package files, and exposes a uniform cross-language SDK contract governed by `protocol/`.

## Out of Scope

- `OOS-001`: `lip` and the SDKs SHALL NOT emit telemetry, analytics, or unsolicited network requests outside `protocol/effects.yaml`.
- `OOS-002`: The SDKs SHALL NOT execute platform-specific host responsibilities (installing or running the game, reading system proxy/locale/directories, running external commands, or handling non-built-in asset types) directly; all such operations belong exclusively to the host via `lip-sdk(3)` host interfaces.
- `OOS-003`: `lip` SHALL NOT write temporary files to the system temporary directory (`tmpdir: false` in `protocol/effects.yaml`).
- `OOS-004`: `lip` SHALL NOT write diagnostic messages or logs to `stdout`; `stdout` is reserved strictly for command data output.

## Requirements

### Requirement: REQ-PKG-001 Package Identifier Validation
WHEN a caller validates a package identifier, the `lip` SDK SHALL return `true` for identifiers conforming to `lip-package(7)` ("Package ids") and `false` for all other strings.

#### Scenario: Valid canonical package identifier
- **GIVEN** a package identifier string `github.com/LiteLDev/LeviOptimize`
- **WHEN** the identifier is validated by any SDK
- **THEN** the SDK returns `true`

#### Scenario: Invalid package identifier rejected
- **GIVEN** a string containing whitespace, uppercase scheme prefix, or empty path segments
- **WHEN** the identifier is validated by any SDK
- **THEN** the SDK returns `false`

### Requirement: REQ-PKG-002 Dependency Key Classification
WHEN a package file declares an entry in `deps`, the `lip` SDK SHALL expand short keys without `/` or leading `@` to `github.com/LiteLDev/<key>`, classify keys into `fake`, `ignored`, `virtual`, or `normal` per `lip-package(7)` ("Dependency kinds"), and reject invalid marker values or unsupported game variants.

#### Scenario: Short dependency key expansion
- **GIVEN** a `deps` entry `"LeviLamina" = "^1.0.0"`
- **WHEN** the dependency key is classified
- **THEN** it expands to `github.com/LiteLDev/LeviLamina` with kind `normal` and default variant `""`

#### Scenario: Invalid fake dependency marker rejected
- **GIVEN** a `deps` entry `"@library" = "^1.0.0"` whose value is not `"*"`
- **WHEN** the dependency entry is validated
- **THEN** the SDK rejects the package file as invalid

### Requirement: REQ-VER-001 Game Build Version Parsing
WHEN given a server or client game build string, the `lip` SDK SHALL derive its release version `a.b.c` and optional patch version `a.b.c-patch.d` without leading zeros according to `lip-package(7)` ("Game versions"), splitting `c >= 1000` into `c / 100` and `c % 100`.

#### Scenario: Four-part build string
- **GIVEN** a build string `1.21.90.03`
- **WHEN** parsed by `parseGame`
- **THEN** the release version is `1.21.90` and the patch version is `1.21.90-patch.3`

#### Scenario: Non-build string yields no version
- **GIVEN** a string `not-a-version`
- **WHEN** parsed by `parseGame`
- **THEN** both release and patch versions are absent (`null`)

### Requirement: REQ-WKS-001 Atomic Workspace Operations
IF a workspace install, update, uninstall, or setup operation fails after mutating workspace files, THEN the `lip` engine SHALL roll back all uncommitted mutations and leave `.lip/state.json` consistent with the workspace on disk.

#### Scenario: Rollback on mid-operation failure
- **GIVEN** an initialized workspace with a valid `.lip/state.json`
- **WHEN** an install operation fails while placing package assets
- **THEN** the engine reverts placed files and restores the prior `.lip/state.json` state

### Requirement: REQ-URI-001 Deep Link Round-Trip and Bounds
WHEN parsing or formatting a `levimc://` URI, the `lip` SDK SHALL reject invalid links, including links exceeding 2048 characters or containing leading/trailing whitespace, with `ERR_PKG_INVALID_ARGUMENT` and format query parameters in canonical order `variant`, `version`, `side` per `lip-uri(7)`.

#### Scenario: Canonical formatting round-trip
- **GIVEN** a module path, variant, version, and side
- **WHEN** formatted into a `levimc://` URI and parsed back
- **THEN** the parsed fields equal the original inputs and parameters appear in `variant`, `version`, `side` order

#### Scenario: Overlong URI rejected
- **GIVEN** a `levimc://` URI longer than 2048 characters
- **WHEN** parsed by any SDK
- **THEN** parsing fails with `ERR_PKG_INVALID_ARGUMENT`

#### Scenario: Invalid formatting input rejected
- **GIVEN** a module path with trailing whitespace or a tuple whose canonical URI exceeds 2048 characters
- **WHEN** formatted by any SDK
- **THEN** formatting fails with `ERR_PKG_INVALID_ARGUMENT` without returning a link

### Requirement: REQ-SDK-001 Cross-SDK Error Code Parity
The `lip` SDKs for C#, Go, and Java SHALL declare and report exclusively the canonical error codes defined in `lip-sdk(3)` ("Errors") and `tests/sdk/conformance/sdk/errors.json`, using `ERR_PKG_OPERATION_FAILED` as the fallback and never reporting retired codes.

#### Scenario: SDK error code table matches conformance fixture
- **GIVEN** `tests/sdk/conformance/sdk/errors.json`
- **WHEN** the declared error codes of the C#, Go, and Java SDKs are inspected
- **THEN** each SDK exposes the exact set of canonical codes and zero retired codes

### Requirement: REQ-SDK-002 Cross-SDK Public API Fidelity
The C#, Go, and Java SDKs SHALL expose the exact public types and members declared in `protocol/sdk/<language>/` with zero undeclared public API surface.

#### Scenario: Public API audit against language stubs
- **GIVEN** the compiled public surface of an SDK and its normative stub under `protocol/sdk/<language>/`
- **WHEN** the public API surface audit runs
- **THEN** every declared type and member matches with zero missing or undeclared public items

### Requirement: REQ-SDK-004 One Lip for Several Workspaces
WHEN operations of one `Lip` run on several workspaces, in turn or at the same time, the `lip` SDK SHALL give each operation the result that it has with a `Lip` of its own.

#### Scenario: Two workspaces in turn
- **GIVEN** one `Lip` and two workspaces with different installed packages
- **WHEN** the host plans an installation in the first, installs a package in the second, and carries out the plan in the first
- **THEN** each workspace holds exactly the packages that its own operations installed

#### Scenario: Two workspaces at the same time
- **GIVEN** one `Lip` and two workspaces
- **WHEN** an installation runs in each at the same time
- **THEN** both succeed and neither waits for the workspace lock of the other

### Requirement: REQ-SDK-005 Invalid Host Rejected
IF a `Host` has no `environment` or `profile`, an `environment` without a `cacheDir` or a `transport`, or a `profile` whose `side` is neither `server` nor `client` or whose `platform` is empty, THEN the `lip` SDK SHALL fail to create a `Lip` with `ERR_PKG_INVALID_ARGUMENT`.

#### Scenario: An unknown side
- **GIVEN** a `Host` whose `profile.side` is `desktop`
- **WHEN** the host creates a `Lip`
- **THEN** creating it fails with `ERR_PKG_INVALID_ARGUMENT`

#### Scenario: No cache directory
- **GIVEN** a `Host` whose `environment.cacheDir` is empty
- **WHEN** the host creates a `Lip`
- **THEN** creating it fails with `ERR_PKG_INVALID_ARGUMENT`

### Requirement: REQ-CFG-005 GitHub Proxy of the Host
WHEN an SDK sends a GitHub request, the `lip` SDK SHALL send it as `Host.config.githubProxy` says, and directly when that is empty or `Host.config` is absent.

#### Scenario: A proxy
- **GIVEN** a `Host.config` with a `githubProxy`
- **WHEN** an installation requests a package of GitHub
- **THEN** the request goes through that proxy

#### Scenario: No configuration
- **GIVEN** a host without a `Host.config`
- **WHEN** an installation requests a package of GitHub
- **THEN** the request goes to GitHub directly

### Requirement: REQ-CFG-006 Hook Commands Turned Off
WHILE `Host.config.ignoreScripts` is `true`, the `lip` SDK SHALL carry out installations, updates, uninstallations and setups as with `OperationOptions.ignoreScripts`.

#### Scenario: Hooks turned off
- **GIVEN** a `Host.config` whose `ignoreScripts` is `true` and a package with an installation hook
- **WHEN** the package is installed without `OperationOptions.ignoreScripts`
- **THEN** the package is installed and no hook command runs

### Requirement: REQ-CFG-008 Invalid GitHub Proxy of the Host
IF `Host.config.githubProxy` is neither empty nor a valid `github_proxy`, THEN the `lip` SDK SHALL fail to create a `Lip` with `ERR_PKG_INVALID_GITHUB_PROXY`.

#### Scenario: A proxy without a scheme
- **GIVEN** a `Host.config` whose `githubProxy` is `example.com/mirror`
- **WHEN** the host creates a `Lip`
- **THEN** creating it fails with `ERR_PKG_INVALID_GITHUB_PROXY`

#### Scenario: A proxy that is no HTTP URL
- **GIVEN** a `Host.config` whose `githubProxy` is `socks5://127.0.0.1:1080`
- **WHEN** the host creates a `Lip`
- **THEN** creating it fails with `ERR_PKG_INVALID_GITHUB_PROXY`

### Requirement: REQ-CLI-001 Stream Separation and Exit Status
WHEN any `lip` command executes, the `lip` CLI SHALL write command results exclusively to `stdout`, write user-facing diagnostics and errors exclusively to `stderr`, and exit with `0` on success or a documented non-zero status code per `lip(1)` on failure.

#### Scenario: Usage error exits non-zero on stderr
- **GIVEN** an invocation of `lip` with an unknown option
- **WHEN** `lip` runs
- **THEN** `stdout` is empty, an error message is written to `stderr`, and the exit status is non-zero

### Requirement: REQ-WKS-002 Installed Packages Satisfy Dependencies Locally
WHEN an installed package has the same source as a dependency `(k, R)`, its recorded version satisfies `R`, and the operation's environment equals that of `.lip/state.json`, the `lip` engine SHALL satisfy that dependency from the recorded package per `lip-workspace(7)` ("Valid states") without querying the package's remote source.

#### Scenario: Installed dependency reused without network access
- **GIVEN** an installed dependency package from a remote repository or a `SourceProvider`, with or without a ref
- **WHEN** an install or update operation resolves a dependency that the recorded version satisfies
- **THEN** the engine keeps the installed package and sends no request for that dependency's source

#### Scenario: Install request for the installed version of a dependency package
- **GIVEN** an installed dependency package at version `V`
- **WHEN** an install request names the same source with the ref `@V`
- **THEN** the engine marks the package explicitly installed without querying its source

#### Scenario: Unsatisfied dependency is resolved from its source
- **GIVEN** an installed dependency package whose version does not satisfy a new dependency
- **WHEN** an install operation resolves that dependency
- **THEN** the engine resolves the dependency from its source

### Requirement: REQ-WKS-003 Uninstall Decides From Recorded State
WHEN an uninstall operation decides which packages stay installed, the `lip` engine SHALL keep exactly the packages reachable from the remaining explicitly installed packages over recorded dependencies, matching each dependency to the installed package of the same identity whose version satisfies its range, falling back to resolving from remote sources only when a reachable dependency has no such package.

#### Scenario: Uninstall offline
- **GIVEN** a workspace whose installed packages depend on packages from git, a `SourceProvider`, a URL, or a local path
- **WHEN** one explicitly installed package is uninstalled
- **THEN** the operation succeeds with zero network requests and zero `SourceProvider` lookups

#### Scenario: Still-needed package becomes a dependency
- **GIVEN** an explicitly installed package that another remaining explicitly installed package depends on
- **WHEN** that package is uninstalled
- **THEN** it stays installed as a dependency package

#### Scenario: Missing dependency falls back to resolution
- **GIVEN** a remaining explicitly installed package with a dependency that no installed package satisfies
- **WHEN** another package is uninstalled
- **THEN** the engine resolves that dependency from its source

### Requirement: REQ-WKS-004 Uninstall Leaves the Game Alone
WHEN an uninstall operation runs, the `lip` engine SHALL keep the game and its state record unchanged without reading a builds list, calling `Confirmer.confirmGame`, or calling `GameProvider.install`, whether or not the game satisfies the game dependencies of the kept packages.

#### Scenario: Kept package with an unsatisfied game dependency
- **GIVEN** a remaining explicitly installed package whose game dependency the workspace game does not satisfy
- **WHEN** another package is uninstalled
- **THEN** the operation succeeds, reads no builds list, and leaves the game record unchanged

### Requirement: REQ-WKS-005 Planning Stops After Resolution
WHEN `Lip.plan` or `Lip.planSetup` runs, the `lip` engine SHALL return the resolved package changes after rejecting unsupported asset types with `ERR_PKG_UNSUPPORTED_ASSET` and reporting the planned changes and the hook commands needing confirmation, without downloading assets or calling `AssetHandler.planInstall`.

#### Scenario: Plan without asset downloads
- **GIVEN** a package with a downloadable asset, a host-handled asset, and an unconfirmed hook command
- **WHEN** `Lip.plan` or `Lip.planSetup` plans its installation
- **THEN** the result lists the package, the reporter receives the hook command, no asset is downloaded, and `planInstall` is not called

#### Scenario: Unsupported asset type in a plan
- **GIVEN** a package with an asset type that no `AssetHandler` handles
- **WHEN** `Lip.plan` plans its installation
- **THEN** planning fails with `ERR_PKG_UNSUPPORTED_ASSET`

#### Scenario: Dry run still validates assets
- **GIVEN** a package with a host-handled asset
- **WHEN** `Lip.install` runs with `dryRun`
- **THEN** `AssetHandler.planInstall` is called

### Requirement: REQ-WKS-006 Concurrent Preparation Outside the Lock
WHERE `Host.profile.concurrent` is enabled, WHEN `Lip.install`, `Lip.update`, or `Lip.setup` runs without `dryRun` and no interrupted operation needs recovery, the `lip` engine SHALL resolve the requests and download their assets into the cache before taking the workspace lock, without writing to the workspace or calling `Confirmer`, `AssetHandler`, or `GameProvider.install`.

#### Scenario: Overlapping downloads on one workspace
- **GIVEN** a `Lip` with `concurrent` enabled
- **WHEN** it installs two different packages in one workspace at the same time
- **THEN** both asset downloads are in progress at once and both packages end up installed

#### Scenario: Preparation skipped while an interrupted operation needs recovery
- **GIVEN** a `Lip` with `concurrent` enabled and a workspace that an interrupted operation left unrecovered
- **WHEN** an install runs
- **THEN** it downloads nothing before it holds the workspace lock and has recovered that operation

### Requirement: REQ-WKS-007 Concurrent Operations Queue for the Lock
WHERE `Host.profile.concurrent` is enabled, WHEN another operation holds the workspace lock, the `lip` engine SHALL wait for the lock in arrival order within the process until it is free or the call is cancelled, and then carry out the whole operation on the state read under the lock, discarding errors seen before the lock was taken.

#### Scenario: Waiting instead of failing
- **GIVEN** a `Lip` with `concurrent` enabled and another operation holding the workspace lock
- **WHEN** `install`, `update`, `uninstall`, `setup`, `adopt`, `recover`, or `releaseLocalOwner` is called
- **THEN** the call waits and proceeds once the lock is released

#### Scenario: Cancelled while waiting
- **GIVEN** a call waiting for the workspace lock
- **WHEN** the call is cancelled
- **THEN** it fails with `ERR_PKG_TASK_CANCELLED` and changes nothing

#### Scenario: Same package installed twice
- **GIVEN** two concurrent installs of the same package
- **WHEN** both run
- **THEN** one succeeds and the other fails with `ERR_PKG_ALREADY_INSTALLED`

#### Scenario: Default mode still fails at once
- **GIVEN** a `Lip` without `concurrent` and another operation holding the workspace lock
- **WHEN** an install runs
- **THEN** it fails at once with `ERR_PKG_WORKSPACE_LOCKED`

### Requirement: REQ-WKS-008 Isolation of Concurrent Operations
IF one of several concurrent operations on a workspace fails or is cancelled, THEN the `lip` engine SHALL undo only that operation's changes and let every other operation complete.

#### Scenario: One download fails
- **GIVEN** two concurrent installs, one of whose assets cannot be downloaded
- **WHEN** both run
- **THEN** that install fails and the other package is installed

#### Scenario: Cancelling a shared download
- **GIVEN** two concurrent installs that need the same asset URL
- **WHEN** one is cancelled during the download
- **THEN** the cancelled install fails with `ERR_PKG_TASK_CANCELLED` and the other succeeds

### Requirement: REQ-WKS-009 Parallel Fetching Within an Operation
WHEN one operation needs several independent asset downloads, the `lip` engine SHALL fetch them in parallel and report the same result, and the same first error in installation order, as fetching them one after another.

#### Scenario: Assets of one install overlap
- **GIVEN** an install of two packages with separate assets
- **WHEN** the install runs
- **THEN** both downloads are in progress at once

#### Scenario: Deterministic error
- **GIVEN** an install whose packages fail in different ways
- **WHEN** the later package's download fails first
- **THEN** the engine reports the error of the earlier package in installation order

### Requirement: REQ-SDK-003 Streamed Archive Access
WHERE an `ArchiveReader` also implements `StreamArchiveReader`, the `lip` engine SHALL read its files through `openStream`, whose bytes equal those that `open` returns.

#### Scenario: Host-provided stream
- **GIVEN** a `SourceProvider` whose archive implements `StreamArchiveReader`
- **WHEN** a package from it is installed
- **THEN** the engine reads through `openStream` and installs the same content

#### Scenario: SDK-provided stream
- **GIVEN** an archive that the SDK passes to `AssetHandler.planInstall`
- **WHEN** the host reads a file through `openStream`
- **THEN** the bytes equal those of `open`

## Invariants

### Invariant: INV-URI-001 Deep Link Format-Parse Idempotency
- **Category:** `idempotency`
- **Verification:** `contract`

The `lip` SDK SHALL guarantee that for every valid deep link tuple `(modulePath, variant, version, side)` within 2048 characters, `parse(format(x))` equals `x` identically across C#, Go, and Java.

### Invariant: INV-WKS-001 State File Atomic Persistence
- **Category:** `integrity`
- **Verification:** `contract`

The `lip` engine SHALL replace `.lip/state.json` as a whole, so that no reader ever observes a partially written state file.

### Invariant: INV-SDK-001 Deterministic Conformance Across SDKs
- **Category:** `determinism`
- **Verification:** `contract`

The C#, Go, and Java SDKs SHALL produce identical outputs for every language-agnostic fixture in `tests/sdk/conformance/` covering behaviors they implement.

### Invariant: INV-WKS-002 Uninstall Preserves Unrelated Records
- **Category:** `integrity`
- **Verification:** `pbt`

The `lip` engine SHALL guarantee that an uninstall decided from recorded state leaves every kept package record unchanged, except `explicit` of a demoted package and the members that `lip-workspace(7)` ("Operations") changes, and keeps the relative order of kept packages.

### Invariant: INV-WKS-003 Serializable Concurrent Operations
- **Category:** `integrity`
- **Verification:** `pbt`

The `lip` engine SHALL guarantee that the workspace state and the outcomes of concurrent operations equal those of some serial execution of the same operations.
