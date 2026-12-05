#!/usr/bin/env bash
# Entry point. Needs Git Bash on Windows (or any bash), Docker, .NET SDK 10, Python 3.11+,
# and an OpenSSL 3.5+ command-line client on PATH (Git for Windows ships one).
#
#   ./run.sh        build, start both TLS terminators, run every check, write out/, stop containers
#   ./run.sh down   stop and remove the containers
set -euo pipefail
cd "$(dirname "$0")"
export PYTHONUTF8=1
COMPOSE=(docker compose -f docker/compose.yaml)

if [[ "${1:-}" == "down" ]]; then "${COMPOSE[@]}" down; exit 0; fi

# Fresh outputs every run, so a failed run can never leave an old summary next to new logs.
rm -rf out/runs out/excerpts out/summary.md out/summary.csv .work/publish .work/state
mkdir -p out/runs .work/state

# Random password for the seeded demo account, per run, never committed.
DEMO_PASSWORD="demo-$(openssl rand -hex 12)"; export DEMO_PASSWORD

echo "== publish"
dotnet publish src/LoginApp -c Release -o .work/publish/LoginApp --nologo -v q
dotnet publish src/MlKemDemo -c Release -o .work/publish/MlKemDemo --nologo -v q

echo "== certificate"
bash scripts/certs.sh

echo "== start containers"
trap '"${COMPOSE[@]}" down >/dev/null 2>&1 || true' EXIT
"${COMPOSE[@]}" up -d --build --force-recreate
bash scripts/wait.sh

echo "== preflight";    bash scripts/preflight.sh
echo "== handshake";    bash scripts/handshake.sh
echo "== clienthello";  bash scripts/clienthello.sh
echo "== login flow";   bash scripts/login_flow.sh
echo "== ml-kem";       bash scripts/mlkem.sh
echo "== unit tests";   bash scripts/tests.sh
echo "== summary";      python scripts/summarize.py
