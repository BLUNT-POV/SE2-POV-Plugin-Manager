# Build the manager and the check, copy the manager in, run it. Good = ALL PASSED.
cd "$(dirname "$0")/.."
# The game folder (Game2) of this PC is in Game2Dir.local.props, which is not in Git.
export SE2_GAME="$(sed -n 's:.*<Game2Dir>\(.*\)</Game2Dir>.*:\1:p' Game2Dir.local.props)"
dotnet build SE2POVPluginManager.csproj -c Release --nologo -v q 2>&1 | grep -E "error|warning" | sort -u | head -20
cd check; if dotnet build WindowCheck.csproj --nologo -v q 2>&1 | grep -E "error" | sort -u | head -20 | grep .; then echo "The check does not build."; exit 1; fi
# 23 stand-in plugins (copies of GPS HUD Control from the folder next to this one); number 05 stays empty.
if [ ! -d run/Plugins ]; then
  gps=../../SE2GPSControl/bin/Deploy/SE2GPSControl.dll
  [ -f "$gps" ] || { echo "Build GPS HUD Control first: $gps is missing."; exit 1; }
  for n in $(seq -w 1 22) "23 with a very long plugin name that never ends"; do
    mkdir -p "run/Plugins/Plugin $n"; [ "$n" = 05 ] || cp "$gps" "run/Plugins/Plugin $n/"
  done
fi
exe="$(find bin -name WindowCheck.exe | head -1)"
# A small plugin in two versions, for the updating.
for v in 1 2; do [ -f run/tiny/v$v/TinyPlugin.dll ] || dotnet build Tiny/Tiny.csproj -p:V=$v --nologo -v q 2>&1 | grep -E "error" | sort -u | head; done
mkdir -p run/update
mkdir -p "run/delete/Plugins/Plugin 01"; cp "run/Plugins/Plugin 01/"*.dll "run/delete/Plugins/Plugin 01/"
for d in run run/delete run/update; do cp ../bin/Release/SE2POVPluginManager.dll ../lib/0Harmony.dll $d/; done
# Three parts at the same time: the window, updating, and deleting (then a second start: what was marked goes to the Recycle Bin).
timeout 100 "$exe" run > run/result.txt 2>&1 &
{ timeout 60 "$exe" run/delete delete; timeout 30 "$exe" run/delete next; } > run/delete/result.txt 2>&1 &
{ timeout 60 "$exe" run/update update; timeout 30 "$exe" run/update update2; } > run/update/result.txt 2>&1 &
wait
cat run/result.txt run/delete/result.txt run/update/result.txt | grep -c PASS
grep -vE "^PASS" run/delete/result.txt | head -30
grep -vE "^PASS" run/update/result.txt | head -30
grep -E "FAIL|ALL PASSED|xception" run/result.txt | head; [ -n "$V" ] && grep -vE "^PASS" run/result.txt | head -30
exit 0
