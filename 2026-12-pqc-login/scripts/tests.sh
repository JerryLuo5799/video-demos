#!/usr/bin/env bash
set -euo pipefail
dir=out/runs/tests-01; mkdir -p $dir
dotnet test PqcLogin.slnx --nologo -v q 2>&1 | grep -E "^(Passed|Failed)!" | sed -E 's/ - [^ ]+\.dll.*$//' > $dir/result.txt
cat $dir/result.txt
