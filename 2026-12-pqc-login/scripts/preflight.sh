#!/usr/bin/env bash
# Record which OpenSSL each side actually uses (nginx -V shows the library nginx runs with).
set -euo pipefail
dir=out/runs/preflight-01; mkdir -p $dir
{
  echo "## client"
  openssl version
  for svc in tls-old tls-new; do
    echo "## $svc"
    docker compose -f docker/compose.yaml exec -T $svc nginx -V 2>&1 | grep -E "nginx version|OpenSSL"
  done
} > $dir/versions.txt
cat $dir/versions.txt
