#!/usr/bin/env bash
set -euo pipefail

# Tags the exact tested commit ($GITHUB_SHA) and creates the GitHub Release with Keep a Changelog notes.
# A failed attempt of the same run may have left the tag.
if ! git ls-remote --exit-code --tags origin "refs/tags/$TAG" > /dev/null 2>&1; then
  git tag "$TAG" "$GITHUB_SHA"
  git push origin "refs/tags/$TAG"
elif [ "$(git rev-parse "$TAG^{commit}")" != "$GITHUB_SHA" ]; then
  echo "::error::Tag $TAG already exists on origin, on another commit."
  exit 1
fi

if [[ "$TAG" == *-* ]]; then
  flags=(--prerelease)
elif [[ "$(git tag --list 'v*' | grep -vF -- - | sort -V | tail -1)" == "$TAG" ]]; then
  flags=(--latest)
else
  flags=(--latest=false)
fi
base="${TAG%%-*}"
previous=$({ git tag --list 'v*' | grep -vF -- - | grep -vxF "$base"; echo "$base"; } \
  | sort -V | grep -B1 -xF "$base" | grep -vxF "$base" || true)

added='' changed='' removed='' fixed=''
pr='^\* (.+) by @[^ ]+ in (https://[^ ]+/pull/([0-9]+))$'
conventional='^([a-z]+)(\([^)]*\))?(!?): *(.+)$'
while IFS= read -r line; do
  [[ $line =~ $pr ]] || continue
  title=${BASH_REMATCH[1]} url=${BASH_REMATCH[2]} number=${BASH_REMATCH[3]}
  section=changed text=$title breaking=
  if [[ $title =~ $conventional ]]; then
    breaking=${BASH_REMATCH[3]} text=${BASH_REMATCH[4]}
    case ${BASH_REMATCH[1]} in
      feat) section=added ;;
      fix) section=fixed ;;
      perf | refactor | revert) ;;
      docs | ci | test | chore | style | build) [ -n "$breaking" ] || continue ;;
      *) text=$title ;;
    esac
  fi
  if [ -n "$breaking" ]; then
    section=changed
    shopt -s nocasematch
    [[ $text == remove* ]] && section=removed
    shopt -u nocasematch
  fi
  text="$(tr '[:lower:]' '[:upper:]' <<< "${text:0:1}")${text:1}"
  text=${text//</\\<}
  [ -z "$breaking" ] || text="**Breaking:** $text"
  printf -v "$section" '%s- %s ([#%s](%s))\n' "${!section}" "$text" "$number" "$url"
done < <(gh api "repos/$GITHUB_REPOSITORY/releases/generate-notes" \
  -f tag_name="$TAG" ${previous:+-f previous_tag_name="$previous"} -q .body)

if [ -n "$previous" ]; then
  link="https://github.com/$GITHUB_REPOSITORY/compare/$previous...$TAG"
else
  link="https://github.com/$GITHUB_REPOSITORY/releases/tag/$TAG"
fi
{
  echo "## [$VERSION] - $(date -u +%F)"
  [ -n "$added$changed$removed$fixed" ] || changed=$'- No user-facing changes.\n'
  for section in Added Changed Removed Fixed; do
    entries=$(tr '[:upper:]' '[:lower:]' <<< "$section")
    entries=${!entries}
    [ -z "$entries" ] || printf '\n### %s\n\n%s' "$section" "$entries"
  done
  printf '\n[%s]: %s\n' "$VERSION" "$link"
} > "$RUNNER_TEMP/notes.md"
cat "$RUNNER_TEMP/notes.md"

gh release create "$TAG" dist/* \
  --verify-tag \
  --title "$TAG" \
  --notes-file "$RUNNER_TEMP/notes.md" \
  "${flags[@]}"
