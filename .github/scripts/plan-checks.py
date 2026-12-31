#!/usr/bin/env python3
"""Plan the jobs of _check.yml: what each runs, on which runner.

MODE=full gives each machine every check that is for it, so that a run waits for as few runners as
it can: hosted macOS ones are scarce. MODE=pr gives each check a job of its own, and only those that
the change touches.
"""

import json
import os
import subprocess

# A machine runs its checks in the order of the steps of _check.yml, not in the order here.
MACHINES = (
    ("Linux x64 / Checks", "ubuntu-latest", (
        "protocol",
        "cli-lint", "csharp-lint", "go-lint", "java-lint",
        "cli-test", "csharp-test", "go-test", "java-test",
        "csharp-regression", "csharp-pack", "java-pack",
    )),
    # lip is not built for Linux on arm64: no Wine there runs a LeviLamina server.
    ("Linux x64 / Build", "ubuntu-latest", ("install", "build", "e2e")),
    ("Linux arm64", "ubuntu-24.04-arm", ("cli-test", "csharp-test")),
    ("macOS arm64", "macos-15", (
        "cli-test", "csharp-test", "go-test", "csharp-regression", "install", "build", "e2e",
    )),
    ("macOS x64", "macos-15-intel", ("cli-test", "csharp-test", "build", "e2e")),
    ("Windows x64 / Checks", "windows-latest", (
        "cli-test", "csharp-test", "go-test", "java-test", "csharp-regression",
    )),
    ("Windows x64 / Build", "windows-latest", ("build", "msi", "e2e")),
    ("Windows arm64", "windows-11-arm", ("cli-test", "csharp-test", "build", "e2e")),
)

RUNTIMES = {
    "ubuntu-latest": "linux-x64",
    "macos-15": "osx-arm64",
    "macos-15-intel": "osx-x64",
    "windows-11-arm": "win-arm64",
    "windows-latest": "win-x64",
}

LINUX = ("ubuntu-latest",)
LINUX_AND_WINDOWS = ("ubuntu-latest", "windows-latest")

# The checks of a pull request, by the key of RULES that selects them.
PR_CHECKS = {
    "protocol": (("Protocol", "protocol", LINUX),),
    "cli": (
        ("CLI / Lint", "cli-lint", LINUX),
        ("CLI / Test", "cli-test", LINUX_AND_WINDOWS),
    ),
    "sdk_csharp": (
        ("C# SDK / Lint", "csharp-lint", LINUX),
        ("C# SDK / Test", "csharp-test", LINUX_AND_WINDOWS),
    ),
    "sdk_go": (
        ("Go SDK / Lint", "go-lint", LINUX),
        ("Go SDK / Test", "go-test", LINUX_AND_WINDOWS),
    ),
    "sdk_java": (
        ("Java SDK / Lint", "java-lint", LINUX),
        ("Java SDK / Test", "java-test", LINUX_AND_WINDOWS),
    ),
}

DOTNET_CHECKS = {
    "cli-lint", "csharp-lint", "cli-test", "csharp-test", "csharp-regression", "csharp-pack",
    "build", "msi", "e2e",
}

RULES = {
    "protocol": (
        "protocol/**",
        ".agents/skills/protocol-coding/**",
        "tests/check_protocol.py",
        "tests/install.sh/**",
        "cli/install.sh",
        "cli/tests/**",
        "sdk/csharp/tests/**",
        "sdk/go/**",
        "sdk/java/src/test/**",
    ),
    "cli": (
        "cli/**",
        "sdk/csharp/**",
        "protocol/**",
        "tests/sdk/conformance/**",
        "Directory.Build.props",
        "Directory.Packages.props",
        "global.json",
        "lip.slnx",
        ".editorconfig",
    ),
    "sdk_csharp": (
        "sdk/csharp/**",
        "protocol/**",
        "tests/sdk/conformance/**",
        "Directory.Build.props",
        "Directory.Packages.props",
        "global.json",
        "lip.slnx",
        ".editorconfig",
    ),
    "sdk_go": (
        "sdk/go/**",
        "protocol/**",
        "tests/sdk/conformance/**",
    ),
    "sdk_java": (
        "sdk/java/**",
        "jitpack.yml",
        "protocol/**",
        "tests/sdk/conformance/**",
    ),
}

