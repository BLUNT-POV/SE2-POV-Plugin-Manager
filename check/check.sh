# Build the manager and the check, copy the manager in, run it. Good = ALL PASSED.
cd "$(dirname "$0")/.."
# The game folder (Game2) of this PC is in Game2Dir.local.props, which is not in Git.
export SE2_GAME="$(sed -n 's:.*<Game2Dir>\(.*\)</Game2Dir>.*:\1:p' Game2Dir.local.props)"
dotnet build SE2POVPluginManager.csproj -c Release --nologo -v q 2>&1 | grep -E "error|warning" | sort -u | head -20
cd check; dotnet build WindowCheck.csproj --nologo -v q 2>&1 | grep -E "error" | sort -u | head -20
# 23 stand-in plugins (copies of GPS HUD Control from the folder next to this one); number 05 stays empty.
if [ ! -d run/Plugins ]; then
  gps=../../SE2GPSControl/bin/Deploy/SE2GPSControl.dll
  [ -f "$gps" ] || { echo "Build GPS HUD Control first: $gps is missing."; exit 1; }
  for n in $(seq -w 1 22) "23 with a very long plugin name that never ends"; do
    mkdir -p "run/Plugins/Plugin $n"; [ "$n" = 05 ] || cp "$gps" "run/Plugins/Plugin $n/"
  done
fi
cp ../bin/Release/SE2POVPluginManager.dll ../lib/0Harmony.dll run/ && timeout 100 "$(find bin -name WindowCheck.exe | head -1)" run > run/result.txt 2>&1
grep -c PASS run/result.txt; grep -vE "^PASS" run/result.txt | head -30
