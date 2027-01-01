#!/usr/bin/env python3
"""Plan the jobs of _check.yml: what each runs, on which runner.

MODE=full gives each machine every check that is for it, so that a run waits for as few runners as
it can: hosted macOS ones are scarce. MODE=pr gives each check a job of its own, and only those that
the change touches. With REUSE, a commit that passed MODE=full lately is not checked again: a
release then only builds and installs its files, and a nightly run does nothing.
"""

import json
import os
import subprocess
from datetime import datetime, timedelta, timezone

# A machine runs its checks in the order of the steps of _check.yml, not in the order here.
MACHINES = (
    ("Linux x64 / Checks", "ubuntu-latest", (
        "protocol",
        "cli-lint", "csharp-lint", "go-lint", "java-lint",
        "cli-test", "csharp-test", "go-test", "java-test",
        "csharp-pack", "java-pack",
    )),
    # lip is not built for Linux on arm64: no Wine there runs a LeviLamina server.
    ("Linux x64 / Build", "ubuntu-latest", ("install", "build", "smoke", "e2e")),
    ("macOS arm64", "macos-15", (
        "cli-test", "csharp-test", "go-test", "install", "build", "smoke", "e2e",
    )),
    ("macOS x64", "macos-15-intel", ("cli-test", "csharp-test", "build", "smoke", "e2e")),
    # Most regression tests run on Windows x64 only.
    ("Windows x64 / Checks", "windows-latest", (
        "cli-test", "csharp-test", "go-test", "java-test", "csharp-regression",
    )),
    ("Windows x64 / Build", "windows-latest", ("build", "smoke", "msi", "e2e")),
    ("Windows arm64", "windows-11-arm", ("cli-test", "csharp-test", "build", "smoke", "e2e")),
)

RUNTIMES = {
    "ubuntu-latest": "linux-x64",
    "macos-15": "osx-arm64",
    "macos-15-intel": "osx-x64",
    "windows-11-arm": "win-arm64",
    "windows-latest": "win-x64",
}

# The job that passes once every check of MACHINES has: its success is what REUSE looks for.
PASSED = "Full Check Passed"
REUSED = "Full Check Reused"
REUSE_FOR = timedelta(days=7)
# The only runs whose PASSED counts, by workflow, with the name that the job has there.
SOURCES = {
    ".github/workflows/full-check.yml": f"Check / {PASSED}",
    ".github/workflows/release.yml": f"Full Check / Check / {PASSED}",
}
SOURCE_EVENTS = ("schedule", "workflow_dispatch")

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
    "build", "smoke", "msi", "e2e", "verify",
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


def verify_jobs() -> list[dict[str, object]]:
    return [
        job(name, runs_on, ("build", "verify"))
        for name, runs_on, checks in MACHINES
        if "build" in checks
    ]


def api(path: str, key: str) -> list[dict]:
    out = subprocess.check_output(
        ["gh", "api", "--paginate", path, "--jq", f".{key}[] | @json"], text=True
    )
    return [json.loads(line) for line in out.splitlines() if line]


def parse_time(value: str) -> datetime:
    return datetime.fromisoformat(value.replace("Z", "+00:00"))


def passed_lately(repository: str, sha: str, now: datetime) -> str:
    """The address of the job that says that sha passed every check lately, or nothing."""
    results = []
    for run in api(f"repos/{repository}/actions/runs?head_sha={sha}&per_page=100", "workflow_runs"):
        name = SOURCES.get(run.get("path", ""))
        if (
            name is None
            or run.get("event") not in SOURCE_EVENTS
            or run.get("head_sha") != sha
            or (run.get("head_repository") or {}).get("full_name") != repository
            or now - parse_time(run["updated_at"]) > REUSE_FOR
        ):
            continue
        jobs = api(f"repos/{repository}/actions/runs/{run['id']}/jobs?filter=all&per_page=100", "jobs")
        done = sorted(
            (j for j in jobs if j["name"] == name and j.get("completed_at")
             and j.get("conclusion") not in (None, "skipped")),
            key=lambda j: j["run_attempt"],
        )
        if not done:
            continue
        last = done[-1]
        # A later attempt of a run carries over the jobs that passed: count from the first.
        at = min(
            parse_time(j["completed_at"]) for j in done if j["conclusion"] == last["conclusion"]
        )
        results.append((at, last["conclusion"], last["html_url"]))
    if not results:
        return ""
    at, conclusion, url = max(results)
    return url if conclusion == "success" and now - at <= REUSE_FOR else ""


def find_passed() -> str:
    try:
        return passed_lately(
            os.environ["GITHUB_REPOSITORY"], os.environ["GITHUB_SHA"], datetime.now(timezone.utc)
        )
    except (subprocess.CalledProcessError, OSError, ValueError, KeyError) as error:
        print(f"::warning::Could not tell whether this commit passed before: {error}")
        return ""


def main() -> None:
    gate = "PR Merge Ready"
    if os.environ.get("MODE", "pr") == "full":
        passed = find_passed() if os.environ.get("REUSE") == "true" else ""
        if passed:
            gate = REUSED
            jobs = verify_jobs() if os.environ.get("RELEASE_VERSION") else []
            message = f"This commit passed every check lately, so they are not run again: {passed}"
            print(message)
            if os.environ.get("GITHUB_STEP_SUMMARY"):
                with open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as fh:
                    fh.write(message + "\n")
        else:
            gate = PASSED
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
        fh.write(f"gate={gate}\n")


if __name__ == "__main__":
    main()
