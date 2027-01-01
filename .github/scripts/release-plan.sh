#!/usr/bin/env bash
# Plans a release of the line LINE (X.Y) at STAGE (alpha, beta or release), in a clone with every tag.
#
# The version is the next that the line has no tag for: X.Y.0-alpha.N, X.Y.0-beta.N or X.Y.Z. An alpha
# goes from main, and the others from release/X.Y. On the branch that the release goes from, this writes
# `version`, `tag` and `go_tag` to $GITHUB_OUTPUT. On main, for a release from another, it writes that
# `branch`, and `cut`: whether release-send.sh is to cut it first.
set -euo pipefail

fail() {
  echo "::error::$1"
  exit 1
}

say() {
  echo "$1"
  echo "$1" >> "${GITHUB_STEP_SUMMARY:-/dev/null}"
}

[[ "$LINE" =~ ^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$ ]] \
  || fail "'$LINE' is no line. Expected X.Y, such as 0.51: the rest of the version follows."
major=${BASH_REMATCH[1]} minor=${BASH_REMATCH[2]}

# The Go tag counts too: either way the number is taken.
taken=$(git tag --list 'v*' 'sdk/go/v*' | sed -E 's|^(sdk/go/)?v||')

# The greatest N of the versions "$1N", or nothing.
last() {
  sed -nE "s/^${1//./\\.}(0|[1-9][0-9]*)$/\1/p" <<< "$taken" | sort -n | tail -n 1
}

alpha=$(last "$LINE.0-alpha.")
beta=$(last "$LINE.0-beta.")
stable=$(last "$LINE.")

if [ -z "$alpha$beta$stable" ]; then
  if [ "$minor" -gt 0 ]; then
    before="$major.$((minor - 1))"
  else
    before="$((major - 1))"
  fi
  grep -q "^${before//./\\.}\." <<< "$taken" \
    || fail "$LINE follows no line there is: $before has had no version."
fi

case $STAGE in
  alpha)
    [ -z "$beta$stable" ] || fail "$LINE has had a beta or a release, and does not go back to alpha."
    from=main version="$LINE.0-alpha.$((${alpha:-0} + 1))"
    ;;
  beta)
    [ -z "$stable" ] || fail "$LINE has had a release, and does not go back to beta."
    from="release/$LINE" version="$LINE.0-beta.$((${beta:-0} + 1))"
    ;;
  release) from="release/$LINE" version="$LINE.$((${stable:--1} + 1))" ;;
  *) fail "'$STAGE' is no stage: alpha, beta or release." ;;
esac

if [ "$GITHUB_REF" != "refs/heads/$from" ]; then
  [ "$GITHUB_REF" = refs/heads/main ] \
    || fail "$version does not go from $GITHUB_REF. Run this workflow on main, which finds the branch."
  cut=false code=0
  git ls-remote --exit-code --heads origin "refs/heads/$from" > /dev/null || code=$?
  if [ "$code" -eq 2 ]; then
    [ -z "$beta$stable" ] || fail "There is no $from, though $LINE has been released from it. To patch an old line, push it again."
    cut=true
  elif [ "$code" -ne 0 ]; then
    fail "Could not tell whether there is a $from."
  fi
  runs="$GITHUB_SERVER_URL/$GITHUB_REPOSITORY/actions/workflows/release.yml?query=branch%3A${from/\//%2F}"
  say "The $STAGE of $LINE goes from $from: [its run is there]($runs), not this one."
  {
    echo "branch=$from"
    echo "cut=$cut"
  } >> "$GITHUB_OUTPUT"
  exit 0
fi

# A second dispatch, or a whole run that is run again, releases nothing twice.
case $STAGE in
  release) same="$LINE.[0-9]*" ;;
  *) same="$LINE.0-$STAGE.*" ;;
esac
while IFS= read -r tag; do
  # shellcheck disable=SC2053
  if [[ "${tag#v}" == $same && ("$STAGE" != release || "$tag" != *-*) ]]; then
    fail "This commit is $tag already: there is nothing new to release."
  fi
done < <(git tag --points-at "$GITHUB_SHA" --list 'v*')

module=$(sed -n 's/^module[[:space:]]*//p' sdk/go/go.mod)
if [ "$major" -ge 2 ] && [ "$module" != "github.com/LiteLDev/lip/sdk/go/v$major" ]; then
  fail "sdk/go/go.mod declares the module $module; v$version needs github.com/LiteLDev/lip/sdk/go/v$major."
fi

say "The $STAGE of $LINE is $version, from $from at $GITHUB_SHA."
{
  echo "version=$version"
  echo "tag=v$version"
  echo "go_tag=sdk/go/v$version"
} >> "$GITHUB_OUTPUT"
