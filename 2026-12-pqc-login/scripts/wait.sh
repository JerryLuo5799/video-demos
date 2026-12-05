#!/usr/bin/env bash
# Wait until the login page answers through both terminators.
set -euo pipefail
for port in 8441 8442; do
  for _ in $(seq 1 60); do
    curl -sk --ssl-no-revoke --max-time 5 -o /dev/null "https://localhost:$port/" && break
    sleep 1
  done
  curl -sk --ssl-no-revoke --max-time 5 -o /dev/null "https://localhost:$port/" || { echo "terminator on $port did not come up"; exit 1; }
done
