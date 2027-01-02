#!/bin/bash
# Playtest on this machine (needs a test build: Tools/unity.sh BuildTest).
# Usage: Tools/playtest.sh <output folder> [coop|solo|bench|sweep|walk|views|land|flight|drive|road|car|feel|bed|hands|goods|trade|rescue|spawn|steam|steamroom]
#   bench: cost of a frame from fixed views, with pictures. sweep: the same for single graphics settings. Run them alone.
#   walk: pictures of the waddle, and how little of it the walker's own view feels.
#   views: getting in and out of the cab picture by picture, and the skill map. Under a minute.
#   land: one place of each kind, the world's middle moving along, the track into the hills from both sides, and two
#     players kilometres apart. flight: 12 km at 150 km/h, is the ground there in time? Run it alone.
#   Playtests use one country they know (Seed in TestRoute.cs); SEED=7 before the command takes another.
#   drive: gears, grip, slides, sound and dust; HANDLING lines are measurements to tune by.
#   road: bumps, puddles, camera movement, and a crash with a passenger.
#   car: the view from the seats, steady prompts, trunk, flat tyre, wheel change, engine repair.
#   feel: starting and stalling, a full car, a made-up gamepad.
#   bed: loading, holding and tying down goods, drives at three speeds, and a friend who holds; the driver's hands and
#     a fridge on the back. hands: only those last two.
#   goods: one player uses every item, the station and the jerrycan. rescue: two players help each other.
#   trade: prices, buying and selling, freight, saving and continuing, and two players dealing at once.
#   goods and rescue use their own ports, so they can run next to the others.
#   steam: the coop test over Steam's sockets. steamroom: opens a real Steam room. Both need Steam running.
cd "$(dirname "$0")/.."
MODE=${2:-coop}
ARGS=-nosteam
[ $MODE = steam ] && ARGS=-steamsockets
[ $MODE = steamroom ] && ARGS=
mkdir -p "$1"; OUT=$(cd "$1" && pwd -W)
run() { # role log width height
  timeout 280 Builds/Test/Test.exe -screen-fullscreen 0 -screen-width $3 -screen-height $4 -autotest $1 $ARGS ${SEED:+-seed $SEED} -out "$OUT" -logFile "$OUT/$2.log" >/dev/null 2>&1 &
}
if [ $MODE = solo ]; then
  run solo solo 1920 1080; LOGS="$OUT/solo.log"
elif [ $MODE = bench ] || [ $MODE = sweep ]; then
  [ $MODE = sweep ] && ARGS="$ARGS -sweep"
  run bench bench 1920 1080; LOGS="$OUT/bench.log"
elif [ $MODE = walk ]; then
  ARGS="-nosteam -port 7840"; run walk walk 1280 720; LOGS="$OUT/walk.log"
elif [ $MODE = views ]; then
  LOGS=; P=7880
  for r in seat0 seat1 map; do
    ARGS="-nosteam -port $P"; P=$((P + 1)); run $r $r 1920 1080; LOGS="$LOGS $OUT/$r.log"
  done
elif [ $MODE = land ]; then
  # seven windows side by side, about three minutes
  LOGS=; P=7890
  for r in landviews landshift landhill landdown landsave landhost; do
    ARGS="-nosteam -port $P"; P=$((P + 1)); run $r $r 1280 720; LOGS="$LOGS $OUT/$r.log"
  done
  ARGS="-nosteam -port $((P - 1))"; run landjoin landjoin 1280 720; LOGS="$LOGS $OUT/landjoin.log"
elif [ $MODE = flight ]; then
  ARGS="-nosteam -port 7897"; run landflight landflight 1920 1080; LOGS="$OUT/landflight.log"
elif [ $MODE = drive ]; then
  # five parts side by side, about a minute
  LOGS=; P=7803
  for r in drive1 drive2 drive3 drivedirt drivegrass; do
    ARGS="-nosteam -port $P"; P=$((P + 1)); run $r $r 960 540; LOGS="$LOGS $OUT/$r.log"
  done
elif [ $MODE = road ]; then
  ARGS="-nosteam -port 7810"; run road road 1280 720
  ARGS="-nosteam -port 7811"; run crash crash 960 540; run crashjoin crashjoin 960 540
  LOGS="$OUT/road.log $OUT/crash.log $OUT/crashjoin.log"
elif [ $MODE = car ]; then
  ARGS="-nosteam -port 7820"; run views views 1280 720
  ARGS="-nosteam -port 7821"; run repair repair 1280 720; run repairjoin repairjoin 960 540
  LOGS="$OUT/views.log $OUT/repair.log $OUT/repairjoin.log"
elif [ $MODE = feel ]; then
  # four parts side by side
  LOGS=; P=7830
  for r in engine load loadroad pad; do
    [ $r = pad ] && sleep 3 # opens last: menus only listen to a gamepad while their window has the focus
    ARGS="-nosteam -port $P"; P=$((P + 1)); run $r $r 1280 720; LOGS="$LOGS $OUT/$r.log"
  done
elif [ $MODE = bed ]; then
  # ten windows side by side, about a minute and a half
  LOGS=; P=7850
  for r in bed hands porter bedride1 bedride2 bedride3 bedtrip bedtriptied; do
    ARGS="-nosteam -port $P"; P=$((P + 1)); run $r $r 1280 720; LOGS="$LOGS $OUT/$r.log"
  done
  ARGS="-nosteam -port $P"; run haul haul 1280 720; run hauljoin hauljoin 1280 720
  LOGS="$LOGS $OUT/haul.log $OUT/hauljoin.log"
elif [ $MODE = hands ]; then
  ARGS="-nosteam -port 7860"; run hands hands 1280 720
  ARGS="-nosteam -port 7861"; run porter porter 1280 720
  LOGS="$OUT/hands.log $OUT/porter.log"
elif [ $MODE = trade ]; then
  # four parts side by side
  LOGS=; P=7870
  for r in trade freight journey; do
    ARGS="-nosteam -port $P"; P=$((P + 1)); run $r $r 1280 720; LOGS="$LOGS $OUT/$r.log"
  done
  ARGS="-nosteam -port $P"; run deal deal 960 540; run dealjoin dealjoin 960 540
  LOGS="$LOGS $OUT/deal.log $OUT/dealjoin.log"
elif [ $MODE = goods ]; then
  ARGS="-nosteam -port 7801"; run goods goods 1920 1080; LOGS="$OUT/goods.log"
elif [ $MODE = rescue ]; then
  ARGS="-nosteam -port ${PORT:-7802}"; run rescue rescue 1280 720; run rescuejoin rescuejoin 1280 720
  LOGS="$OUT/rescue.log $OUT/rescuejoin.log"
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
grep -hE "^\[TEST" $LOGS | grep -E "FAIL|DONE|FRAMES|BENCH|smooth|message|parked|stopped|km/h|HANDLING"
echo "passed: $(grep -hE '^\[TEST.*PASS' $LOGS | wc -l)"
grep -hE "Exception|^\[Netcode\]|NullRef" $LOGS | sort | uniq -c | sort -rn | head -12
