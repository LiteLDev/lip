#!/usr/bin/env bash
# Installs the lip of bin/ with install.sh as a new user, and runs e2e-server.sh with it: in a
# container of each Linux distribution, or on this Mac. Usage: e2e-unix.sh RUNTIME, with LIP_VERSION
# and LIP_GITHUB_PROXY set, the latter to the address at which this serves the release of bin/.
set -euo pipefail

runtime=$1

mkdir -p "$RUNNER_TEMP/e2e"
cp .github/scripts/e2e-server.sh "$RUNNER_TEMP/e2e/"
chmod -R a+rX "$RUNNER_TEMP/e2e"
chmod +x bin/lip
release="$RUNNER_TEMP/proxy/https:/github.com/LiteLDev/lip/releases/download/v$LIP_VERSION"
mkdir -p "$release"
name=lip-$LIP_VERSION-$runtime
if [ "$RUNNER_OS" = Linux ]; then
  tar -cJf "$release/$name.tar.xz" -C bin .
else
  (cd bin && zip -qr9 "$release/$name.zip" .)
fi
python3 -m http.server 8765 --bind 127.0.0.1 --directory "$RUNNER_TEMP/proxy" \
  > "$RUNNER_TEMP/proxy.log" 2>&1 &
server=$!
trap 'kill "$server"' EXIT

# On a hosted Mac it can take longer to answer than install.sh goes on trying.
for ((i = 0; i < 60; i++)); do
  if curl -fs -o /dev/null --max-time 5 "$LIP_GITHUB_PROXY"; then
    break
  fi
  sleep 2
done
if ((i == 60)); then
  echo "::error::The server of the release does not answer at $LIP_GITHUB_PROXY."
  cat "$RUNNER_TEMP/proxy.log"
  exit 1
fi
echo "The server of the release answered after $SECONDS seconds."

if [ "$RUNNER_OS" = Linux ]; then
  failed=()
  for image in ubuntu:latest debian:stable-slim; do
    echo "::group::$image"
    # shellcheck disable=SC2016
    docker run --rm --network host -v "$PWD:/repo:ro" -v "$RUNNER_TEMP/e2e:/e2e:ro" \
      -e LIP_VERSION -e LIP_GITHUB_PROXY \
      "$image" sh -euc '
        head -n 2 /etc/os-release
        apt-get update -qq
        DEBIAN_FRONTEND=noninteractive apt-get install -y -qq curl xz-utils > /dev/null
        useradd -m -s /bin/bash player
        su - player -c "
          set -eu
          LIP_VERSION=$LIP_VERSION LIP_GITHUB_PROXY=$LIP_GITHUB_PROXY sh < /repo/cli/install.sh
          bash /e2e/e2e-server.sh \$HOME/.local/bin/lip
        "
      ' || failed+=("$image")
    echo '::endgroup::'
  done
  if [ ${#failed[@]} -gt 0 ]; then
    echo "::error::The test failed on ${failed[*]}."
    exit 1
  fi
else
  sudo sysadminctl -addUser player -password "$(openssl rand -hex 16)"
  sudo createhomedir -c -u player > /dev/null
  repo=$(mktemp -d /tmp/repo.XXXXXX)
  cp cli/install.sh "$RUNNER_TEMP/e2e/e2e-server.sh" "$repo"
  chmod -R a+rX "$repo"
  # shellcheck disable=SC2016
  sudo -u player -H env LIP_VERSION="$LIP_VERSION" LIP_GITHUB_PROXY="$LIP_GITHUB_PROXY" \
    bash -c 'cd && sh < "$1/install.sh" && bash "$1/e2e-server.sh" "$HOME/.local/bin/lip"' \
    _ "$repo"
fi
