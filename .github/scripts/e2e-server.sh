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

shown=0
# Writes the whole lines that server.log has more since the last call.
show() {
  [ -e server.log ] || return 0
  local lines
  lines=$(($(wc -l < server.log)))
  if [ "$lines" -gt "$shown" ]; then
    sed -n "$((shown + 1)),${lines}p" server.log
    shown=$lines
  fi
}

# Waits for the process PID, which runs WHAT, and ends it after SECONDS. Waits here, so that no
# sleep is left behind to hold the output of this script open.
await() {
  local pid=$1 seconds=$2 what=$3
  local end=$((SECONDS + seconds))
  while kill -0 "$pid" 2> /dev/null; do
    show
    if [ "$SECONDS" -ge "$end" ]; then
      echo "::error::$what has run for $seconds seconds; these are the processes."
      ps -A -o pid,ppid,etime,state,command 2> /dev/null || ps -ef
      kill "$pid" 2> /dev/null
      sleep 5
      # lip run outlives SIGTERM for as long as its server runs.
      kill -9 "$pid" 2> /dev/null
      break
    fi
    sleep 1
  done
  wait "$pid"
  local code=$?
  show
  return "$code"
}

"$lip" setup --loader levilamina --accept-eula --accept-rosetta-license &
await $! 720 "lip setup" || exit 1

: > server.log
wait_for() {
  for ((i = 0; i < 300; i++)); do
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

# To a file, so that a process that lip run leaves behind cannot hold this script.
"$lip" run --accept-rosetta-license < <(feed) > server.log 2>&1 &
await $! 660 "lip run"
code=$?
touch exited
tail -n +$((shown + 1)) server.log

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
