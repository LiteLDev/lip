#!/usr/bin/env python3
"""Compute path-filtered job outputs for pr-check.yml."""

import os
import subprocess

ALL_KEYS = ("protocol", "cli", "sdk_csharp", "sdk_go", "sdk_java")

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
        return {k: True for k in ALL_KEYS}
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


def main() -> None:
    mode = os.environ.get("MODE", "pr")
    event_name = os.environ.get("EVENT_NAME", "")
    if mode == "full" or event_name != "pull_request":
        print(f"Mode '{mode}', event '{event_name}': enabling all checks.")
        results = {k: True for k in ALL_KEYS}
    else:
        changed = git_changed_files()
        print(f"Changed files ({len(changed)}):")
        for path in changed:
            print(f"  {path}")
        results = compute_outputs(changed)

    with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as fh:
        for key in ALL_KEYS:
            val = "true" if results[key] else "false"
            fh.write(f"{key}={val}\n")
            print(f"output {key}={val}")


if __name__ == "__main__":
    main()
