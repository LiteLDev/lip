#!/usr/bin/env bash
set -euo pipefail

major=${VERSION%%.*}
module=$(sed -n 's/^module[[:space:]]*//p' sdk/go/go.mod)
if [ "$major" -ge 2 ] && [ "$module" != "github.com/LiteLDev/lip/sdk/go/v$major" ]; then
  echo "::error::sdk/go/go.mod declares the module $module; v$VERSION needs github.com/LiteLDev/lip/sdk/go/v$major."
  exit 1
fi
if git ls-remote --exit-code --tags origin "refs/tags/$TAG" > /dev/null 2>&1; then
  echo "::notice::The tag $TAG exists already."
  exit 0
fi
git tag "$TAG" "$GITHUB_SHA"
git push origin "refs/tags/$TAG"
