#!/usr/bin/env bash
# ClientHello size, measured separately from the group proof above:
# same client, same server (new terminator), same SNI; only the groups the client offers change.
# Size = the "length" OpenSSL -msg prints for the first ClientHello handshake message.
set -euo pipefail
run() {
  local name=$1; shift
  bash scripts/tls_probe.sh out/runs/clienthello-$name-01 8442 "$@"
  echo "[$name] $(grep -m1 -E '>>> .*ClientHello' out/runs/clienthello-$name-01/s_client.txt)"
}
run x25519-only  -groups X25519
run hybrid-only  -groups X25519MLKEM768
run default
