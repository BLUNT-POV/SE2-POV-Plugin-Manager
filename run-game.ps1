# Build the manager -> copy it to Deploy\ -> start Space Engineers 2 with only the manager in -plugins:.
#   run-game.ps1            build, deploy, launch
#   run-game.ps1 -NoLaunch  build + deploy only
# A player gets SE2POVPluginManager.dll with 0Harmony.dll next to it, and chooses their own Plugins folder in the game.
param([switch]$NoLaunch)
$ErrorActionPreference = "Stop"
$line = & (Join-Path $PSScriptRoot "tools\find-game.ps1") | Select-Object -First 1
if ($line -notmatch '^Steam\|') { throw "$line" }
$gameDir = ($line -split '\|')[1]
if (Get-Process SpaceEngineers2 -ErrorAction SilentlyContinue) { throw "Space Engineers 2 is running. Quit it fully first." }
dotnet build (Join-Path $PSScriptRoot "SE2POVPluginManager.csproj") -c Release "-p:Game2Dir=$gameDir" --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Build failed." }
$deploy = Join-Path $PSScriptRoot "Deploy"
New-Item -ItemType Directory -Force $deploy | Out-Null
$dll = Join-Path $deploy "SE2POVPluginManager.dll"
Copy-Item (Join-Path $PSScriptRoot "bin\Release\SE2POVPluginManager.dll") $dll -Force
Copy-Item (Join-Path $PSScriptRoot "lib\0Harmony.dll") $deploy -Force
Write-Host "Deployed: $dll"
Write-Host "Steam launch option:  -plugins:`"$dll`""
if ($NoLaunch) { return }
# The game uses only the first -plugins: entry, so this one wins over the Steam launch options.
Start-Process (Join-Path $gameDir "SpaceEngineers2.exe") -WorkingDirectory $gameDir -ArgumentList "`"-plugins:$dll`""
