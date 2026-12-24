#!/usr/bin/env bash
set -euo pipefail

if [ "$REF_TYPE" != "branch" ] || [[ "$REF" != refs/heads/release/* ]]; then
  echo "::error::release.yml may only be triggered from a release/* branch (got $REF_TYPE: $REF)."
  exit 1
fi

semver='^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$'
if [[ ! "$VERSION" =~ $semver ]]; then
  echo "::error::Invalid version '$VERSION'. Expected SemVer without leading v (e.g. 0.51.0 or 0.51.0-beta.1)."
  exit 1
fi

tag="v$VERSION"
go_tag="sdk/go/v$VERSION"

if git ls-remote --exit-code --tags origin "refs/tags/$tag" > /dev/null 2>&1; then
  echo "::error::Tag $tag already exists on origin."
  exit 1
fi
if git ls-remote --exit-code --tags origin "refs/tags/$go_tag" > /dev/null 2>&1; then
  echo "::error::Tag $go_tag already exists on origin."
  exit 1
fi

major=${VERSION%%.*}
module=$(sed -n 's/^module[[:space:]]*//p' sdk/go/go.mod)
if [ "$major" -ge 2 ] && [ "$module" != "github.com/LiteLDev/lip/sdk/go/v$major" ]; then
  echo "::error::sdk/go/go.mod declares the module $module; $tag needs github.com/LiteLDev/lip/sdk/go/v$major."
  exit 1
fi

{
  echo "version=$VERSION"
  echo "tag=$tag"
  echo "go_tag=$go_tag"
} >> "$GITHUB_OUTPUT"
