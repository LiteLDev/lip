#!/usr/bin/env bash
set -euo pipefail

# conformance-known-failures.txt may only shrink: a pull request must not list a case that its
# base branch does not list.
file=conformance-known-failures.txt
git fetch --no-tags --depth=1 origin "refs/heads/$BASE_REF"
if ! git cat-file -e "FETCH_HEAD:sdk/java/$file" 2>/dev/null; then
  echo "::notice::$BASE_REF has no sdk/java/$file, so there is nothing to compare with."
  exit 0
fi

# The case ids: every line that is neither blank nor a comment, without its " # " reason.
ids() {
  grep -v -e '^[[:space:]]*#' -e '^[[:space:]]*$' \
    | sed -e 's/ # .*//' -e 's/[[:space:]]*$//' \
    | LC_ALL=C sort -u
}

added=$(LC_ALL=C comm -13 <(git show "FETCH_HEAD:sdk/java/$file" | ids) <(ids < "$file"))
if [ -n "$added" ]; then
  echo "::error file=sdk/java/$file::This pull request adds known failures; fix the cases instead:"
  echo "$added"
  exit 1
fi
