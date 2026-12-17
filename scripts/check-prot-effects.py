#!/usr/bin/env python3
"""Validate that every prot/*effects.yaml declares all six surfaces of the effect manifest."""

import glob
import sys
import yaml

SHAPE = {
    "filesystem": ["read", "write", "create", "delete", "tmpdir"],
    "network": ["outbound", "listen"],
    "env": ["read", "write"],
    "subprocess": ["exec", "ipc"],
    "system": ["clock", "random", "hardware"],
    "observability": ["stdout", "stderr", "endpoints"],
}

REQUIRED_PATHS = ("prot/effects.yaml", "prot/install.sh.effects.yaml")


def main() -> int:
    paths = sorted(glob.glob("prot/*effects.yaml"))
    for req in REQUIRED_PATHS:
        if req not in paths:
            print(f"Missing required effect manifest: {req} (found: {paths})", file=sys.stderr)
            return 1

    for path in paths:
        with open(path, encoding="utf-8") as fh:
            data = yaml.safe_load(fh)
        if not isinstance(data, dict):
            print(f"{path}: expected YAML mapping", file=sys.stderr)
            return 1
        if data.get("version") != 1 or not data.get("unit"):
            print(f"{path}: version must be 1 and unit must be non-empty", file=sys.stderr)
            return 1
        for surface, keys in SHAPE.items():
            section = data.get(surface)
            if not isinstance(section, dict):
                print(f"{path}: surface '{surface}' missing", file=sys.stderr)
                return 1
            for key in keys:
                if key not in section:
                    print(f"{path}: {surface}.{key} missing", file=sys.stderr)
                    return 1

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
