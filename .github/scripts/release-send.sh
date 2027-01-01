#!/usr/bin/env bash
# Runs release.yml for LINE and STAGE on BRANCH, which it first cuts from this commit when CUT is true.
set -euo pipefail

if [ "$CUT" = true ]; then
  code=0
  # A failed attempt may have cut it.
  git ls-remote --exit-code --heads origin "refs/heads/$BRANCH" > /dev/null || code=$?
  if [ "$code" -eq 2 ]; then
    gh api "repos/$GITHUB_REPOSITORY/git/refs" -f ref="refs/heads/$BRANCH" -f sha="$GITHUB_SHA" > /dev/null
    echo "Cut $BRANCH from main at $GITHUB_SHA."
  elif [ "$code" -ne 0 ]; then
    echo "::error::Could not tell whether there is a $BRANCH."
    exit 1
  fi
fi
gh workflow run release.yml --repo "$GITHUB_REPOSITORY" --ref "$BRANCH" -f version="$LINE" -f stage="$STAGE"
