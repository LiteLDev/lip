#!/usr/bin/env python3
"""Verify required PR Check results and write a summary table."""

import os
import sys


def main() -> None:
    checks = [
        ("Check", os.environ["RESULT_CHECK"], {"success", "skipped"}),
    ]

    lines = [
        "| Check | Result | Status |",
        "| :--- | :--- | :--- |",
    ]
    failed = []
    for name, result, allowed in checks:
        ok = result in allowed
        status = "PASS" if ok else "FAIL"
        lines.append(f"| `{name}` | `{result}` | {status} |")
        if not ok:
            failed.append((name, result))

    table = "\n".join(lines) + "\n"
    print(table)

    summary_path = os.environ.get("GITHUB_STEP_SUMMARY")
    if summary_path:
        with open(summary_path, "a", encoding="utf-8") as fh:
            fh.write("### PR Check Summary\n\n")
            fh.write(table)

    if failed:
        details = ", ".join(f"{name}={result}" for name, result in failed)
        print(f"::error::Merge Ready failed: {details}", file=sys.stderr)
        sys.exit(1)


if __name__ == "__main__":
    main()
