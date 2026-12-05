#!/usr/bin/env bash
# Same client, default settings, one fresh connection to each terminator.
# The negotiated group is deterministic, so one run each is enough.
set -euo pipefail
for pair in old:8441 new:8442; do
  name=${pair%%:*}; port=${pair##*:}
  bash scripts/tls_probe.sh out/runs/handshake-$name-01 $port
  grep -E "^(Protocol|Negotiated TLS1.3 group|Peer Temp Key|Peer signature type)" out/runs/handshake-$name-01/s_client.txt | sed "s/^/[$name] /"
done
