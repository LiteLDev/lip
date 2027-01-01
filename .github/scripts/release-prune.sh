#!/usr/bin/env bash
# Deletes the release/X.Y branches of the lines before that of VERSION, and leaves any other branch.
set -euo pipefail

IFS=. read -r major minor _ <<< "$VERSION"

heads=$(git ls-remote --heads origin 'refs/heads/release/*')
while read -r sha ref; do
  [[ "$ref" =~ ^refs/heads/release/(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$ ]] || continue
  line="${BASH_REMATCH[1]}.${BASH_REMATCH[2]}"
  ((BASH_REMATCH[1] < major || (BASH_REMATCH[1] == major && BASH_REMATCH[2] < minor))) || continue
  # Only at the commit that is reported, which is how to get the branch back.
  git push --force-with-lease="$ref:$sha" origin ":$ref"
  say="Deleted release/$line, which was at $sha. To get it back: \`git push origin $sha:$ref\`"
  echo "$say"
  echo "- $say" >> "${GITHUB_STEP_SUMMARY:-/dev/null}"
done <<< "$heads"
