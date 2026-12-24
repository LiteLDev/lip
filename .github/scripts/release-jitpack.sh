#!/usr/bin/env bash
set -euo pipefail

pom_url="https://jitpack.io/com/github/LiteLDev/lip/$TAG/lip-$TAG.pom"
status_url="https://jitpack.io/api/builds/com.github.LiteLDev/lip/$TAG"
log_url="https://jitpack.io/com/github/LiteLDev/lip/$TAG/build.log"

echo "Triggering JitPack build via $pom_url"
curl -fsSL --retry 3 --max-time 600 "$pom_url" > /dev/null || true

status="unknown"
for attempt in $(seq 1 30); do
  body="$(curl -fsSL --retry 3 --max-time 30 "$status_url" || true)"
  status="$(python3 -c 'import json, sys
try:
    print(json.loads(sys.argv[1]).get("status", "unknown"))
except Exception:
    print("unknown")
' "$body")"
  echo "Attempt $attempt: JitPack build status for $TAG is '$status'"
  if [ "$status" = "ok" ]; then
    echo "JitPack build succeeded for com.github.LiteLDev:lip:$TAG"
    exit 0
  fi
  if [ "$status" = "error" ] || [ "$status" = "Error" ]; then
    echo "::warning::JitPack build failed for $TAG (status=$status). See $log_url"
    exit 0
  fi
  sleep 15
done

echo "::warning::JitPack did not report status=ok for $TAG within timeout (last status=$status). See $log_url"
