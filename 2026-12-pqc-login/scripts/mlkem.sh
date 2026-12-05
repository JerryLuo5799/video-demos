#!/usr/bin/env bash
# ML-KEM-768 round trip. Linux container (OpenSSL 3.5) is the reference run; the host run is informational.
set -euo pipefail
dir=out/runs/mlkem-linux-01; mkdir -p $dir
docker build -q -t pqc-login-mlkem -f docker/mlkem.Dockerfile . >/dev/null
docker run --rm pqc-login-mlkem > $dir/output.txt
cat $dir/output.txt
dir=out/runs/mlkem-host-01; mkdir -p $dir
dotnet .work/publish/MlKemDemo/MlKemDemo.dll > $dir/output.txt || true