FULL_TRIGGER_RULES = (
    ".github/workflows/pr-check.yml",
    ".github/workflows/_check.yml",
    ".github/scripts/**",
)


def matches_rule(path: str, rule: str) -> bool:
    if rule.endswith("/**"):
        return path.startswith(rule[:-2])
    return path == rule


def compute_outputs(changed_files: list[str]) -> dict[str, bool]:
    if any(matches_rule(path, rule) for path in changed_files for rule in FULL_TRIGGER_RULES):
        return {key: True for key in RULES}
    return {
        key: any(
            matches_rule(path, rule)
            for path in changed_files
            for rule in rules
        )
        for key, rules in RULES.items()
    }


def git_changed_files() -> list[str]:
    # On pull_request, actions/checkout checks out refs/pull/<N>/merge, whose first
    # parent (HEAD^1) is the base commit merged with the pull request head.
    has_merge_parents = (
        subprocess.run(
            ["git", "rev-parse", "--verify", "--quiet", "HEAD^2"],
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
        ).returncode
        == 0
    )
    if has_merge_parents:
        diff_args = ["HEAD^1", "HEAD"]
    else:
        base_sha = os.environ.get("BASE_SHA", "").strip()
        base_ref = os.environ.get("BASE_REF", "").strip()
        target = base_sha or (f"origin/{base_ref}" if base_ref else "")
        if not target:
            raise RuntimeError("Neither HEAD^2 nor BASE_SHA/BASE_REF is available")
        if (
            subprocess.run(
                ["git", "cat-file", "-e", f"{target}^{{commit}}"],
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
            ).returncode
            != 0
        ):
            if base_ref:
                subprocess.check_call(
                    ["git", "fetch", "--no-tags", "origin", f"refs/heads/{base_ref}"]
                )
                target = "FETCH_HEAD"
            else:
                subprocess.check_call(
                    ["git", "fetch", "--no-tags", "origin", base_sha]
                )
                target = "FETCH_HEAD"
        diff_args = [f"{target}...HEAD"]

    raw = subprocess.check_output(
        [
            "git",
            "-c",
            "core.quotepath=false",
            "diff",
            "--no-renames",
            "--name-only",
            "-z",
            *diff_args,
        ]
    )
    return [
        entry.decode("utf-8", errors="surrogateescape")
        for entry in raw.split(b"\0")
        if entry
    ]


def job(name: str, runs_on: str, checks: tuple[str, ...]) -> dict[str, object]:
    return {
        "name": name,
        "runs-on": runs_on,
        "runtime": RUNTIMES.get(runs_on, ""),
        "checks": checks,
        "dotnet": not DOTNET_CHECKS.isdisjoint(checks),
        "go": any(check.startswith("go-") for check in checks),
        "java": any(check.startswith("java-") for check in checks),
    }


def pr_jobs(selected: dict[str, bool]) -> list[dict[str, object]]:
    return [
        job(f"{name} ({runs_on})" if len(runners) > 1 else name, runs_on, (check,))
        for key, checks in PR_CHECKS.items()
        if selected[key]
        for name, check, runners in checks
        for runs_on in runners
    ]


def main() -> None:
    if os.environ.get("MODE", "pr") == "full":
        jobs = [job(*machine) for machine in MACHINES]
    elif os.environ.get("EVENT_NAME", "") != "pull_request":
        jobs = pr_jobs({key: True for key in RULES})
    else:
        changed = git_changed_files()
        print(f"Changed files ({len(changed)}):")
        for path in changed:
            print(f"  {path}")
        jobs = pr_jobs(compute_outputs(changed))

    for entry in jobs:
        print(f"{entry['name']} [{entry['runs-on']}]: {', '.join(entry['checks'])}")
    with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as fh:
        fh.write(f"jobs={json.dumps(jobs)}\n")


if __name__ == "__main__":
    main()
