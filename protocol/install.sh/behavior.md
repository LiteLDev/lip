# Behavioral Specification — `install.sh`

## Purpose

`install.sh` downloads and installs the `lip` binary for Linux and macOS without requiring administrator privileges, optionally registers the `levimc://` desktop handler on Linux, and offers to add the installation directory to the user's `PATH`.

## Out of Scope

- `OOS-001`: `install.sh` SHALL NOT require `root` or `sudo` privileges to install `lip`.
- `OOS-002`: `install.sh` SHALL NOT modify shell startup files without explicit user consent or when `LIP_NO_MODIFY_PATH` is set.
- `OOS-003`: `install.sh` SHALL NOT leave its temporary download directory behind after exiting.

## Requirements

### Requirement: REQ-INST-001 Platform Detection and Binary Installation
WHEN executed on a supported Linux (`x86_64`) or macOS (`arm64`, `x86_64`) host, `install.sh` SHALL download the matching `lip` release archive into a temporary directory, atomically install the executable to `${LIP_INSTALL_DIR:-${HOME}/.local/bin}/lip`, and verify it by running `<install>/lip -v`.

#### Scenario: Successful installation on supported platform
- **GIVEN** a supported Linux or macOS host with `curl` available
- **WHEN** `install.sh` runs
- **THEN** `<install>/lip` is installed with executable permissions, passes `<install>/lip -v`, and exits with status `0`

#### Scenario: Unsupported platform fails cleanly
- **GIVEN** an unsupported operating system or CPU architecture
- **WHEN** `install.sh` runs
- **THEN** `install.sh` writes an error message to `stderr`, installs nothing, and exits with status `1`

### Requirement: REQ-INST-002 Temporary Directory Cleanup
WHEN `install.sh` exits for any reason, `install.sh` SHALL delete the temporary directory created for archive download and extraction.

#### Scenario: Cleanup after download failure
- **GIVEN** a failed archive download
- **WHEN** `install.sh` aborts with exit status `1`
- **THEN** the temporary directory created via `mktemp -d` no longer exists

### Requirement: REQ-INST-003 Non-Interactive PATH Preservation
WHILE `LIP_NO_MODIFY_PATH` is set to a non-empty value, `install.sh` SHALL NOT prompt the user or modify any shell startup file.

#### Scenario: LIP_NO_MODIFY_PATH suppresses rc edits
- **GIVEN** `LIP_NO_MODIFY_PATH=1` and an installation directory not on `PATH`
- **WHEN** `install.sh` completes installation
- **THEN** no shell rc file is created or modified

## Invariants

### Invariant: INV-INST-001 Atomic Executable Replacement
- **Category:** `integrity`
- **Verification:** `contract`

The `install.sh` script SHALL install the `lip` binary by writing to a temporary `.tmp` file in `<install>` and renaming it onto `<install>/lip` so an interrupted install never leaves a truncated executable.
