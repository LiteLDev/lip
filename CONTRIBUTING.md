# Contributing to lip

Issues and pull requests are welcome. [Open an issue](https://github.com/LiteLDev/lip/issues/new/choose) for a bug
or an idea before a large change, so that we can agree on it first. `lip` follows the
[Contributor Covenant](https://www.contributor-covenant.org/version/2/1/code_of_conduct/) Code of Conduct.

## The protocol

`protocol/` describes what `lip` does as seen from outside: its commands, its files, what it reads and writes on the
disk and on the network. It is the single source of truth. A change of behavior changes `protocol/` first, and the
code and the documentation follow it; where they disagree with it, they are wrong.

## Building and testing

`lip` is a .NET 10 program (`src/`), with its tests in `tests/`. From the root of the repository:

```
dotnet build                                    # build
dotnet test                                     # every test
dotnet format --verify-no-changes               # the code style, as CI checks it
dotnet build -warnaserror -p:EnforceCodeStyleInBuild=true
dotnet publish src/Lip.Cli -o bin -r win-x64 --self-contained -p:DebugType=embedded   # a release build
```

`.github/workflows/ci.yml` runs the same, on every system `lip` is released for, for every pull request, every
merge group and every push to a `release/**` branch. Its job `ci-ok` succeeds only when the build, the lint and the
tests all succeeded, and is the check that pull requests and the merge queue require.

`.github/workflows/e2e.yml` runs on every push to `main` or a `release/**` branch, and cancels the run of the same
branch that has not finished. It tests the `lip` it built end to end: it installs it as a user does (with `install.sh`
on Linux and macOS, in new `ubuntu:latest` and `debian:stable-slim` containers on Linux, and with the Windows Installer
package on Windows), as a user without administrator rights where it can, and runs a real server with it. It also
installs the latest release with `install.sh` on Linux and macOS.

Pull requests land through the merge queue, whose merge method is squash, so each one becomes a single commit on
`main`. `gh pr merge` adds a pull request to the queue instead of merging it at once; the queue, not a flag, picks
the merge method. The title of a pull request follows [Conventional Commits](https://www.conventionalcommits.org/):
the release notes, in the [Keep a Changelog](https://keepachangelog.com/) format, list it under Added (`feat`),
Fixed (`fix`), Changed (`perf`, `refactor`, `revert`, and a breaking change, `type!`) or Removed (a breaking change
that removes something), and leave out `docs`, `ci`, `test`, `chore`, `style` and `build`.

## The documentation

The documentation at [levimc.org/lip](https://levimc.org/lip/) is written in
[LiteLDev/liteldev.github.io](https://github.com/LiteLDev/liteldev.github.io) (`content/lip/`), with the documentation
of the other LeviMC projects; that repository says how to build it and how to write a page. It describes the newest
release of `lip`, not `main`: a change reaches it after a release has the change, together with the pictures made
from that release. The pictures of the interface are still made here, by the tests, and committed there (`content/lip/public/screenshots/`): see
[tests/Lip.Cli.Tests/Tui/Screenshots/README.md](tests/Lip.Cli.Tests/Tui/Screenshots/README.md).

`install.sh`, the script that installs `lip` on Linux and macOS ([install.sh(1)](protocol/install.sh.md)), is
written here and served from the website as `https://levimc.org/lip/install.sh`. When you change it, copy it to
`content/lip/public/install.sh` there too, so that the website serves the same script.

The tutorials that use `lip` (your first server, a server from the command line, publishing a package) are at
[levimc.org/tutorials](https://levimc.org/tutorials/), written in
[LiteLDev/liteldev.github.io](https://github.com/LiteLDev/liteldev.github.io).
