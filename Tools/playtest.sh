#!/bin/bash
# Playtest on this machine (needs a test build: Tools/unity.sh BuildTest).
# Usage: Tools/playtest.sh <output folder> [coop|solo|spawn|steam|steamroom]
#   steam: the coop test over Steam's sockets. steamroom: opens a real Steam room. Both need Steam running.
cd "$(dirname "$0")/.."
MODE=${2:-coop}
ARGS=-nosteam
[ $MODE = steam ] && ARGS=-steamsockets
[ $MODE = steamroom ] && ARGS=
mkdir -p "$1"; OUT=$(cd "$1" && pwd -W)
run() { # role log width height
  timeout 150 Builds/Test/Test.exe -screen-fullscreen 0 -screen-width $3 -screen-height $4 -autotest $1 $ARGS -out "$OUT" -logFile "$OUT/$2.log" >/dev/null 2>&1 &
}
if [ $MODE = solo ]; then
  run solo solo 1920 1080; LOGS="$OUT/solo.log"
elif [ $MODE = steamroom ]; then
  run steamroom steamroom 1920 1080; LOGS="$OUT/steamroom.log"
elif [ $MODE = spawn ]; then
  run spawnhost spawnhost 640 360
  for i in 1 2 3; do run spawnjoin spawn$i 640 360; done
  LOGS="$OUT/spawnhost.log $OUT/spawn1.log $OUT/spawn2.log $OUT/spawn3.log"
else
  run host host 1280 720; sleep 3
  run join join1 960 540; sleep 1.2
  run join join2 960 540; sleep 1.2
  run join join3 960 540; sleep 6
  run reject reject 640 360
  LOGS="$OUT/host.log $OUT/join1.log $OUT/join2.log $OUT/join3.log $OUT/reject.log"
fi
wait
grep -hE "^\[TEST" $LOGS | grep -E "FAIL|DONE|FRAMES|smooth|message|parked|stopped|km/h"
echo "passed: $(grep -hE '^\[TEST.*PASS' $LOGS | wc -l)"
grep -hE "Exception|^\[Netcode\]|NullRef" $LOGS | sort | uniq -c | sort -rn | head -12
