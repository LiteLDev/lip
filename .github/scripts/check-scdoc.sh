#!/usr/bin/env bash
set -euo pipefail

while IFS= read -r -d '' f; do
  scdoc < "$f" > /dev/null || {
    echo "::error file=$f::scdoc failed"
    exit 1
  }
done < <(find protocol -name '*.scd' -print0)
