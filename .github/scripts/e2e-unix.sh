#!/usr/bin/env bash
# Installs the lip that package-cli.sh put in dist/ with install.sh as a new user, checks its
# version, and runs e2e-server.sh with it: in a container of each Linux distribution, or on this
# Mac. Usage: e2e-unix.sh RUNTIME [install], with LIP_VERSION and LIP_GITHUB_PROXY set, the latter
# to the address at which this serves dist/. With install, it only installs lip as this user and
# checks its version.
set -euo pipefail

runtime=$1
mode=${2:-server}

mkdir -p "$RUNNER_TEMP/e2e"
cp .github/scripts/e2e-server.sh "$RUNNER_TEMP/e2e/"
cat > "$RUNNER_TEMP/e2e/check.sh" << 'EOF'
#!/bin/sh
# check.sh LIP VERSION MODE
said=$("$1" -v) || { echo "::error::$1 -v failed: $said"; exit 1; }
if [ "$said" != "$2" ]; then
  echo "::error::$1 -v says '$said', not '$2'."
  exit 1
fi
echo "$1 -v says $said."
[ "$3" = install ] || exec bash "$(dirname "$0")/e2e-server.sh" "$1"
EOF
chmod -R a+rX "$RUNNER_TEMP/e2e"
release="$RUNNER_TEMP/proxy/https:/github.com/LiteLDev/lip/releases/download/v$LIP_VERSION"
mkdir -p "$release"
cp dist/lip-"$LIP_VERSION-$runtime".* "$release/"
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

if [ "$mode" = install ]; then
  dir=$(mktemp -d)
  LIP_INSTALL_DIR="$dir" LIP_NO_MODIFY_PATH=1 sh cli/install.sh < /dev/null
  sh "$RUNNER_TEMP/e2e/check.sh" "$dir/lip" "$LIP_VERSION" install
elif [ "$RUNNER_OS" = Linux ]; then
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
          sh /e2e/check.sh \$HOME/.local/bin/lip $LIP_VERSION server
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
  cp cli/install.sh "$RUNNER_TEMP/e2e/check.sh" "$RUNNER_TEMP/e2e/e2e-server.sh" "$repo"
  chmod -R a+rX "$repo"
  # shellcheck disable=SC2016
  sudo -u player -H env LIP_VERSION="$LIP_VERSION" LIP_GITHUB_PROXY="$LIP_GITHUB_PROXY" \
    bash -c 'cd && sh < "$1/install.sh" && sh "$1/check.sh" "$HOME/.local/bin/lip" "$LIP_VERSION" server' \
    _ "$repo"
fi
