# Builds (once per game build and generator) the offline Steam stand-in for test games and prints its path.
# The stand-in is a steam_api64.dll generated from the game's own Steamworks.NET (gen.cs): Steam up, signed in, the game
# and its DLCs owned, no Workshop items, nothing sent to Steam. Test games use it so they never take the player's
# Steam session (Steam lets one device play at a time: a test game here would disconnect the game on a Steam Deck).
# The compiler is llvm-mingw, a pinned release checked against its SHA-256, kept beside the toolbox versions.
#   build.ps1 -GameDir <game install folder>
param([Parameter(Mandatory)][string]$GameDir)
$ErrorActionPreference = 'Stop'

$llvmTag  = '20261202'
$llvmName = "llvm-mingw-$llvmTag-ucrt-x86_64"
$llvmSha  = '89853ceeae5863c9e69b13576d0da910b586aff5b250a3a4c2951cd71b497158'
$root     = Join-Path $env:LOCALAPPDATA 'oni-modding-toolbox'
$tools    = Join-Path $root 'tools'
$clang    = Join-Path $tools "$llvmName\bin\x86_64-w64-mingw32-clang.exe"

$managed = Join-Path $GameDir 'OxygenNotIncluded_Data\Managed'
$steamworks = Join-Path $managed 'com.rlabrecque.steamworks.net.dll'
if (-not (Test-Path -LiteralPath $steamworks)) { throw "Steam stand-in: $steamworks not found" }
$gen = Join-Path $PSScriptRoot 'gen.cs'
$key = ((Get-FileHash -LiteralPath $steamworks).Hash.Substring(0, 12) + '-' + (Get-FileHash -LiteralPath $gen).Hash.Substring(0, 12)).ToLowerInvariant()
$outDir = Join-Path $root "steam-stand-in\$key"
$dll = Join-Path $outDir 'steam_api64.dll'
if (Test-Path -LiteralPath $dll) { Write-Output $dll; return }

if (-not (Test-Path -LiteralPath $clang)) {
  # Downloaded into a folder of its own, checked, then unpacked; nothing is run from the download folder.
  $dl = Join-Path $tools "download-$llvmName"
  New-Item -ItemType Directory -Force $dl | Out-Null
  $zip = Join-Path $dl "$llvmName.zip"
  Write-Host "Steam stand-in: downloading llvm-mingw $llvmTag (about 190 MB, once)"
  Invoke-WebRequest -UseBasicParsing -Uri "https://github.com/mstorsjo/llvm-mingw/releases/download/$llvmTag/$llvmName.zip" -OutFile $zip
  if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant() -ne $llvmSha) {
    Remove-Item -Recurse -Force $dl
    throw "Steam stand-in: llvm-mingw download does not match its SHA-256"
  }
  Expand-Archive -LiteralPath $zip -DestinationPath $tools -Force
  Remove-Item -Recurse -Force $dl
}

New-Item -ItemType Directory -Force $outDir | Out-Null
$src = Join-Path $outDir 'steam_api64.c'
dotnet run --file $gen -- $managed $src | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Steam stand-in: generation failed' }
& $clang -O1 -shared -nostdlib '-Wl,--no-insert-timestamp' -o $dll $src | Out-Host
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $dll)) { throw 'Steam stand-in: compile failed' }
Write-Output $dll
