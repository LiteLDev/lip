#!/usr/bin/env python3
"""Fail if CURSEFORGE_API_KEY is present in any .nupkg entry (ASCII or UTF-16-LE)."""

import os
import sys
import zipfile


def main() -> None:
    key = os.environ.get("CURSEFORGE_API_KEY", "")
    if not key:
        return
    needles = (key.encode(), key.encode("utf-16-le"))
    for name in sys.argv[1:]:
        with zipfile.ZipFile(name) as package:
            for entry in package.namelist():
                data = package.read(entry)
                if any(needle in data for needle in needles):
                    sys.exit(f"::error::{name} has the CurseForge API key in {entry}.")


if __name__ == "__main__":
    main()
