# Contributing to lip

Issues and pull requests are welcome. [Open an issue](https://github.com/LiteLDev/lip/issues/new/choose) for a bug
or an idea before a large change, so that we can agree on it first. `lip` follows the
[Contributor Covenant](https://www.contributor-covenant.org/version/2/1/code_of_conduct/) Code of Conduct.

## The repository

| Directory | What it holds | License |
|---|---|---|
| `protocol/` | The lip protocol | LGPL-3.0-only |
| `tests/sdk/conformance/` | Fixtures of the protocol, shared by every implementation | LGPL-3.0-only |
| `sdk/csharp/` | The C# SDK, the NuGet package `Lip.Sdk` | LGPL-3.0-only |
| `sdk/go/` | The Go SDK, the module `github.com/LiteLDev/lip/sdk/go` | LGPL-3.0-only |
| `sdk/java/` | The Java SDK, `com.github.LiteLDev:lip` on JitPack | LGPL-3.0-only |
| `sdk/csharp/tests/` | The tests of the C# SDK | GPL-3.0-only |
| `cli/` | `lip`, the command-line program, built on the C# SDK, with its tests, its installer and `install.sh` | GPL-3.0-only |

See [License](README.md#license) in the README.

## The protocol

`protocol/` describes what `lip` and the SDKs do as seen from outside: the commands of `lip`, its files, what it reads
and writes on the disk and on the network. It is the single source of truth. A change of behavior changes `protocol/`
first, and the code and the documentation follow it; where they disagree with it, they are wrong.

`tests/sdk/conformance/` holds cases of the protocol that the CLI and all three SDKs must pass
([tests/sdk/conformance/README.md](tests/sdk/conformance/README.md)).

The pages of `protocol/` are manual pages in [scdoc(5)](https://git.sr.ht/~sircmpwn/scdoc) (`protocol/<name>.<section>.scd`;
`scdoc < protocol/lip.1.scd > lip.1` builds one), `protocol/behavior.md` defines EARS requirements and invariants, and
`protocol/effects.yaml` lists every file, network endpoint, environment variable and program that `lip` and the SDKs may
touch ([lip-protocol(7)](protocol/lip-protocol.7.scd)). Work in this repository follows
[Protocol Coding](https://github.com/humanfia/protocol-coding) (`.agents/skills/protocol-coding/SKILL.md`).

## The SDKs

The three SDKs have one set of capabilities: what one of them can do, the other two can do too, so that `lip` or a
launcher could be built on any of them. [lip-sdk(3)](protocol/lip-sdk.3.scd) defines their API in neutral terms (its
modules, operations, data types, error codes, progress stages and host interfaces), `protocol/sdk/<language>/` declares
the spelling of each item in each language, and `sdk/*/README.md` introduces it; the three READMEs share one table of
capabilities. Each SDK follows the conventions of its language, but names, data structures, paths and effects are the
same in all three.

- **A change to a capability lands in all three SDKs**, in the same pull request: in `lip-sdk(3)`, in the three
  `protocol/sdk/<language>/` declarations, in the three SDKs, in the fixtures of `tests/sdk/conformance/` it concerns, and in the
  table of capabilities of the three READMEs. A capability that only some SDKs have is a bug.
- **No SDK declares a public item that `lip-sdk(3)` lacks**, except the forms its language requires (disposing or
  closing, `ToString`, equality).
- **The SDKs have no code that depends on the platform.** Installing the game, running programs, the system proxy, time
  zone and directories belong to the hosts (`lip` and the launchers), which give the SDK the host interfaces of
  `lip-sdk(3)`: `GameProvider`, `CommandRunner`, `Reporter`, `Confirmer` and `Environment`, the same in the three
  SDKs. `lip` implements them in `cli/`, and prepares the system itself before it calls the SDK; a host-only need
  goes into the host, not into an extra interface of one SDK.

To run the tests of all three SDKs, and of `lip`, from the root of the repository:

```
dotnet test                                     # lip and the C# SDK
(cd sdk/go && go vet ./... && go test ./...)    # the Go SDK
(cd sdk/java && ./gradlew check)                # the Java SDK
```

[Building and testing](#building-and-testing) says what each one needs.

## Building and testing

### `lip` and the C# SDK

`lip` (`cli/`) and the C# SDK (`sdk/csharp/`) are .NET 10, with their tests in `cli/tests/` and
`sdk/csharp/tests/`. `Directory.Build.props` holds the settings that every project shares, and
`Directory.Packages.props` the version of each package they use. From the root of the repository:

```
dotnet build                                    # build
dotnet test                                     # every test
dotnet format --verify-no-changes               # the code style, as CI checks it
dotnet build -warnaserror -p:EnforceCodeStyleInBuild=true
dotnet pack sdk/csharp/Lip.Sdk -o nupkg        # the NuGet package Lip.Sdk
dotnet publish cli/Lip.Cli -o bin -r win-x64 --self-contained -p:DebugType=embedded   # a release build of lip
```

### The Go SDK

The Go SDK (`sdk/go/`) needs the Go version that its `go.mod` names. Its tests read the fixtures in `tests/sdk/conformance/`,
so they run in a checkout of the whole repository:

```
cd sdk/go
go vet ./...
go test ./...
```

To try a change of it in LeviLauncher before a release, use a `go.work` there that is not committed
(`go work init . ../lip/sdk/go`), not a `replace` in its `go.mod`.

### The Java SDK

The Java SDK (`sdk/java/`) needs JDK 21. Its tests read the fixtures in `tests/sdk/conformance/` too:

```
cd sdk/java
./gradlew check                                 # build, tests and checks
./gradlew publishToMavenLocal -Pgroup=com.github.LiteLDev -PlipArtifactId=lip -PlipVersion=0.0.0-SNAPSHOT   # as JitPack builds it
```

The second puts it in `~/.m2/repository/com/github/LiteLDev/lip/`, where a Gradle build that has
`mavenLocal()` finds it.

### Pre-commit

[`.pre-commit-config.yaml`](.pre-commit-config.yaml) runs local checks on staged files before committing (compatible
with both [pre-commit](https://pre-commit.com/) and [prek](https://github.com/j178/prek)):

```
pre-commit install                              # or: prek install
pre-commit run --all-files                      # run every hook manually
```

Each hook runs only when matching files are staged: `scdoc` for manual pages and `python3 tests/check_protocol.py` for protocol and test changes,
`shellcheck` for `.sh` scripts, `dotnet format --verify-no-changes` and `dotnet build -warnaserror -p:EnforceCodeStyleInBuild=true`
for C#, and `gofmt` / `go vet` for `sdk/go/`.

Put the `REQ-*` and `INV-*` IDs next to the black-box tests that verify them. Stage new tests before running
`python3 tests/check_protocol.py`: it passes tracked test sources to the validator in `.agents/skills/protocol-coding/`
with `--strict-warnings` and `--tests`, separately for `protocol/` and `protocol/install.sh/`. Each unit must have
100% traceability and no unknown IDs. On Linux, `python3 tests/install.sh/test_install.py` runs the installer
against local archives and a simulated terminal without contacting GitHub.

### CI

Pull requests to `main` and `release/*` are checked by `.github/workflows/pr-check.yml`, which calls the
shared internal workflow `.github/workflows/_check.yml` (`mode: pr`) with path-filtered, offline checks on
Linux and Windows and exposes a single `Merge Ready` status check for the repository ruleset:

- `protocol` compiles the manual pages with `scdoc`, checks both units and their test traceability, and runs the offline installer tests.
- `cli / lint` and `cli / test` lint (`dotnet format`, `shellcheck`, analyzer build) on Linux and run offline `cli/` tests on Linux and Windows.
- `sdk-csharp / lint` and `sdk-csharp / test` lint (`Lip.Sdk`, `Lip.Sdk.Tests`, `Lip.Sdk.RegressionTests`) on Linux and run offline `Lip.Sdk.Tests` on Linux and Windows.
- `sdk-go / lint` and `sdk-go / test` check `gofmt` and `go vet` (Linux and Windows targets) on Linux, and run `go test` (`-race` on Linux) on Linux and Windows.
- `sdk-java / lint` and `sdk-java / test` check compilation, Android API 28 compatibility (`animalsnifferMain`, `checkAndroidApi28Compat`), and `conformance-known-failures.txt` monotonicity on Linux, and run Gradle tests on Linux and Windows.

`sdk/java/conformance-known-failures.txt` may only shrink ([sdk/java/README.md](sdk/java/README.md)): on a pull
request, `sdk-java / lint` fails when the file lists a case that the file on the base branch does not. Fix the
case instead of listing it.

`.github/workflows/full-check.yml` calls `.github/workflows/_check.yml` (`mode: full`) and runs nightly on
`main`, on every push to a `release/*` branch (cancelling an earlier unfinished run on the same branch), and
as the pre-release gate of `release.yml`. It covers Linux, macOS and Windows, including the full 6-runner test
matrix, lint checks, the live-network `Lip.Sdk.RegressionTests`, trimmed self-contained builds for all 5
release targets, end-to-end tests of `lip` (installing it with `install.sh` in fresh `ubuntu:latest` and
`debian:stable-slim` containers on Linux and as a standard user on macOS, or with the Windows Installer package
as a standard user on Windows, and running a real LeviLamina server), the Windows MSI install/upgrade/downgrade/uninstall
lifecycle test (`cli / msi`), `install.sh` against the latest release, and packaging checks for the C#
(`dotnet pack`) and Java (`./gradlew publishToMavenLocal`) SDKs.

Pull requests are squash-merged directly into `main` or `release/*` (e.g. `gh pr merge --squash`), so each one becomes
a single commit. The title of a pull request follows [Conventional Commits](https://www.conventionalcommits.org/):
the release notes, in the [Keep a Changelog](https://keepachangelog.com/) format, list it under Added (`feat`),
Fixed (`fix`), Changed (`perf`, `refactor`, `revert`, and a breaking change, `type!`) or Removed (a breaking change
that removes something), and leave out `docs`, `ci`, `test`, `chore`, `style` and `build`.

## Releasing

`lip` and the three SDKs share one version, `X.Y.Z` (with a suffix such as `-beta.1` for a prerelease), and are
released together by manually triggering `.github/workflows/release.yml` (`workflow_dispatch`) on a `release/*` branch
with `version` set to `X.Y.Z` (without a leading `v`). Do not push `v*` or `sdk/go/v*` tags manually: `release.yml`
validates the branch, SemVer version, unused tags, and Go module path, runs `.github/workflows/full-check.yml` against
the exact commit being released, and only pushes the tags and publishes if every check passes:

| What | Released as |
|---|---|
| `lip` | The archives and Windows Installer packages of the GitHub release `vX.Y.Z` |
| The C# SDK | The NuGet package `Lip.Sdk`, version `X.Y.Z`, on nuget.org (by trusted publishing; no secret) |
| The Go SDK | `github.com/LiteLDev/lip/sdk/go`, version `vX.Y.Z`, by the tag `sdk/go/vX.Y.Z` that it pushes |
| The Java SDK | `com.github.LiteLDev:lip:vX.Y.Z`, which JitPack builds from the tag with `jitpack.yml` |

Only the build of `lip` gets the CurseForge API key (the secret `CURSEFORGE_API_KEY`, passed as
`-p:CurseForgeApiKey`); the NuGet package is packed without it, and the workflow fails if it finds the key in it.

Go requires the major version at the end of the path of a module from v2 on. Before the first `v2.0.0` (or a
prerelease of it), change the module line of `sdk/go/go.mod` to `github.com/LiteLDev/lip/sdk/go/v2`, and every import
of the module within it; `release.yml` refuses to tag `sdk/go/v2.x.y` until then. The launchers then import the `/v2`
path.

The launchers take a new release by raising the version of the SDK they depend on: LeviLauncher the Go module in its
`go.mod`, and LeviLauncher for Android the JitPack dependency in its `app/build.gradle`.

## The documentation

The documentation at [levimc.org/lip](https://levimc.org/lip/) is written in
[LiteLDev/liteldev.github.io](https://github.com/LiteLDev/liteldev.github.io) (`content/lip/`), with the documentation
of the other LeviMC projects; that repository says how to build it and how to write a page. It describes the newest
release of `lip`, not `main`: a change reaches it after a release has the change, together with the pictures made
from that release. The pictures of the interface are still made here, by the tests, and committed there (`content/lip/public/screenshots/`): see
[cli/tests/Lip.Cli.Tests/Tui/Screenshots/README.md](cli/tests/Lip.Cli.Tests/Tui/Screenshots/README.md).

`install.sh`, the script that installs `lip` on Linux and macOS ([install.sh(1)](protocol/install.sh/install.sh.1.scd)), is
written here, in `cli/install.sh`, and served from the website as `https://levimc.org/lip/install.sh`. When you change it, copy it to
`content/lip/public/install.sh` there too, so that the website serves the same script.

The tutorials that use `lip` (your first server, a server from the command line, publishing a package) are at
[levimc.org/tutorials](https://levimc.org/tutorials/), written in
[LiteLDev/liteldev.github.io](https://github.com/LiteLDev/liteldev.github.io).
