#!/usr/bin/env bash
# Entry point. Needs Git Bash on Windows (or any bash), Python 3.11+, .NET SDK 10+.
#
#   ./run.sh replay   rebuild out/summary.* from the published runs (no network, no model)
#   ./run.sh verify   check the hidden tests: starter fails all, reference passes all, each mutant breaks one rule
#                     (restores NuGet packages, so it needs network; no model)
#   ./run.sh trials   run the experiment again with Claude Code (costs money; see README)
set -euo pipefail
cd "$(dirname "$0")"
export PYTHONUTF8=1

case "${1:-}" in
  replay) python scripts/summarize.py ;;
  verify) python scripts/verify.py ;;
  trials)
    : "${WORK_DIR:?set WORK_DIR to a folder outside this repository}"
    python scripts/run_trials.py schedule
    python scripts/run_trials.py all
    python scripts/summarize.py ;;
  *) sed -n '2,8p' "$0"; exit 2 ;;
esac
