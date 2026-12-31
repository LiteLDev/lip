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
IF a workspace install, update, uninstall, or setup operation fails after mutating workspace files, THEN the `lip` engine SHALL roll back all uncommitted mutations using `.lip/journal` and leave `.lip/state.json` consistent with the workspace on disk.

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

### Requirement: REQ-CFG-001 Configuration Stored by the Host
WHEN a caller reads or changes the configuration through an SDK, the `lip` SDK SHALL read and change it only through `Host.configProvider`, passing the absolute path of the workspace for the workspace scope and no path for the user scope.

#### Scenario: Setting a key of each scope
- **GIVEN** a host with a `ConfigProvider` and a `ConfigStore` opened with a workspace
- **WHEN** the caller sets `language` in the user scope and `restart` in the workspace scope
- **THEN** the `ConfigProvider` receives `language` without a workspace and `restart` with the absolute path of the workspace
- **AND** the SDK creates no configuration file

### Requirement: REQ-CFG-002 Validation Before Storage
IF a caller names a key that is not of the scope, gives an invalid value, or uses the workspace scope without a workspace, THEN the `lip` SDK SHALL fail with `ERR_PKG_INVALID_ARGUMENT`, or with `ERR_PKG_INVALID_GITHUB_PROXY` for a value of `github_proxy`, without calling the `ConfigProvider`.

#### Scenario: Invalid language
- **GIVEN** a host with a `ConfigProvider`
- **WHEN** the caller sets `language` to `fr`
- **THEN** the call fails with `ERR_PKG_INVALID_ARGUMENT` and the `ConfigProvider` receives no call

### Requirement: REQ-CFG-003 Invalid Stored Values
IF the `ConfigProvider` gives a value that is not valid for its key, THEN the `lip` SDK SHALL treat the key as not set and report a warning that names the key.

#### Scenario: Invalid stored value and unknown key
- **GIVEN** a `ConfigProvider` that stores `run_hooks` as `maybe` and a key `other`
- **WHEN** the caller lists the user scope
- **THEN** `run_hooks` has its default `true`, one warning is reported, and `other` is not listed

### Requirement: REQ-CFG-004 Host Without a Configuration
WHERE the host has no `ConfigProvider`, the `lip` SDK SHALL read every key as not set and fail with `ERR_PKG_OPERATION_FAILED` when a caller sets or deletes a key.

#### Scenario: No provider
- **GIVEN** a host without a `ConfigProvider`
- **WHEN** the caller lists the user scope and then sets `language` to `en`
- **THEN** the list has the defaults and the change fails with `ERR_PKG_OPERATION_FAILED`

### Requirement: REQ-CFG-005 GitHub Proxy of an Operation
WHEN an engine plans or carries out an installation, an update, an uninstallation or a setup, the `lip` SDK SHALL send GitHub requests as `EngineOptions.githubProxy` says when it is present, otherwise as the `github_proxy` of the user configuration at the start of the operation says, and directly when the host has no `ConfigProvider`.

#### Scenario: The option wins
- **GIVEN** a stored `github_proxy` and an empty `EngineOptions.githubProxy`
- **WHEN** an installation requests a package of GitHub
- **THEN** the request goes to GitHub directly

#### Scenario: A change applies to the next operation
- **GIVEN** an open engine without `EngineOptions.githubProxy`
- **WHEN** the host changes the stored `github_proxy` between two operations
- **THEN** the second operation uses the new value

### Requirement: REQ-CFG-006 Hook Commands Turned Off
WHILE `run_hooks` of the user configuration is `false`, the `lip` SDK SHALL carry out installations, updates, uninstallations and setups as with `OperationOptions.ignoreScripts`.

#### Scenario: Hooks turned off
- **GIVEN** a stored `run_hooks` of `false` and a package with an installation hook
- **WHEN** the package is installed without `ignoreScripts`
- **THEN** the package is installed and no hook command runs

### Requirement: REQ-CFG-007 Failure of the Host Configuration
IF the `ConfigProvider` fails, THEN the `lip` SDK SHALL fail with the error of the host, leaving the workspace unchanged when an engine operation needed the configuration.

#### Scenario: Unreadable settings
- **GIVEN** a `ConfigProvider` whose reads fail with the code `ERR_HOST_CONFIG`
- **WHEN** a package is installed
- **THEN** the installation fails with `ERR_HOST_CONFIG` and the workspace is unchanged

### Requirement: REQ-CLI-001 Stream Separation and Exit Status
WHEN any `lip` command executes, the `lip` CLI SHALL write command results exclusively to `stdout`, write user-facing diagnostics and errors exclusively to `stderr`, and exit with `0` on success or a documented non-zero status code per `lip(1)` on failure.

#### Scenario: Usage error exits non-zero on stderr
- **GIVEN** an invocation of `lip` with an unknown option
- **WHEN** `lip` runs
- **THEN** `stdout` is empty, an error message is written to `stderr`, and the exit status is non-zero

## Invariants

### Invariant: INV-URI-001 Deep Link Format-Parse Idempotency
- **Category:** `idempotency`
- **Verification:** `contract`

The `lip` SDK SHALL guarantee that for every valid deep link tuple `(modulePath, variant, version, side)` within 2048 characters, `parse(format(x))` equals `x` identically across C#, Go, and Java.

### Invariant: INV-WKS-001 State File Atomic Persistence
- **Category:** `integrity`
- **Verification:** `contract`

The `lip` engine SHALL write `.lip/state.json` atomically via a `.tmp` sibling rename so no reader ever observes a partially written state file.

### Invariant: INV-SDK-001 Deterministic Conformance Across SDKs
- **Category:** `determinism`
- **Verification:** `contract`

The C#, Go, and Java SDKs SHALL produce identical outputs for every language-agnostic fixture in `tests/sdk/conformance/` covering behaviors they implement.
