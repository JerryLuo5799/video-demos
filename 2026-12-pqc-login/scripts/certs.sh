#!/usr/bin/env bash
# Self-signed ECDSA P-256 certificate for localhost, shared by both terminators. Written to .work/ (not committed).
set -euo pipefail
mkdir -p .work/certs
[[ -f .work/certs/cert.pem ]] && exit 0
MSYS_NO_PATHCONV=1 openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:P-256 -nodes \
  -keyout .work/certs/key.pem -out .work/certs/cert.pem -days 365 \
  -subj "/CN=localhost" -addext "subjectAltName=DNS:localhost" 2>/dev/null
