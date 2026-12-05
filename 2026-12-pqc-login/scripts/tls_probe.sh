#!/usr/bin/env bash
# tls_probe.sh <out-dir> <port> [extra s_client args...]
# One fresh TLS connection with OpenSSL s_client. The certificate and host name are verified against the demo cert.
# Raw output (it contains session tickets / resumption secrets) stays in .work/; only an allowlist of
# measurement lines is written to out/.
set -euo pipefail
dir=$1; port=$2; shift 2
mkdir -p "$dir" .work/state
raw=.work/state/$(basename "$dir").raw.txt
MSYS_NO_PATHCONV=1 openssl s_client -connect "localhost:$port" -servername localhost \
  -CAfile .work/certs/cert.pem -verify_hostname localhost -verify_return_error -msg "$@" </dev/null > "$raw" 2>&1 || {
  echo "s_client failed on port $port"; tail -5 "$raw"; exit 1; }
grep -E '^(>>>|<<<) |^(Protocol|Negotiated TLS1\.3 group|Peer Temp Key|Peer signature type|Verification|Verify return code): |^New, TLSv' "$raw" \
  | grep -v -i -E 'ticket|session' > "$dir/s_client.txt"
