#!/usr/bin/env bash
set -euo pipefail

# Creates the GitHub Release of the exact tested commit ($GITHUB_SHA) with Keep a Changelog notes.
# lip self-update goes by tags, so the files are uploaded to a draft first, and the tag is pushed
# just before the draft is published. git pushes the tag: GitHub can refuse the token of a workflow
# a release that names a commit whose workflows differ from those of main.

expected=$(printf "lip-$VERSION-%s\n" linux-x64.tar.xz osx-arm64.zip osx-x64.zip \
  win-arm64.msi win-arm64.zip win-x64.msi win-x64.zip | LC_ALL=C sort)
actual=$(find dist -mindepth 1 -printf '%P\n' | LC_ALL=C sort)
empty=$(find dist -type f -empty)
if [ "$actual" != "$expected" ] || [ -n "$empty" ]; then
  echo "::error::The files to release are not those expected."
  diff <(echo "$expected") <(echo "$actual") || true
  [ -z "$empty" ] || echo "Empty: $empty"
  exit 1
fi

# A failed attempt of the same run may have left the tag.
tagged=false code=0
git ls-remote --exit-code --tags origin "refs/tags/$TAG" > /dev/null || code=$?
if [ "$code" -eq 0 ]; then
  if [ "$(git rev-parse "$TAG^{commit}")" != "$GITHUB_SHA" ]; then
    echo "::error::Tag $TAG already exists on origin, on another commit."
    exit 1
  fi
  tagged=true
elif [ "$code" -ne 2 ]; then
  echo "::error::Could not tell whether there is a tag $TAG."
  exit 1
fi

kind=() latest=()
if [[ "$TAG" == *-* ]]; then
  kind=(--prerelease)
elif [[ "$({ git tag --list 'v*'; echo "$TAG"; } | grep -vF -- - | sort -V | tail -1)" == "$TAG" ]]; then
  latest=(--latest)
else
  latest=(--latest=false)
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
  -f tag_name="$TAG" -f target_commitish="$GITHUB_SHA" ${previous:+-f previous_tag_name="$previous"} -q .body)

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

# Drafts that a failed attempt left.
releases="repos/$GITHUB_REPOSITORY/releases"
drafts=$(gh api --paginate "$releases?per_page=100" \
  --jq ".[] | select(.draft and .tag_name == \"$TAG\") | .id")
for id in $drafts; do
  gh api -X DELETE "$releases/$id" --silent
done

gh release create "$TAG" dist/* \
  --draft \
  --title "$TAG" \
  --notes-file "$RUNNER_TEMP/notes.md" \
  "${kind[@]}"

if [ "$tagged" = false ]; then
  git tag "$TAG" "$GITHUB_SHA"
  git push origin "refs/tags/$TAG"
fi

gh release edit "$TAG" --tag "$TAG" --verify-tag --draft=false "${latest[@]}"
