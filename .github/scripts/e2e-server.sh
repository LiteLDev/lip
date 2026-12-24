#!/usr/bin/env bash
# Run by the user that runs lip: in a new directory, sets up the server with LeviLamina,
# runs the server with lip run, sends it list once it has started and stop once it has
# answered, and fails unless LeviLamina was loaded, the server started and answered list, and lip
# run exited with 0. Usage: e2e-server.sh LIP, where LIP is the lip to run.
# Without -e: the checks below say how lip run failed.
set +e -uo pipefail

lip=$1
workspace=$(mktemp -d)
cd "$workspace" || exit 1

with_deadline() {
  local seconds=$1
  shift
  "$@" &
  local pid=$!
  (
    sleep "$seconds"
    if kill -0 "$pid" 2> /dev/null; then
      echo "::error::$* has run for $seconds seconds; these are the processes."
      ps -A -o pid,ppid,etime,state,command 2> /dev/null || ps -ef
      kill "$pid"
    fi
  ) &
  local watchdog=$!
  wait "$pid"
  local code=$?
  kill "$watchdog" 2> /dev/null
  return "$code"
}

with_deadline 720 "$lip" setup --loader levilamina --accept-eula --accept-rosetta-license || exit 1

: > server.log
wait_for() {
  for ((i = 0; i < 600; i++)); do
    if grep -q "$1" server.log; then
      return 0
    fi
    if [ -e exited ]; then
      return 1
    fi
    sleep 1
  done
  return 1
}

feed() {
  if wait_for 'Server started'; then
    echo list
    wait_for 'players online'
  fi
  echo stop
}

"$lip" run --accept-rosetta-license < <(feed) 2>&1 | tee server.log
code=${PIPESTATUS[0]}
touch exited

if ! grep -q 'LeviLamina Loaded' server.log; then
  echo "::error::LeviLamina was not loaded (lip run exited with $code)."
  exit 1
fi
if ! grep -q 'Server started' server.log; then
  echo "::error::The server did not start (lip run exited with $code)."
  exit 1
fi
if ! grep -q 'players online' server.log; then
  echo "::error::The server did not answer list (lip run exited with $code)."
  exit 1
fi
if [ "$code" -ne 0 ]; then
  echo "::error::The server started, but lip run exited with $code."
  exit 1
fi
echo "LeviLamina was loaded, the server started and answered list, and lip run exited with 0."
