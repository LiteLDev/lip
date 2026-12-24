#!/usr/bin/env bash
set -euo pipefail

unformatted=$(gofmt -l .)
if [ -n "$unformatted" ]; then
  echo "::error::Unformatted Go files (run gofmt -w sdk/go):"
  echo "$unformatted"
  exit 1
fi
