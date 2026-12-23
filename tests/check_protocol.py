"""Run from the repo root. Only tracked test sources can provide trace tags."""

import subprocess
import sys


def validate(unit, *patterns):
    files = subprocess.check_output(["git", "ls-files", "-z", "--", *patterns])
    tests = files.decode("utf-8").split("\0")[:-1]
    if not tests:
        sys.exit(f"No test sources found for {unit}")
    command = [sys.executable, ".agents/skills/protocol-coding/scripts/protocol_validate.py",
               unit, "--strict-warnings"]
    for test in tests:
        command.extend(["--tests", test])
    result = subprocess.run(command)
    if result.returncode:
        sys.exit(result.returncode)


if __name__ == "__main__":
    # Each unit has its own ID namespace. Mixing them would create orphan tags.
    validate("protocol", "cli/tests/*.cs", "sdk/csharp/tests/*.cs",
             "sdk/go/*_test.go", "sdk/java/src/test/*.java")
    validate("protocol/install.sh", "tests/install.sh/test_*.py")
