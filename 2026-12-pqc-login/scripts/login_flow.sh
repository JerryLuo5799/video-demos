#!/usr/bin/env bash
# Old account, through the new terminator: wrong password, right password, log out, right password again.
# After each step: ask /me whether the session cookie works, and ask the demo-only endpoint for the
# algorithm and record version (never the hash).
set -euo pipefail
base=https://localhost:8442
: "${DEMO_PASSWORD:?run.sh sets DEMO_PASSWORD}"
dir=out/runs/login-flow-01; mkdir -p $dir
jar=.work/state/cookies.txt; rm -f $jar
log=$dir/log.txt; : > $log
CURL=(curl -sk --ssl-no-revoke --max-time 20 -c $jar -b $jar)

account() { echo "  account: $("${CURL[@]}" $base/debug/account/alice)" >> $log; }
me()      { echo "  /me -> HTTP $("${CURL[@]}" -o /dev/null -w '%{http_code}' $base/me)" >> $log; }
login() {
  echo "$1 -> HTTP $("${CURL[@]}" -o /dev/null -w '%{http_code}' -X POST \
    --data-urlencode userName=alice --data-urlencode "password=$2" $base/login)" >> $log
}

echo "start" >> $log; account
login "1. wrong password" "wrong-password";         me; account
login "2. right password" "$DEMO_PASSWORD";         me; account
echo "logout -> HTTP $("${CURL[@]}" -o /dev/null -w '%{http_code}' -X POST $base/logout)" >> $log; me
login "3. right password again" "$DEMO_PASSWORD";   me; account
cat $log
