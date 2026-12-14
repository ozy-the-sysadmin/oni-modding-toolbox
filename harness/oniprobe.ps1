<#
.SYNOPSIS
  In-game test harness driver for Oxygen Not Included mods (developer only). See README.md beside this script.

.DESCRIPTION
  Works on the mod repository given by -Repo, else the git repository of the current folder (its superproject when the
  current folder is inside a toolbox placed in it), else the nearest folder above holding oniprobe.json. That file
  names the mod (modId, title, project, testSaves, logTag, featureRegistry, defaultSaves, testKit; see README.md).
  Run homes, script state and build output live in <repo>\.oniprobe\ (git-ignored by a .gitignore written there).

.EXAMPLE
  .\oniprobe.ps1 start -Background                     # build + deploy the mod and OniProbe into instance 'a', launch Moono, load the test save
  .\oniprobe.ps1 start -Background -Instance b         # a second instance (port 8772 or the next free one), if memory allows
  .\oniprobe.ps1 send status -Background
  .\oniprobe.ps1 send "screenshot?maxw=1600" -Background   # PNG lands in .oniprobe\<instance>\out unless path= is given
  .\oniprobe.ps1 test tests\MyTest.cs -Background      # compile one test file and run it in the game
  .\oniprobe.ps1 test tests\MyTest.cs MyTest.Run "some arg" -TimeoutSec 200 -Background
  .\oniprobe.ps1 log -Background                       # new [<logTag>]/[ERROR]/Exception/Assert/[OniProbe] lines since the last call
  .\oniprobe.ps1 log -Since "MARK before-test" -Background
  .\oniprobe.ps1 stop -Background                      # quit this instance; leftover check, owner-profile diff, Player.log path
  .\oniprobe.ps1 list                                  # every harness instance on this machine (any repository), RAM, free memory

  Foreground (the original player in the owner's profile; only in a block the owner grants):
  .\oniprobe.ps1 start
  .\oniprobe.ps1 os click 1280 720 -Mods shift         # OS-level input (focuses the game window; see README)
  .\oniprobe.ps1 stop
  .\oniprobe.ps1 restore                               # remove mods\Dev\OniProbe and its mods.json entry
#>
param(
  [Parameter(Mandatory = $true, Position = 0)][ValidateSet('start', 'send', 'test', 'accept', 'log', 'stop', 'restore', 'os', 'list')][string]$Action,
  [Parameter(Position = 1)][string]$Arg1 = '',
  [Parameter(Position = 2)][string]$Arg2 = '',
  [Parameter(Position = 3)][string]$Arg3 = '',
  [string]$Repo = '',
  [string]$Instance = 'a',
  [string]$Save = '',
  [switch]$NoBuild,
  [switch]$KeepDialogs,
  [switch]$MainMenu,
  [switch]$WithoutMod,
  # Background only: other mods to build, deploy and enable beside the mod under test (paths to their .csproj; the
  # project's file name is the mod's staticID and assembly name). Remembered for later 'test' calls of the session.
  [string[]]$ExtraMods = @(),
  [int]$TimeoutSec = 0,
  [string]$Since = '',
  [switch]$All,
  [string]$Mods = '',
  [string]$Button = 'left',
  [int]$Notches = -3,
  [string]$To = '',
  # 0 = automatic: 8770 in foreground; in background the instance's recorded port (start picks the first free one from 8771).
  [int]$Port = 0,
  # ---- start guards (see README "Instances and memory") ----
  [switch]$AllowOthers,
  [double]$MinFreeGB = -1,
  [int]$MaxInstances = -1,
  # ---- background mode (see README "Background mode") ----
  [switch]$Background,
  [string]$MoonoExe = '',
  [int]$Width = 2560,
  [int]$Height = 1440,
  [int]$MaxFps = 60,
  [switch]$FreshSaves,
  [switch]$BaseGame,
  [switch]$KeepOnTop,
  [switch]$NoMinimize,   # behind all windows but not minimised (Moono ignores window-size changes while minimised: a 1280x800 run)
  [switch]$LockInput,
  [string]$GameTweak = 'none',
  [switch]$VSyncOff,
  [ValidateSet('borderless', 'windowed', 'exclusive')][string]$WindowMode = 'borderless',
  [string[]]$MoonoArgs = @(),
  [switch]$RealSteam,    # sign the test game into Steam (default: the offline stand-in, see README "Steam")
  [switch]$Headless,
  [ValidateSet('Idle', 'BelowNormal', 'Normal')][string]$Priority = 'BelowNormal'
)
$ErrorActionPreference = 'Stop'
$harness  = $PSScriptRoot
# Windows' Documents folder wherever it is redirected (OneDrive), as the game resolves it.
$ownerDoc = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Klei\OxygenNotIncluded'
$ownerLL  = "$env:USERPROFILE\AppData\LocalLow\Klei\Oxygen Not Included"
$probeId  = 'OniProbe'
$probeTitle = 'ONI Probe'
$dlcKey   = 'EXPANSION1_ID'
$fgPort   = 8770
$bgPort0  = 8771

# ---------------------------------------------------------------- game processes and harness instances (any repository)
# Every game-like process on this PC (original player, Moono, their restarters), whoever started it, with its command line.
function Get-GameProcs {
  @(Get-CimInstance Win32_Process -Filter "Name='OxygenNotIncluded.exe' OR Name='OniMoono.exe' OR Name='OniMoono.Restarter.exe' OR Name='Restarter.exe'" -ErrorAction SilentlyContinue)
}
# The run home a harness game was started with: its --run-home path when that path contains \.oniprobe\, else $null.
function Get-HarnessRunHome($cim) {
  $c = $cim.CommandLine
  if (-not $c) { return $null }
  $m = [regex]::Match($c, '--run-home\s+(?:"([^"]+)"|(\S+))')
  if (-not $m.Success) { return $null }
  $p = $(if ($m.Groups[1].Success) { $m.Groups[1].Value } else { $m.Groups[2].Value }).TrimEnd('\')
  if ($p.IndexOf('\.oniprobe\', [StringComparison]::OrdinalIgnoreCase) -lt 0) { return $null }
  return $p
}
# pid -> harness run home for every harness process. A process without --run-home (Moono's --crash-watch child, a
# restarter) belongs to the instance of its parent.
function Resolve-RunHomes([object[]]$procs) {
  $byPid = @{}; foreach ($p in $procs) { $byPid[[int]$p.ProcessId] = $p }
  $r = @{}
  foreach ($p in $procs) {
    $c = $p
    for ($depth = 0; $c -and $depth -lt 4; $depth++) {
      $h = Get-HarnessRunHome $c
      if ($h) { $r[[int]$p.ProcessId] = $h; break }
      $c = $byPid[[int]$c.ParentProcessId]
    }
  }
  return $r
}
# Running harness instances: one object per run home (<repo>\.oniprobe\<instance>\home), with its processes and RAM.
function Get-HarnessInstances([object[]]$procs = $null) {
  if ($null -eq $procs) { $procs = Get-GameProcs }
  $homes = Resolve-RunHomes $procs
  $by = @{}
  foreach ($p in $procs) {
    $h = $homes[[int]$p.ProcessId]
    if (-not $h) { continue }
    $k = $h.ToLowerInvariant()
    if (-not $by.ContainsKey($k)) { $by[$k] = [pscustomobject]@{ RunHome = $h; Procs = @() } }
    $by[$k].Procs += $p
  }
  @($by.Values | ForEach-Object {
      $instDir = Split-Path -Parent $_.RunHome
      $port = ''
      $pf = Join-Path $instDir 'state\port.txt'
      if (Test-Path -LiteralPath $pf) { $port = (Get-Content -LiteralPath $pf | Select-Object -First 1).Trim() }
      [pscustomobject]@{
        Instance = Split-Path -Leaf $instDir
        Repo     = Split-Path -Parent (Split-Path -Parent $instDir)
        Port     = $port
        Pids     = (@($_.Procs | ForEach-Object { $_.ProcessId }) -join ',')
        RamGB    = [math]::Round((($_.Procs | Measure-Object -Property WorkingSetSize -Sum).Sum) / 1GB, 1)
        RunHome  = $_.RunHome
      } } | Sort-Object Repo, Instance)
}
# Game processes that are not harness instances: the owner playing (original player or Moono), or another tool.
function Get-NonHarnessGames([object[]]$procs = $null) {
  if ($null -eq $procs) { $procs = Get-GameProcs }
  $homes = Resolve-RunHomes $procs
  @($procs | Where-Object { -not $homes.ContainsKey([int]$_.ProcessId) })
}
function Describe-Cim($c) {
  $start = '?'
  try { $start = $c.CreationDate.ToString('yyyy-MM-dd HH:mm:ss') } catch { }
  "$($c.Name)#$($c.ProcessId) started $start from $($c.ExecutablePath)"
}
function Describe-Instance($i) { "instance '$($i.Instance)' of $($i.Repo), port $(if ($i.Port) { $i.Port } else { '?' }), pid $($i.Pids), RAM $($i.RamGB) GB" }
function Get-Memory {
  $os = Get-CimInstance Win32_OperatingSystem
  # Both in KB.
  [pscustomobject]@{ FreeGB = [math]::Round($os.FreePhysicalMemory / 1MB, 1); TotalGB = [math]::Round($os.TotalVisibleMemorySize / 1MB, 1) }
}
function Get-MemoryLimits($mem) {
  $min = $MinFreeGB
  if ($min -lt 0) { $min = $(if ($env:ONIPROBE_MIN_FREE_GB) { [double]$env:ONIPROBE_MIN_FREE_GB } else { 8 }) }
  $max = $MaxInstances
  if ($max -le 0) { $max = $(if ($env:ONIPROBE_MAX_INSTANCES) { [int]$env:ONIPROBE_MAX_INSTANCES } else { [math]::Max(1, [int][math]::Floor($mem.TotalGB / 12)) }) }
  [pscustomobject]@{ MinFreeGB = $min; MaxInstances = $max }
}

if ($Action -eq 'list') {
  $procs = @(Get-GameProcs)
  $inst = @(Get-HarnessInstances $procs)
  $other = @(Get-NonHarnessGames $procs)
  $mem = Get-Memory; $lim = Get-MemoryLimits $mem
  Write-Host "harness instances on this machine: $($inst.Count)"
  foreach ($i in $inst) { Write-Host ("  {0,-10} port {1,-5} pid {2,-12} RAM {3,5} GB  {4}" -f $i.Instance, $i.Port, $i.Pids, $i.RamGB, $i.Repo) }
  if ($other.Count) { Write-Host "other game processes (not harness instances):"; $other | ForEach-Object { Write-Host "  $(Describe-Cim $_)" } }
  else { Write-Host 'other game processes: none' }
  Write-Host ("memory: {0} GB free of {1} GB; a start needs {2} GB free and fewer than {3} instances running" -f $mem.FreeGB, $mem.TotalGB, $lim.MinFreeGB, $lim.MaxInstances)
  exit 0
}

# ---------------------------------------------------------------- mod repository and its oniprobe.json
function Invoke-GitQuiet([string[]]$gitArgs) {
  $git = Get-Command git -ErrorAction SilentlyContinue
  $exe = $(if ($git) { $git.Source } elseif (Test-Path "$env:ProgramFiles\Git\cmd\git.exe") { "$env:ProgramFiles\Git\cmd\git.exe" } else { $null })
  if (-not $exe) { return $null }
  $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
  try { $r = & $exe @gitArgs 2>$null; if ($LASTEXITCODE -eq 0 -and $r) { return ([string]($r | Select-Object -First 1)).Replace('/', '\') } } catch { }
  finally { $ErrorActionPreference = $old }
  return $null
}
function Find-Repo {
  if ($Repo) { return [IO.Path]::GetFullPath($Repo).TrimEnd('\') }
  foreach ($q in @('--show-superproject-working-tree'), @('--show-toplevel')) {
    $d = Invoke-GitQuiet (@('rev-parse') + $q)
    if ($d -and (Test-Path -LiteralPath (Join-Path $d 'oniprobe.json'))) { return $d.TrimEnd('\') }
  }
  $d = (Get-Location).ProviderPath
  while ($d) {
    if (Test-Path -LiteralPath (Join-Path $d 'oniprobe.json')) { return $d.TrimEnd('\') }
    $d = Split-Path -Parent $d
  }
  throw 'no oniprobe.json found: run from the mod repository or pass -Repo <mod repository>'
}
$repoRoot = Find-Repo
$cfgFile = Join-Path $repoRoot 'oniprobe.json'
if (-not (Test-Path -LiteralPath $cfgFile)) { throw "no oniprobe.json in $repoRoot" }
$cfg = [IO.File]::ReadAllText($cfgFile) | ConvertFrom-Json
$modId = [string]$cfg.modId
if ($modId -notmatch '^[A-Za-z0-9_.-]+$') { throw "oniprobe.json: modId '$modId' must be the mod's staticID (letters, digits, _ . -)" }
if ($modId -eq $probeId) { throw "oniprobe.json: modId cannot be $probeId" }
$modTitle  = $(if ($cfg.title) { [string]$cfg.title } else { $modId })
$modProj   = $(if ($cfg.project) { Join-Path $repoRoot ([string]$cfg.project) } else { $null })
# ONIPROBE_TEST_SAVES names the folder on one machine (an older folder name, say) without changing oniprobe.json.
$testSaves = $(if ($env:ONIPROBE_TEST_SAVES) { $env:ONIPROBE_TEST_SAVES } elseif ($cfg.testSaves) { [string]$cfg.testSaves } else { 'OniProbeTest' })
if ($testSaves -match '[\\/:*?"<>|]' -or $testSaves -match '^\.') { throw "oniprobe.json: testSaves '$testSaves' must be a plain folder name" }
$logTag    = $(if ($cfg.logTag) { [string]$cfg.logTag } else { $modId })
$featReg   = $(if ($cfg.featureRegistry) { [string]$cfg.featureRegistry } else { '' })
$defaultSaves = @($cfg.defaultSaves | Where-Object { $_ } | ForEach-Object { [string]$_ })
$testKit   = @($cfg.testKit | Where-Object { $_ } | ForEach-Object { Join-Path $repoRoot ([string]$_) })
function Esc-Json([string]$s) { $s.Replace('\', '\\').Replace('"', '\"') }

# ---------------------------------------------------------------- folders, port
if ($Instance -notmatch '^[A-Za-z0-9][A-Za-z0-9_-]*$') { throw "-Instance '$Instance': letters, digits, _ and - only, starting with a letter or digit" }
$oniDir = Join-Path $repoRoot '.oniprobe'
$ownerTestDir = "$ownerDoc\save_files\$testSaves"
# The save loaded when -Save is not given: the first of oniprobe.json's defaultSaves present in the folder, else the
# newest save there; $null when the folder has none.
function Get-DefaultSave([string]$dir) {
  foreach ($n in $defaultSaves) { if (Test-Path -LiteralPath (Join-Path $dir $n)) { return $n } }
  $newest = Get-ChildItem -LiteralPath $dir -Filter '*.sav' -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
  if ($newest) { return $newest.Name }
  return $null
}
if ($Background) {
  # Everything the game writes lives under the run home (Moono's --run-home redirects Documents, LocalAppData and
  # LocalLow there); the owner's profile is only read (test saves, two kplayerprefs values) and snapshotted.
  $instDir  = Join-Path $oniDir $Instance
  $rh       = "$instDir\home"
  $doc      = "$rh\Documents\Klei\OxygenNotIncluded"
  $log      = "$rh\AppData\LocalLow\Klei\Oxygen Not Included\Player.log"
  $state    = "$instDir\state"
  $probeDir = "$instDir\probe"            # OniProbe's OutDir in this mode (autoload.txt, test state files)
  $outDir   = "$instDir\out"
  # Default player: the newest version the Workshop item installed under oni-moono\versioned\player\<version>, started
  # directly (versioned\OniMoono.exe is a launcher that stays running beside a child and may update itself; one process
  # in one folder keeps Get-OurBgGames and Stop-Game exact). Else the older oni-moono\player install.
  $moonoExePath = $(if ($MoonoExe) { [IO.Path]::GetFullPath($MoonoExe) } else {
      $newest = Get-ChildItem "$env:LOCALAPPDATA\oni-moono\versioned\player" -Directory -ErrorAction SilentlyContinue |
        Where-Object { ($_.Name -as [version]) -and (Test-Path "$($_.FullName)\OniMoono.exe") } |
        Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
      if ($newest) { "$($newest.FullName)\OniMoono.exe" } else { "$env:LOCALAPPDATA\oni-moono\player\OniMoono.exe" } })
  $moonoDir = Split-Path -Parent $moonoExePath
} else {
  $instDir  = Join-Path $oniDir '_foreground'
  $doc      = $ownerDoc
  $log      = "$ownerLL\Player.log"
  $state    = "$instDir\state"
  $outDir   = "$instDir\out"
}
$buildDir = "$instDir\build"
$devDir  = "$doc\mods\Dev"
$mj      = "$doc\mods\mods.json"
$testDir = $(if ($Background) { "$doc\save_files\$testSaves" } else { $ownerTestDir })
$autoDirFg = Join-Path ([IO.Path]::GetTempPath()) $probeId   # OniProbe's OutDir in foreground mode
New-Item -ItemType Directory -Force $state, $outDir | Out-Null
# The whole .oniprobe folder stays out of git without touching the repository's own .gitignore.
if (-not (Test-Path -LiteralPath "$oniDir\.gitignore")) { [IO.File]::WriteAllText("$oniDir\.gitignore", "*`n") }

if ($Port -le 0) {
  if (-not $Background) { $Port = $fgPort }
  elseif (Test-Path "$state\port.txt") { $Port = [int](Get-Content "$state\port.txt" | Select-Object -First 1) }
  else { $Port = $bgPort0 }   # start picks the real one; other commands check the instance runs before sending
}
$portGiven = $PSBoundParameters.ContainsKey('Port') -and $Port -gt 0
$base = "http://127.0.0.1:$Port"
function Set-Base([int]$p) { $script:Port = $p; $script:base = "http://127.0.0.1:$p" }

# ---------------------------------------------------------------- HTTP
Add-Type -AssemblyName System.Net.Http
function Encode-Command([string]$cmd) {
  $i = $cmd.IndexOf('?')
  if ($i -lt 0) { return $cmd }
  $parts = foreach ($pair in $cmd.Substring($i + 1).Split('&')) {
    if ($pair -eq '') { continue }
    $eq = $pair.IndexOf('=')
    if ($eq -lt 0) { [Uri]::EscapeDataString($pair) }
    else { [Uri]::EscapeDataString($pair.Substring(0, $eq)) + '=' + [Uri]::EscapeDataString($pair.Substring($eq + 1)) }
  }
  return $cmd.Substring(0, $i) + '?' + ($parts -join '&')
}
# Returns the reply text, or $null when the server cannot be reached / times out.
function Send([string]$cmd, [int]$timeout = 30) {
  $c = New-Object System.Net.Http.HttpClient
  $c.Timeout = [TimeSpan]::FromSeconds($timeout)
  try {
    $t = $c.GetStringAsync("$base/" + (Encode-Command $cmd))
    if ($t.Wait([TimeSpan]::FromSeconds($timeout + 1))) { return $t.Result } else { return $null }
  } catch { return $null } finally { $c.Dispose() }
}

# ---------------------------------------------------------------- mods.json
function Read-ModsJson { [IO.File]::ReadAllText($mj) }
function Write-ModsJson([string]$text) {
  $text | ConvertFrom-Json | Out-Null   # refuse to write invalid JSON
  [IO.File]::WriteAllText($mj, $text)
}
function Get-Entry([string]$id) {
  ((Read-ModsJson) | ConvertFrom-Json).mods | Where-Object { $_.label.distribution_platform -eq 4 -and $_.label.id -eq $id }
}
function Add-DevEntry([string]$id, [string]$title, [string]$staticId) {
  $t = Read-ModsJson
  if ($t -match ('"distribution_platform": 4,\s*"id": "' + [regex]::Escape($id) + '"')) { return }
  # Inserted first, so it loads before the other mods (OniProbe then sees the mod's install log lines).
  $entry = "`"mods`": [`n    {`n      `"label`": {`n        `"distribution_platform`": 4,`n        `"id`": `"$id`",`n        `"title`": `"$(Esc-Json $title)`",`n        `"version`": 1`n      },`n      `"status`": 1,`n      `"enabled`": false,`n      `"enabledForDlc`": [`n        `"$dlcKey`"`n      ],`n      `"crash_count`": 0,`n      `"reinstall_path`": null,`n      `"staticID`": `"$staticId`"`n    },"
  $i = $t.IndexOf('"mods": [')
  if ($i -lt 0) { throw "unexpected mods.json layout (no `"mods`": [)" }
  Write-ModsJson ($t.Substring(0, $i) + $entry + $t.Substring($i + 9))
  Write-Host "mods.json: added $id"
}
# The game resets a Dev mod's enabledForDlc to [] when its files changed; put the DLC key back (only for our ids).
function Enable-DevEntry([string]$id) {
  $t = Read-ModsJson
  $rx = [regex]('(?s)("distribution_platform": 4,\s*"id": "' + [regex]::Escape($id) + '",[^{]*?"enabledForDlc": )\[([^\]]*)\]')
  $m = $rx.Match($t)
  if (-not $m.Success) { throw "mods.json has no Dev entry for $id" }
  if ($m.Groups[2].Value -match [regex]::Escape($dlcKey)) { return $false }
  Write-ModsJson ($rx.Replace($t, ('${1}[' + "`n        `"$dlcKey`"`n      ]"), 1))
  Write-Host "mods.json: re-enabled $id (enabledForDlc was [$($m.Groups[2].Value.Trim())])"
  return $true
}
# Disables one of our Dev entries for this launch (enabledForDlc emptied); the next plain start re-enables it.
function Disable-DevEntry([string]$id) {
  $t = Read-ModsJson
  $rx = [regex]('(?s)("distribution_platform": 4,\s*"id": "' + [regex]::Escape($id) + '",[^{]*?"enabledForDlc": )\[([^\]]*)\]')
  if (-not $rx.IsMatch($t)) { throw "mods.json has no Dev entry for $id" }
  Write-ModsJson ($rx.Replace($t, '${1}[]', 1))
  Write-Host "mods.json: disabled $id for this launch"
}
function Remove-DevEntry([string]$id) {
  $t = Read-ModsJson
  $rx = [regex]('(?s)\s*\{\s*"label": \{\s*"distribution_platform": 4,\s*"id": "' + [regex]::Escape($id) + '",.*?"staticID": "[^"]*"\s*\},?')
  if (-not $rx.IsMatch($t)) { return }
  $n = $rx.Replace($t, '', 1)
  $n = [regex]::Replace($n, ',(\s*\])', '$1')   # entry was the last one: drop the dangling comma
  Write-ModsJson $n
  Write-Host "mods.json: removed $id"
}

# ---------------------------------------------------------------- this instance's game process
function Describe-Proc($p) {
  $path = '?'; $start = '?'; $title = ''
  try { $path = $p.Path } catch { }
  try { $start = $p.StartTime.ToString('yyyy-MM-dd HH:mm:ss') } catch { }
  try { $title = $p.MainWindowTitle } catch { }
  "$($p.ProcessName)#$($p.Id) started $start from $path$(if ($title) { " window '$title'" })"
}
# Background mode: a process is ours only when its command line names our run home, or its parent's does (other
# instances, of this or another repository, and the owner may run games on this PC). -Cached reuses the pid list for
# 2 s (the launch loop polls every 250 ms; the process query takes a while).
$script:ourPids = @(); $script:ourPidsAt = [datetime]::MinValue
function Get-OurBgGames([switch]$Cached) {
  if (-not $Cached -or ((Get-Date) - $script:ourPidsAt).TotalSeconds -ge 2) {
    $homes = Resolve-RunHomes (Get-GameProcs)
    $script:ourPids = @($homes.Keys | Where-Object { [string]::Equals($homes[$_], $rh, [StringComparison]::OrdinalIgnoreCase) })
    $script:ourPidsAt = Get-Date
  }
  @($script:ourPids | ForEach-Object { Get-Process -Id $_ -ErrorAction SilentlyContinue } | Where-Object { $_ -and -not $_.HasExited })
}
function Test-OurCommandLine([int]$id) {
  try { $c = (Get-CimInstance Win32_Process -Filter "ProcessId=$id" -ErrorAction Stop).CommandLine } catch { return $false }
  return ($c -and $c -match ([regex]::Escape($rh) + '(?=["\s]|$)'))
}
function Get-Game {
  if ($Background) { return (Get-OurBgGames | Sort-Object { [int]($_.MainWindowHandle -ne [IntPtr]::Zero) } -Descending | Select-Object -First 1) }
  Get-Process OxygenNotIncluded -ErrorAction SilentlyContinue | Select-Object -First 1
}
# Background: a port may since belong to another instance or another tool; only talk to it while this instance runs.
function Assert-OurGameRuns {
  if ($Background -and -not @(Get-OurBgGames).Count) { Write-Host "ERR instance '$Instance' of $repoRoot is not running (oniprobe.ps1 list shows what runs)"; exit 2 }
}
function Stop-Game {
  $p = Get-Game
  if (-not $p) { return 'not running' }
  $r = Send 'quit' 5
  $wait = $(if ($Background) { 90000 } else { 30000 })   # Moono's quit took up to ~60 s in earlier sessions
  if ($p.WaitForExit($wait)) { return "quit cleanly ($r)" }
  $p.CloseMainWindow() | Out-Null
  if ($p.WaitForExit(10000)) { return 'closed via window close' }
  if ($Background -and -not (Test-OurCommandLine $p.Id)) { return "NOT killed: $(Describe-Proc $p) does not name our run home" }
  $p | Stop-Process -Force; Start-Sleep 2
  return 'killed'
}

# ---------------------------------------------------------------- start guards: one start at a time, others, memory
# Machine-wide: two starts at once would pick the same port, count each other's memory wrong and build into the same
# folders. Held from the checks until the game process exists (its command line then identifies the instance).
$script:startLock = $null
function Enter-StartLock {
  $m = New-Object Threading.Mutex($false, 'Global\OniProbeStart')
  $got = $false
  try { $got = $m.WaitOne(0) } catch [Threading.AbandonedMutexException] { $got = $true }
  if (-not $got) {
    Write-Host 'another oniprobe start is building or launching; waiting for it (up to 15 min)...'
    try { $got = $m.WaitOne([TimeSpan]::FromMinutes(15)) } catch [Threading.AbandonedMutexException] { $got = $true }
    if (-not $got) { throw 'gave up waiting for the other oniprobe start' }
  }
  $script:startLock = $m
}
function Exit-StartLock {
  if ($script:startLock) { try { $script:startLock.ReleaseMutex() } catch { }; $script:startLock.Dispose(); $script:startLock = $null }
}
# Refuses (exit 3) when this instance already runs or a game that is not a harness instance runs (unless -AllowOthers),
# and (exit 4) when memory is short or too many harness instances run. Nothing is started or changed before.
function Assert-CanStart {
  $procs = @(Get-GameProcs)
  if ($Background) {
    $mine = @(Get-OurBgGames)
    if ($mine.Count) {
      Write-Host "refusing: instance '$Instance' of this repository is already running; nothing was started or changed:"
      $mine | ForEach-Object { Write-Host "  $(Describe-Proc $_)" }
      Write-Host "  (stop it with: oniprobe.ps1 stop -Background -Instance $Instance, or pick another -Instance)"
      exit 3
    }
  } elseif (Get-Game) {
    Write-Host 'refusing: the original player (OxygenNotIncluded) is already running; run "oniprobe.ps1 stop" first, or the owner is playing.'
    exit 3
  }
  $others = @(Get-NonHarnessGames $procs)
  if ($others.Count -and -not $AllowOthers) {
    Write-Host 'refusing: a game that is not a harness instance is running (the owner playing, or another tool); nothing was started or changed:'
    $others | ForEach-Object { Write-Host "  $(Describe-Cim $_)" }
    Write-Host '  (-AllowOthers starts anyway)'
    exit 3
  }
  $inst = @(Get-HarnessInstances $procs)
  $mem = Get-Memory; $lim = Get-MemoryLimits $mem
  $why = @()
  if ($mem.FreeGB -lt $lim.MinFreeGB) { $why += "only $($mem.FreeGB) GB of $($mem.TotalGB) GB free, $($lim.MinFreeGB) GB needed" }
  if ($inst.Count -ge $lim.MaxInstances) { $why += "$($inst.Count) harness instance(s) running, at most $($lim.MaxInstances) allowed with $($mem.TotalGB) GB" }
  if ($why.Count) {
    Write-Host "refusing to start: $($why -join '; '). Nothing was started or changed."
    Write-Host ("memory: {0} GB free of {1} GB" -f $mem.FreeGB, $mem.TotalGB)
    if ($inst.Count) { Write-Host 'harness instances running:'; $inst | ForEach-Object { Write-Host "  $(Describe-Instance $_)" } }
    else { Write-Host 'harness instances running: none' }
    Write-Host 'override: -MinFreeGB <n> and -MaxInstances <n> (or the ONIPROBE_MIN_FREE_GB / ONIPROBE_MAX_INSTANCES environment variables), or stop an instance first.'
    exit 4
  }
  Write-Host ("memory: {0} GB free of {1} GB; harness instances running: {2} (max {3})" -f $mem.FreeGB, $mem.TotalGB, $inst.Count, $lim.MaxInstances)
}
function Find-FreePort {
  $used = @{}
  try { foreach ($e in [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners()) { $used[$e.Port] = $true } } catch { }
  foreach ($i in Get-HarnessInstances) { if ($i.Port -match '^\d+$') { $used[[int]$i.Port] = $true } }
  for ($p = $bgPort0; $p -lt $bgPort0 + 200; $p++) { if (-not $used.ContainsKey($p)) { return $p } }
  throw "no free port from $bgPort0 to $($bgPort0 + 199)"
}

# ---------------------------------------------------------------- builds
# Each instance builds OniProbe and its tests into its own folder (several instances and repositories share this toolbox).
# Paths end in '/': a quoted argument ending in '\"' would escape the quote, and MSBuild adds no slash to a global property.
function Build-Probe {
  dotnet build "$harness\OniProbe\OniProbe.csproj" -c Release -nologo -v q -p:Deploy=true "-p:OniUserDir=$doc" "-p:ModRepo=$repoRoot" `
    "-p:BaseIntermediateOutputPath=$buildDir\probe\obj/" "-p:OutputPath=$buildDir\probe\bin/" | Out-Host
  if ($LASTEXITCODE -ne 0) { throw "$probeId build failed" }
}
function Build-Mod([string]$userDir) {
  if (-not $modProj -or -not (Test-Path -LiteralPath $modProj)) { throw "oniprobe.json: project '$($cfg.project)' not found in $repoRoot" }
  $a = @($modProj, '-c', 'Release', '-nologo', '-v', 'q', '-p:Deploy=true')
  if ($userDir) { $a += "-p:OniUserDir=$userDir" }
  dotnet build @a | Out-Host
  if ($LASTEXITCODE -ne 0) { throw "$modId build failed" }
}

# ---------------------------------------------------------------- background mode helpers
if ($Background -and -not ('OniProbeBgWin' -as [type])) {
  Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class OniProbeBgWin {
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  public static uint ForegroundPid() { uint p; GetWindowThreadProcessId(GetForegroundWindow(), out p); return p; }
  // Behind every other window, without activating it or moving the focus (SWP_NOSIZE|SWP_NOMOVE|SWP_NOACTIVATE).
  public static bool SendToBack(IntPtr h) { return SetWindowPos(h, new IntPtr(1), 0, 0, 0, 0, 0x13); }
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  // SW_MINIMIZE: Windows activates the next window, which undoes a focus grab without any input. Moono keeps rendering
  // minimised (measured: 56 fps, screen size kept, in-process screenshots fine).
  public static bool Minimize(IntPtr h) { return ShowWindow(h, 6); }
}
'@
}
# The game's install folder: ONIPROBE_GAME_DIR, else the Steam library that holds it.
function Find-GameDir {
  if ($env:ONIPROBE_GAME_DIR) { return $env:ONIPROBE_GAME_DIR }
  $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
  if (-not $steam) { throw 'Oxygen Not Included not found: set ONIPROBE_GAME_DIR to its install folder' }
  $libraries = @($steam)
  $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
  if (Test-Path -LiteralPath $vdf) {
    foreach ($m in [regex]::Matches([IO.File]::ReadAllText($vdf), '"path"\s+"([^"]+)"')) { $libraries += $m.Groups[1].Value.Replace('\\', '\') }
  }
  foreach ($l in $libraries) {
    $dir = Join-Path $l 'steamapps\common\OxygenNotIncluded'
    if (Test-Path -LiteralPath (Join-Path $dir 'OxygenNotIncluded_Data')) { return $dir }
  }
  throw 'Oxygen Not Included not found in the Steam libraries: set ONIPROBE_GAME_DIR to its install folder'
}
function FH([string]$p) { if (Test-Path -LiteralPath $p) { (Get-FileHash -LiteralPath $p).Hash } else { 'ABSENT' } }
function Listing([string]$tag, [string]$dir) {
  if (-not (Test-Path -LiteralPath $dir)) { return @("$tag ($dir absent)") }
  @(Get-ChildItem -LiteralPath $dir -File -Recurse -Force -ErrorAction SilentlyContinue | Sort-Object FullName |
      ForEach-Object { "$tag $($_.FullName.Substring($dir.Length))|$($_.Length)|$($_.LastWriteTimeUtc.Ticks)" })
}
# The owner's profile as far as a session could touch it; compared before/after a background session.
function Get-OwnerState {
  $r = @()
  foreach ($f in "$ownerDoc\mods\mods.json", "$ownerDoc\kplayerprefs.yaml", "$ownerDoc\mods\config\$modId\config.json") { $r += "FILE $f $(FH $f)" }
  $r += Listing 'CFG' "$ownerDoc\mods\config"
  $r += Listing 'SAVE' "$ownerDoc\save_files"
  $r += Listing 'CLOUD' "$ownerDoc\cloud_save_files"
  $r += Listing 'RC' "$ownerDoc\RetiredColonies"
  $r += Listing 'DEV' "$ownerDoc\mods\Dev"
  $r += Listing 'LL' $ownerLL
  $r += Listing 'TMPPROBE' $autoDirFg
  $r += Listing 'TMPKLEI' (Join-Path ([IO.Path]::GetTempPath()) 'Klei')
  return $r
}
# Extra mods of this session (start -ExtraMods), from the state file: Name (staticID) and Dll.
function Get-ExtraMods {
  $f = "$state\extramods.txt"
  if (-not (Test-Path $f)) { return @() }
  return @(Get-Content $f | Where-Object { $_ -match '\|' } | ForEach-Object { $p = $_.Split('|'); [pscustomobject]@{ Name = $p[0]; Dll = $p[1] } })
}
function Write-BgModsJson {
  # Exactly our Dev mods (OniProbe first, so it loads before the mod under test). Enabled in both game modes.
  $both = "`n        `"`",`n        `"$dlcKey`"`n      "
  $modDlc = $(if ($WithoutMod) { '' } else { $both })
  $entry = {
    param($id, $title, $static, $dlcs)
    "    {`n      `"label`": {`n        `"distribution_platform`": 4,`n        `"id`": `"$id`",`n        `"title`": `"$(Esc-Json $title)`",`n        `"version`": 1`n      },`n      `"status`": 1,`n      `"enabled`": false,`n      `"enabledForDlc`": [$dlcs],`n      `"crash_count`": 0,`n      `"reinstall_path`": null,`n      `"staticID`": `"$static`"`n    }"
  }
  $t = "{`n  `"version`": 1,`n  `"mods`": [`n" + (& $entry $probeId $probeTitle $probeId $both) + ",`n" + (& $entry $modId $modTitle $modId $modDlc)
  foreach ($x in (Get-ExtraMods)) { $t += ",`n" + (& $entry $x.Name $x.Name $x.Name $both) }
  $t += "`n  ]`n}"
  Write-ModsJson $t
}
# kplayerprefs.yaml of the run home: no intro video, no patch notes, sound off, window size, game mode.
function Write-BgPlayerPrefs {
  $short = 'intro\Spaced_Out_Intro'; $notes = '9'
  $own = "$ownerDoc\kplayerprefs.yaml"
  if (Test-Path $own) {
    $o = [IO.File]::ReadAllText($own)   # read only
    $m = [regex]::Match($o, '(?m)^\s*PlayShortOnLaunch:\s*(.+?)\s*$'); if ($m.Success) { $short = $m.Groups[1].Value }
    $m = [regex]::Match($o, '(?m)^\s*PatchNotesVersion:\s*(\d+)\s*$'); if ($m.Success) { $notes = $m.Groups[1].Value }
  }
  $so = $(if ($BaseGame) { 0 } else { 1 })
  # A windowed size larger than the work area makes Moono maximise the window when the game applies its resolution at
  # boot (GlfwPlatform.SetResolution -> ShowWindow(SW_MAXIMIZE)), which restores and activates it: a ~3 s
  # focus grab while loading. Such sizes run as a fullscreen window instead (moved without
  # activation); sizes that fit stay windowed.
  Add-Type -AssemblyName System.Windows.Forms
  $wa = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
  $fs = $(if ($Width -ge $wa.Width -or $Height -ge $wa.Height - 40) { 1 } else { 0 })
  $y = "strings:`n  PlayShortOnLaunch: $short`nints:`n  EXPANSION1_ID.ENABLED: $so`n  PatchNotesVersion: $notes`n  ResolutionWidth: $Width`n  ResolutionHeight: $Height`n  FullScreen: $fs`n  LoadScreenCloudTutorialTimes: 5`n  MuteOnFocusLost: 1`nfloats:`n  Volume_Master: 0`n  Volume_SFX: 0`n  Volume_Music: 0`n  Volume_Ambience: 0`n  Volume_UI: 0`n"
  [IO.File]::WriteAllText("$doc\kplayerprefs.yaml", $y)
}
# OniProbe's settings ("key=value" lines). It never names the mod itself: log tag, feature registry and test save
# folder come from here. Written only when changed.
function Write-ProbeSettings([string]$file, [string]$stateDir) {
  $t = ''
  if ($stateDir) { $t += "state=$stateDir`n" }
  $t += "port=$Port`nlogTag=$logTag`nfeatureRegistry=$featReg`ntestSaves=$testSaves`n"
  # Background: OniProbe's focus guard (hands the desktop focus back whenever the game takes it), off with -KeepOnTop.
  $t += "focusGuard=$(if ($KeepOnTop) { 0 } else { 1 })`nminimise=$(if ($NoMinimize) { 0 } else { 1 })`n"
  if (-not (Test-Path -LiteralPath $file) -or [IO.File]::ReadAllText($file) -ne $t) { [IO.File]::WriteAllText($file, $t) }
}
function Report-BgEnd {
  $left = @(Get-OurBgGames)
  if ($left.Count) { Write-Host "WARNING processes of instance '$Instance' still running:"; $left | ForEach-Object { Write-Host "  $(Describe-Proc $_)" } }
  else { Write-Host "no process of instance '$Instance' left" }
  $ourIds = @($left | ForEach-Object { $_.Id })
  $others = @(Get-GameProcs | Where-Object { $ourIds -notcontains [int]$_.ProcessId })
  if ($others.Count) { Write-Host "other game processes still running (other instances or the owner; left alone): $($others.Count)" }
  if (Test-Path "$state\owner-before.txt") {
    $c = @(Compare-Object (Get-Content "$state\owner-before.txt") (Get-OwnerState) | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" })
    Write-Host "owner profile before/after this session: $($c.Count) difference(s)$(if ($c.Count) { ' (if the owner played meanwhile, they may be his; %TEMP%\Klei is shared with other instances)' })"
    $c | Select-Object -First 20 | ForEach-Object { Write-Host "  $_" }
    $c | Set-Content "$state\owner-diff.txt" -Encoding utf8
  }
  if (Test-Path $log) {
    $e = @(Select-String -Path $log -Pattern 'Exception|\[ERROR\]|access violation' -ErrorAction SilentlyContinue)
    Write-Host "Player.log: $log ($((Get-Item $log).Length) B, $($e.Count) error/exception lines)"
  } else { Write-Host "Player.log not found at $log" }
}
function Show-LogTail([datetime]$after) {
  if (-not (Test-Path $log)) { Write-Host 'Player.log missing'; return }
  Write-Host '--- relevant Player.log lines ---'
  Select-String -Path $log -Pattern ('\[OniProbe\]|\[' + [regex]::Escape($logTag) + '\].*(warn|fail|broken|error)|\[ERROR\]|Exception|Failed to load mod|crash|restart') |
    Select-Object -Last 40 | ForEach-Object { $_.Line }
}

# ---------------------------------------------------------------- test assemblies
# Compiles test sources (and TestKit, TestLab, the testKit files; with -Acceptance the Gherkin runner and common steps
# too) against the DLLs deployed for this session (the run home's in background mode) and the session's extra mods,
# into a uniquely named DLL; returns its path. The 40 newest are kept.
function Build-TestDll([string]$stem, [string[]]$files, [switch]$Acceptance) {
  $probeDll = "$devDir\$probeId\$probeId.dll"; $modDll = "$devDir\$modId\$modId.dll"
  foreach ($d in $probeDll, $modDll) { if (-not (Test-Path $d)) { throw "$d missing (run oniprobe.ps1 start first)" } }
  foreach ($f in $testKit) { if (-not (Test-Path -LiteralPath $f)) { throw "oniprobe.json testKit file not found: $f" } }
  $asm = "OniTest_${stem}_$(Get-Date -Format 'MMddHHmmssfff')"
  $tbBin = "$buildDir\tests\bin"
  $tb = Get-Date
  $bArgs = @("$harness\tests\TestBuild.csproj", '-c', 'Release', '-nologo', '-v', 'q', "-p:TestAsm=$asm",
    "-p:ModName=$modId", "-p:ModDll=$modDll", "-p:OniProbeDll=$probeDll", "-p:ModRepo=$repoRoot",
    "-p:TestOut=$tbBin/", "-p:BaseIntermediateOutputPath=$buildDir\tests\obj/")
  # %3B: a ';' would end the -p value.
  if ($Acceptance) { $bArgs += '-p:Acceptance=true'; if ($files.Count) { $bArgs += "-p:AcceptanceFiles=$($files -join '%3B')" } }
  elseif ($files.Count) { $bArgs += "-p:TestFile=$($files[0])" }
  if ($testKit.Count) { $bArgs += "-p:TestKitFiles=$($testKit -join '%3B')" }
  $extra = @(Get-ExtraMods)
  if ($extra.Count) { $bArgs += "-p:ExtraRefs=$(($extra | ForEach-Object { $_.Dll }) -join '%3B')"; $bArgs += "-p:ExtraNames=$(($extra | ForEach-Object { $_.Name }) -join '%3B')" }
  $out = dotnet build @bArgs 2>&1
  if ($LASTEXITCODE -ne 0) { $out | Where-Object { $_ -match 'error' } | Select-Object -Unique | Out-Host; Write-Host 'BUILD FAILED'; exit 1 }
  $dll = "$tbBin\$asm.dll"
  if (-not (Test-Path $dll)) { throw "build produced no $dll" }
  Write-Host ("compiled $asm in {0:F1} s" -f ((Get-Date) - $tb).TotalSeconds)
  Get-ChildItem $tbBin -Filter 'OniTest_*' | Sort-Object LastWriteTime -Descending | Select-Object -Skip 40 | Remove-Item -Force -ErrorAction SilentlyContinue
  return $dll
}

# ---------------------------------------------------------------- log
function Read-NewLog([long]$from) {
  $fs = [IO.File]::Open($log, 'Open', 'Read', 'ReadWrite')
  try {
    if ($from -gt $fs.Length) { $from = 0 }
    $fs.Seek($from, 'Begin') | Out-Null
    $sr = New-Object IO.StreamReader($fs)
    $text = $sr.ReadToEnd()
    return @{ text = $text; end = $fs.Length }
  } finally { $fs.Dispose() }
}
$logRx = '\[' + [regex]::Escape($logTag) + '\]|\[OniProbe\]|\[ERROR\]|Exception|Assert'

switch ($Action) {
  'send' {
    if (-not $Arg1) { throw 'usage: oniprobe.ps1 send "<command>"' }
    Assert-OurGameRuns
    $cmd = $Arg1
    if ($cmd -match '^screenshot' -and $cmd -notmatch '[?&]path=') {
      $p = "$outDir\shot-$(Get-Date -Format 'HHmmss-fff').png"
      if ($cmd.Contains('?')) { $cmd += "&path=$p" } else { $cmd += "?path=$p" }
    }
    $to = $TimeoutSec; if ($to -le 0) { $to = 60; if ($cmd -match '^(run|input|click|key|hover)') { $to = 330 } }
    $r = Send $cmd $to
    if ($null -eq $r) {
      if (-not (Get-Game)) { Write-Host 'ERR game is not running'; exit 2 }
      Write-Host "ERR no reply from $base within $to s (harness not loaded, or the main thread is busy)"; exit 2
    }
    $r
    if ($r -match '^ERR') { exit 1 }
    break
  }

  'start' {
    if ($Background) {
      # ---- background start: Moono, --no-focus, isolated run home; the owner's profile is never written ----
      Enter-StartLock
      try {
        Assert-CanStart
        if (-not (Test-Path $moonoExePath)) { throw "Moono player not found: $moonoExePath. The toolbox needs Moono: subscribe to Moono on the Oxygen Not Included Steam Workshop and start it once (its launcher installs the player), or pass -MoonoExe <OniMoono.exe>" }
        $saveName = $(if ($Save) { [IO.Path]::GetFileName($Save) } else { '' })
        if ($Save -and [IO.Path]::IsPathRooted($Save)) {
          $full = [IO.Path]::GetFullPath($Save)
          if (-not ($full.StartsWith($ownerTestDir + '\', [StringComparison]::OrdinalIgnoreCase) -or $full.StartsWith($testDir + '\', [StringComparison]::OrdinalIgnoreCase))) {
            throw "refusing: only saves from save_files\$testSaves may be loaded (got $full)"
          }
        }
        if (-not $portGiven) { Set-Base (Find-FreePort) }
        "$Port" | Set-Content "$state\port.txt"
        Write-Host "instance '$Instance' of $repoRoot, port $Port"
        $t0 = Get-Date
        New-Item -ItemType Directory -Force $rh, $devDir, $testDir, $probeDir | Out-Null
        Get-OwnerState | Set-Content "$state\owner-before.txt" -Encoding utf8
        # Test saves: copies of the owner's test save folder only (read from there, never written). Saves a test wrote in the
        # run home stay unless -FreshSaves (mirror).
        if (Test-Path $ownerTestDir) {
          $rcArgs = @($ownerTestDir, $testDir, '/E', '/R:1', '/W:1', '/NFL', '/NDL', '/NJH', '/NJS'); if ($FreshSaves) { $rcArgs[2] = '/MIR' }
          robocopy @rcArgs | Out-Null
          if ($LASTEXITCODE -ge 8) { throw "copying the test saves failed (robocopy $LASTEXITCODE)" }
        }
        if (-not $saveName) { $saveName = Get-DefaultSave $testDir }
        $savePath = $(if ($saveName) { Join-Path $testDir $saveName } else { '' })
        if (-not $MainMenu -and -not ($savePath -and (Test-Path -LiteralPath $savePath))) {
          throw "no save to load in the run home's $testDir (put test saves in $ownerTestDir, pass -Save, or use -MainMenu)"
        }
        if (-not $NoBuild) {
          Build-Mod $doc
          Build-Probe
          Write-Host ("built and deployed into the run home in {0:F0} s" -f ((Get-Date) - $t0).TotalSeconds)
        }
        $extraLines = @()
        foreach ($proj in $ExtraMods) {
          $projPath = (Resolve-Path $proj).Path
          $name = [IO.Path]::GetFileNameWithoutExtension($projPath)
          if (-not $NoBuild) {
            dotnet build $projPath -c Release -nologo -v q -p:Deploy=true "-p:OniUserDir=$doc" | Out-Host
            if ($LASTEXITCODE -ne 0) { throw "$name build failed" }
          }
          if (-not (Test-Path "$devDir\$name\$name.dll")) { throw "$devDir\$name\$name.dll missing (run without -NoBuild)" }
          $extraLines += "$name|$devDir\$name\$name.dll"
        }
        Set-Content "$state\extramods.txt" $extraLines -Encoding utf8
        foreach ($m in $modId, $probeId) { if (-not (Test-Path "$devDir\$m\$m.dll")) { throw "$devDir\$m\$m.dll missing (run without -NoBuild; the mod's -p:Deploy=true must copy it into `$(OniUserDir)\mods\Dev\$m)" } }
        Write-BgModsJson
        Write-BgPlayerPrefs
        # The marker OniProbe looks for in the game's user folder: only ever written inside the run home.
        Write-ProbeSettings "$doc\oniprobe-background.cfg" $probeDir
        '0' | Set-Content "$state\log.pos"
        $mArgs = @('--run-home', $rh, '--no-focus', '--splash', 'none', '--log-paths', 'full', '--crash-dialog', 'off',
          '--no-tweaks-menu', '-screen-width', "$Width", '-screen-height', "$Height", '-window-mode', $WindowMode)
        if ($Headless) { $mArgs += '--headless' } else { $mArgs += @('--renderer', 'vulkan') }
        if ($MaxFps -gt 0) { $mArgs += @('--max-frame-rate', "$MaxFps") }
        if ($LockInput) { $mArgs += '--background' }
        if ($GameTweak -ne 'default') { $mArgs += @('--game-tweak', $GameTweak) }
        if ($VSyncOff) { $mArgs += @('--vsync-count', '0') }
        # Steam lets one device play at a time: a test game signed in as the player would disconnect the player's own
        # game (a Steam Deck). The stand-in answers for Steam; Moono takes it only in a test run (ONI_HOST_NO_DIALOG=1,
        # which also keeps its dialogs and launcher away).
        $gameEnv = @()
        if (-not $RealSteam) {
          $standIn = & "$harness\SteamStandIn\build.ps1" -GameDir (Find-GameDir) | Select-Object -Last 1
          $mArgs += @('--native-override', "steam_api64=$standIn")
          $gameEnv = @(Get-ChildItem env: | ForEach-Object { "$($_.Name)=$($_.Value)" }) + 'ONI_HOST_NO_DIALOG=1'
          Write-Host "Steam: offline stand-in ($standIn); -RealSteam signs the test game into Steam"
        }
        if ($MoonoArgs.Count) { $mArgs += $MoonoArgs }
        $argStr = ($mArgs | ForEach-Object { if ($_ -match '\s') { "`"$_`"" } else { $_ } }) -join ' '
        $ready = $false; $reply = ''; $launch = Get-Date
        for ($attempt = 1; $attempt -le 3 -and -not $ready; $attempt++) {
          if ($MainMenu) { Remove-Item "$probeDir\autoload.txt" -Force -ErrorAction SilentlyContinue }
          else { [IO.File]::WriteAllText("$probeDir\autoload.txt", $savePath.Replace('\', '/')) }
          $fgBefore = [OniProbeBgWin]::ForegroundPid()
          $launch = Get-Date
          Write-Host "attempt ${attempt}: $moonoExePath $argStr"
          # Started through WMI, not as our child: Windows lets a process take the foreground when the foreground process
          # (our terminal) started it, and --no-focus alone did not hold while loading. A process whose creator is
          # WmiPrvSE has no such right, so any activation becomes a taskbar flash. SW_SHOWMINNOACTIVE as well.
          $launched = $false
          try {
            $siProps = @{ ShowWindow = [uint16]7 }
            # A process WMI creates does not inherit ours: the whole environment is passed, with the test-run marker.
            if ($gameEnv.Count) { $siProps.EnvironmentVariables = [string[]]$gameEnv }
            $si = New-CimInstance -ClassName Win32_ProcessStartup -ClientOnly -Property $siProps
            $cr = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{
              CommandLine = "`"$moonoExePath`" $argStr"; CurrentDirectory = $moonoDir; ProcessStartupInformation = $si }
            if ($cr.ReturnValue -eq 0) { $launched = $true; Write-Host "started through WMI (no foreground right), pid $($cr.ProcessId)" }
            else { Write-Host "WMI start failed ($($cr.ReturnValue)); falling back to Start-Process" }
          } catch { Write-Host "WMI start failed ($($_.Exception.Message)); falling back to Start-Process" }
          if (-not $launched) {
            if ($gameEnv.Count) { $env:ONI_HOST_NO_DIALOG = '1' }
            try { Start-Process $moonoExePath -ArgumentList $argStr -WorkingDirectory $moonoDir | Out-Null }
            finally { if ($gameEnv.Count) { Remove-Item Env:ONI_HOST_NO_DIALOG -ErrorAction SilentlyContinue } }
          }
          # The process exists and names our run home: the next start can count it, and sees its port.
          Exit-StartLock
          $limit = $TimeoutSec; if ($limit -le 0) { $limit = 420 }
          $deadline = $launch.AddSeconds($limit); $restart = $false; $menuSince = $null; $seenProc = $false
          $backed = @{}; $fgN = 0; $fgGame = 0
          while ((Get-Date) -lt $deadline) {
            # Window checks every 250 ms (status every 3 s): a new window is sent back and minimised at once, and a window
            # found in front is minimised again (Windows then activates the next one).
            for ($tick = 0; $tick -lt 12; $tick++) {
              Start-Sleep -Milliseconds 250
              $ps = @(Get-OurBgGames -Cached)
              if ($ps.Count) { $seenProc = $true }
              elseif ($seenProc -or ((Get-Date) - $launch).TotalSeconds -gt 90) { Write-Host 'game process exited / never started'; Show-LogTail $launch; throw 'game exited before the colony was ready' }
              $fp = [OniProbeBgWin]::ForegroundPid(); $front = [bool]($ps | Where-Object { $_.Id -eq $fp })
              $fgN++; if ($front) { $fgGame++ }
              foreach ($p in $ps) {
                try { if ($p.PriorityClass -ne $Priority) { $p.PriorityClass = $Priority } } catch { }
                $h = $p.MainWindowHandle
                if ($KeepOnTop -or $h -eq [IntPtr]::Zero) { continue }
                if (-not $backed.ContainsKey("$h")) { $backed["$h"] = [OniProbeBgWin]::SendToBack($h); if (-not $NoMinimize) { [OniProbeBgWin]::Minimize($h) | Out-Null } }
                elseif ($front -and $p.Id -eq $fp) { if ($NoMinimize) { [OniProbeBgWin]::SendToBack($h) | Out-Null } else { [OniProbeBgWin]::Minimize($h) | Out-Null } }
              }
            }
            $reply = Send 'status' 3
            if ($reply) {
              if ($reply -match 'state=colony ready=True') { $ready = $true; break }
              if ($reply -match 'state=main_menu') {
                if ($MainMenu) { if (-not $menuSince) { $menuSince = Get-Date } elseif (((Get-Date) - $menuSince).TotalSeconds -ge 6) { $ready = $true; break }; continue }
                if (-not $menuSince) { $menuSince = Get-Date }
                elseif (((Get-Date) - $menuSince).TotalSeconds -gt 60) {
                  Write-Host "stuck at the main menu (auto-load did not happen):`n$reply"; Show-LogTail $launch
                  throw "colony did not load; game left running at the main menu (use oniprobe.ps1 stop -Background -Instance $Instance)"
                }
              }
              continue
            }
            if (((Get-Date) - $launch).TotalSeconds -gt 40) {
              $need = $(if ($BaseGame) { '' } else { $dlcKey })
              $ours = @($probeId); if (-not $WithoutMod) { $ours += $modId }
              $ours += @(Get-ExtraMods | ForEach-Object { $_.Name })
              $reset = $ours | Where-Object { $e = Get-Entry $_; -not $e -or -not (@($e.enabledForDlc) -contains $need) }
              if ($reset) { Write-Host "game reset enabledForDlc of: $($reset -join ', '); restarting"; $restart = $true; break }
            }
          }
          if ($ready) { break }
          if (-not $restart) {
            Write-Host "not ready after $limit s. Last status:`n$reply"; Show-LogTail $launch
            throw "colony not ready in time; game left running (use oniprobe.ps1 stop -Background -Instance $Instance)"
          }
          Write-Host (Stop-Game)
          Write-BgModsJson
        }
        if (-not $ready) { throw 'gave up after 3 launches' }
        if (-not $KeepOnTop) {
          # --no-focus did not always hold (the window took the foreground while loading in early sessions).
          foreach ($p in Get-OurBgGames) { if ($p.MainWindowHandle -ne [IntPtr]::Zero) { if ($NoMinimize) { [OniProbeBgWin]::SendToBack($p.MainWindowHandle) | Out-Null } else { [OniProbeBgWin]::Minimize($p.MainWindowHandle) | Out-Null } } }
          Start-Sleep -Milliseconds 500
          $fp = [OniProbeBgWin]::ForegroundPid()
          Write-Host ("window $(if ($NoMinimize) { 'sent to the back' } else { 'minimised' }); foreground now pid {0}{1}" -f $fp, $(if (Get-OurBgGames | Where-Object { $_.Id -eq $fp }) { ' (STILL THE GAME)' } else { '' }))
        }
        Write-Host ("{2} ready {0:F0} s after launch ({1:F0} s including build); foreground was the game's in {3} of {4} checks (pid in front before launch: {5}); windows sent to the back: {6}" -f `
            ((Get-Date) - $launch).TotalSeconds, ((Get-Date) - $t0).TotalSeconds, $(if ($MainMenu) { 'main menu' } else { 'colony' }), $fgGame, $fgN, $fgBefore, $backed.Count)
        if (-not $KeepDialogs -and $reply -notmatch 'dialogs: none') { Write-Host (Send 'dialogs/close' 10) }
        Send 'status' 10
      } finally { Exit-StartLock }
      break
    }
    # ---- foreground start: the original player through Steam, in the owner's profile ----
    Enter-StartLock
    try {
      Assert-CanStart
      if (-not $Save) {
        $dn = Get-DefaultSave $testDir
        if (-not $dn) { throw "no save in $testDir (put test saves there or pass -Save)" }
        $Save = Join-Path $testDir $dn
      }
      $Save = [IO.Path]::GetFullPath($Save)
      if (-not $Save.StartsWith($testDir + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "refusing: only saves under $testDir may be loaded (got $Save)" }
      if (-not (Test-Path $Save)) { throw "save not found: $Save" }
      $t0 = Get-Date
      if (-not $NoBuild) {
        Build-Mod ''
        Build-Probe
        Write-Host ("built and deployed in {0:F0} s" -f ((Get-Date) - $t0).TotalSeconds)
      }
      foreach ($m in $modId, $probeId) { if (-not (Test-Path "$devDir\$m\$m.dll")) { throw "$devDir\$m\$m.dll missing (run without -NoBuild)" } }
      if (-not (Get-Entry $modId)) { Add-DevEntry $modId $modTitle $modId }
      Add-DevEntry $probeId $probeTitle $probeId
      if ($WithoutMod) { Disable-DevEntry $modId } else { Enable-DevEntry $modId | Out-Null }
      Enable-DevEntry $probeId | Out-Null
      $ours = @($probeId); if (-not $WithoutMod) { $ours = @($modId, $probeId) }
      New-Item -ItemType Directory -Force $autoDirFg | Out-Null
      Write-ProbeSettings "$autoDirFg\oniprobe.cfg" ''
      '0' | Set-Content "$state\log.pos"
      $ready = $false; $reply = ''
      for ($attempt = 1; $attempt -le 3 -and -not $ready; $attempt++) {
        if ($MainMenu) { Remove-Item "$autoDirFg\autoload.txt" -Force -ErrorAction SilentlyContinue }
        else { [IO.File]::WriteAllText("$autoDirFg\autoload.txt", $Save.Replace('\', '/')) }
        $launch = Get-Date
        Start-Process 'steam://rungameid/457140'
        Exit-StartLock
        Write-Host "attempt ${attempt}: launched via Steam, waiting for the colony..."
        $limit = $TimeoutSec; if ($limit -le 0) { $limit = 300 }
        $deadline = $launch.AddSeconds($limit); $restart = $false; $menuSince = $null; $seenProc = $false
        while ((Get-Date) -lt $deadline) {
          Start-Sleep 3
          $p = Get-Game
          if ($p) { $seenProc = $true }
          elseif ($seenProc -or ((Get-Date) - $launch).TotalSeconds -gt 60) { Write-Host 'game process exited / never started'; Show-LogTail $launch; throw 'game exited before the colony was ready' }
          $reply = Send 'status' 3
          if ($reply) {
            if ($reply -match 'state=colony ready=True') { $ready = $true; break }
            if ($reply -match 'state=main_menu') {
              # -MainMenu: ready once the menu has answered for a few seconds (mods loaded, menu built).
              if ($MainMenu) { if (-not $menuSince) { $menuSince = Get-Date } elseif (((Get-Date) - $menuSince).TotalSeconds -ge 6) { $ready = $true; break }; continue }
              if (-not $menuSince) { $menuSince = Get-Date }
              elseif (((Get-Date) - $menuSince).TotalSeconds -gt 40) {
                Write-Host "stuck at the main menu (auto-load did not happen):`n$reply"; Show-LogTail $launch
                throw 'colony did not load; game left running at the main menu (use oniprobe.ps1 stop)'
              }
            }
            continue
          }
          # No server yet. If the game reset a Dev mod's entry (files changed), OniProbe or the mod will not load this run.
          if (((Get-Date) - $launch).TotalSeconds -gt 25) {
            $reset = $ours | Where-Object { $e = Get-Entry $_; -not ($e.enabledForDlc -contains $dlcKey) }
            if ($reset) { Write-Host "game reset enabledForDlc of: $($reset -join ', '); restarting"; $restart = $true; break }
          }
        }
        if ($ready) { break }
        if (-not $restart) {
          Write-Host "not ready after $limit s. Last status:`n$reply"; Show-LogTail $launch
          throw 'colony not ready in time; game left running (use oniprobe.ps1 stop)'
        }
        Write-Host (Stop-Game)
        foreach ($m in $ours) { Enable-DevEntry $m | Out-Null }
      }
      if (-not $ready) { throw 'gave up after 3 launches' }
      $secs = ((Get-Date) - $launch).TotalSeconds
      Write-Host ("{2} ready {0:F0} s after launch ({1:F0} s including build)" -f $secs, ((Get-Date) - $t0).TotalSeconds, $(if ($MainMenu) { 'main menu' } else { 'colony' }))
      if (-not $KeepDialogs -and $reply -notmatch 'dialogs: none') { Write-Host (Send 'dialogs/close' 10) }
      Send 'status' 10
    } finally { Exit-StartLock }
    break
  }

  'test' {
    if (-not $Arg1) { throw 'usage: oniprobe.ps1 test <file.cs> [Type.Method] [arg]' }
    $file = (Resolve-Path $Arg1).Path
    $src = [IO.File]::ReadAllText($file)
    $type = ''; $method = 'Run'
    if ($Arg2) {
      $k = $Arg2.LastIndexOf('.')
      if ($k -gt 0) { $type = $Arg2.Substring(0, $k); $method = $Arg2.Substring($k + 1) } else { $type = $Arg2 }
    } else {
      $mt = [regex]::Match($src, 'public\s+static\s+class\s+(\w+)')
      if (-not $mt.Success) { throw "no 'public static class' in $file; pass Type.Method" }
      $type = $mt.Groups[1].Value
      $ns = [regex]::Match($src, 'namespace\s+([\w\.]+)')
      if ($ns.Success) { $type = $ns.Groups[1].Value + '.' + $type }
    }
    $stem = [regex]::Replace([IO.Path]::GetFileNameWithoutExtension($file), '[^A-Za-z0-9_]', '_')
    $dll = Build-TestDll $stem @($file)
    $to = $TimeoutSec; if ($to -le 0) { $to = 120 }
    if ($to -gt 320) { $to = 320 }
    Assert-OurGameRuns
    $r = Send "run?dll=$dll&type=$type&method=$method&arg=$Arg3&timeout=$to" ($to + 15)
    if ($null -eq $r) { Write-Host "ERR no reply from $base (game not running or main thread blocked)"; exit 2 }
    $r
    if ($r -match 'RESULT PASS' -and $r -notmatch 'RESULT FAIL') { exit 0 }
    if ($r -match 'RESULT FAIL|EXCEPTION|TIMEOUT|^ERR') { exit 1 }
    exit 0
  }

  'accept' {
    # Acceptance run (ACCEPTANCE.md): the Gherkin features of the mod's acceptance folder, or those named in Arg1
    # (files or folders, comma-separated), each scenario in its launch (tags @base-game, @save:<file>, @without-mod),
    # a failure run again once (flaky when it then passes), a passing scenario with @option: tags run again with
    # those options off (it must fail then). Report in .oniprobe\<instance>\acceptance\<time>\report.md, one result
    # record per feature in the acceptance folder's results\.
    if (-not $Background) { throw 'accept runs in the background only: add -Background' }
    $accRel = $(if ($cfg.acceptance) { [string]$cfg.acceptance } else { 'tests/acceptance' })
    $accDir = Join-Path $repoRoot $accRel
    if (-not (Test-Path -LiteralPath $accDir)) { throw "no acceptance folder $accDir (oniprobe.json acceptance)" }
    $featureFiles = @()
    if ($Arg1) {
      foreach ($p in ($Arg1 -split ',')) {
        $full = (Resolve-Path $p.Trim()).Path
        if (Test-Path -LiteralPath $full -PathType Container) { $featureFiles += @(Get-ChildItem -LiteralPath $full -Recurse -Filter '*.feature' | ForEach-Object { $_.FullName }) }
        else { $featureFiles += $full }
      }
    } else { $featureFiles = @(Get-ChildItem -LiteralPath $accDir -Recurse -Filter '*.feature' | ForEach-Object { $_.FullName }) }
    if (-not $featureFiles.Count) { throw "no .feature files in $accDir" }
    $stepFiles = @(Get-ChildItem -LiteralPath $accDir -Recurse -Filter '*.cs' | Where-Object { $_.FullName -notmatch '\\(obj|bin|results)\\' } | ForEach-Object { $_.FullName })
    $runDir = "$instDir\acceptance\$(Get-Date -Format 'yyyy-MM-dd_HHmmss')"
    New-Item -ItemType Directory -Force $runDir | Out-Null
    $psExe = (Get-Process -Id $PID).Path
    function Invoke-Self([string[]]$a) {
      $all = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $PSCommandPath) + $a + @('-Background', '-Instance', $Instance, '-Repo', $repoRoot)
      & $psExe @all | Out-Host
      $code = $LASTEXITCODE
      if (Test-Path "$state\port.txt") { Set-Base ([int](Get-Content "$state\port.txt" | Select-Object -First 1)) }
      return $code
    }
    function Get-LaunchKey([string[]]$tags) {
      $k = @()
      foreach ($t in $tags) { if ($t -eq 'base-game' -or $t -eq 'without-mod' -or $t -like 'save:*') { $k += $t } }
      if (-not $k.Count) { return 'default' }
      return (($k | Sort-Object) -join ' ')
    }
    function Start-Launch([string]$key) {
      $a = @('start', '-NoBuild')
      foreach ($t in ($key -split ' ')) {
        if ($t -eq 'base-game') { $a += '-BaseGame'; if ($cfg.acceptanceBaseGameSave -and $key -notmatch 'save:') { $a += @('-Save', [string]$cfg.acceptanceBaseGameSave) } }
        elseif ($t -eq 'without-mod') { $a += '-WithoutMod' }
        elseif ($t -like 'save:*') { $a += @('-Save', $t.Substring(5)) }
      }
      if (@(Get-OurBgGames).Count) { [void](Invoke-Self @('stop')) }
      Write-Host "== launch: $key"
      return (Invoke-Self $a)
    }

    $startedHere = $false
    $current = 'default'
    if (-not @(Get-OurBgGames).Count) {
      Write-Host "== launch: default (build, deploy)"
      if ((Invoke-Self @('start')) -ne 0) { throw "could not start instance '$Instance'" }
      $startedHere = $true
    } else { Write-Host "== using the running instance '$Instance' as the default launch" }
    $dll = Build-TestDll 'Acceptance' $stepFiles -Acceptance
    $runner = 'OniTests.Acceptance.Runner'
    function Invoke-Runner([string]$arg, [int]$timeout) {
      return (Send "run?dll=$dll&type=$runner&method=Run&arg=$arg&timeout=$timeout" ($timeout + 30))
    }

    # What the game and the mod are: in every record.
    $gameBuild = Send 'get?p=KleiVersion.ChangeList' 10
    if ($gameBuild) { $gameBuild = ($gameBuild -replace '^(ok\s*)?', '').Trim() } else { $gameBuild = '?' }
    $modVersion = '?'
    $mi = "$devDir\$modId\mod_info.yaml"
    if (Test-Path $mi) { $vm = Select-String -LiteralPath $mi -Pattern '^\s*version:\s*(.+)$' | Select-Object -First 1; if ($vm) { $modVersion = $vm.Matches[0].Groups[1].Value.Trim().Trim("'", '"') } }

    # The scenarios, from the game (the same reader that runs them).
    $scenarios = New-Object System.Collections.Generic.List[object]
    $undefined = New-Object System.Collections.Generic.List[string]
    $featureNames = @{}
    foreach ($f in $featureFiles) {
      $r = Invoke-Runner "list:$f" 60
      if ($null -eq $r) { throw "no reply listing $f" }
      foreach ($line in ($r -split "`r?`n")) {
        $c = $line -split "`t"
        if ($c[0] -eq 'FEATURE') { $featureNames[$f] = $c[1] }
        elseif ($c[0] -eq 'SCENARIO') {
          $tags = @($c[3] -split ',' | Where-Object { $_ })
          $timeout = 600; foreach ($t in $tags) { if ($t -like 'timeout:*') { $timeout = [int]$t.Substring(8) } }
          $scenarios.Add([pscustomobject]@{ File = $f; Index = [int]$c[1]; Line = [int]$c[2]; Tags = $tags; Name = $c[4]
            Launch = (Get-LaunchKey $tags); Options = @($tags | Where-Object { $_ -like 'option:*' }); Timeout = $timeout
            Verdict = ''; Reason = ''; Control = ''; Runs = 0; LogErrors = @() })
        }
        elseif ($c[0] -eq 'UNDEFINED') { $undefined.Add("$([IO.Path]::GetFileName($f)):$($c[2]) $($c[3]) -- $($c[4])") }
        elseif ($line -match '^ERR') { $undefined.Add("$([IO.Path]::GetFileName($f)): $line") }
      }
    }
    $skip = @($scenarios | Where-Object { $_.Tags -contains 'original-player' -or $_.Tags -contains 'skip' })
    foreach ($s in $skip) { $s.Verdict = 'skipped'; $s.Reason = $(if ($s.Tags -contains 'original-player') { 'for the original player' } else { '@skip' }) }
    Write-Host ("{0} scenarios in {1} features, {2} undefined steps" -f $scenarios.Count, $featureFiles.Count, $undefined.Count)

    function Invoke-Scenario($s, [switch]$Control) {
      $arg = "run:$($s.File)#$($s.Index)"; if ($Control) { $arg += ':control' }
      $r = Invoke-Runner $arg $s.Timeout
      if (-not $Control) { $s.Runs++ }
      $name = '{0}-{1}-{2}.txt' -f [IO.Path]::GetFileNameWithoutExtension($s.File), $s.Index, $(if ($Control) { 'control' } else { "run$($s.Runs)" })
      if ($null -eq $r) { $r = "VERDICT blocked no reply from the game within $($s.Timeout + 30) s" }
      [IO.File]::WriteAllText("$runDir\$name", $r)
      $vm = [regex]::Match($r, '(?m)^VERDICT (\w+)[ \t]*([^\r\n]*)')
      $v = $(if ($vm.Success) { $vm.Groups[1].Value } elseif ($r -match 'TIMEOUT') { 'blocked' } else { 'blocked' })
      $why = $(if ($vm.Success) { $vm.Groups[2].Value.Trim() } elseif ($r -match 'TIMEOUT[^\r\n]*') { $Matches[0] } else { ($r -split "`n" | Select-Object -Last 1) })
      $errs = @([regex]::Matches($r, '(?m)^LOGERR (.+)$') | ForEach-Object { $_.Groups[1].Value.Trim() })
      return [pscustomobject]@{ Verdict = $v; Reason = $why; LogErrors = $errs }
    }

    $order = @('default') + @($scenarios | ForEach-Object { $_.Launch } | Where-Object { $_ -ne 'default' } | Sort-Object -Unique)
    foreach ($launch in $order) {
      $todo = @($scenarios | Where-Object { $_.Launch -eq $launch -and -not $_.Verdict })
      if (-not $todo.Count) { continue }
      if ($launch -ne $current) {
        if ((Start-Launch $launch) -ne 0) { foreach ($s in $todo) { $s.Verdict = 'blocked'; $s.Reason = "launch '$launch' failed" }; $current = ''; continue }
        $current = $launch; $startedHere = $true
      }
      foreach ($s in $todo) {
        Write-Host ("-- {0} / {1}" -f $featureNames[$s.File], $s.Name)
        $res = Invoke-Scenario $s
        if ($res.Verdict -eq 'fail') {
          $again = Invoke-Scenario $s
          if ($again.Verdict -eq 'pass') { $res.Verdict = 'flaky'; $res.Reason = "failed, then passed: $($res.Reason)" }
        }
        $s.Verdict = $res.Verdict; $s.Reason = $res.Reason; $s.LogErrors = $res.LogErrors
        if ($s.Verdict -eq 'pass' -and $s.Options.Count) {
          $ctl = Invoke-Scenario $s -Control
          $s.Control = $(switch ($ctl.Verdict) { 'fail' { 'ok' } 'pass' { 'weak: passes with the option off' } 'skipped' { "n/a: $($ctl.Reason)" } default { "blocked: $($ctl.Reason)" } })
        }
        Write-Host ("   {0}{1}{2}" -f $s.Verdict, $(if ($s.Control) { ", control $($s.Control)" } else { '' }), $(if ($s.Reason) { " -- $($s.Reason)" } else { '' }))
      }
    }
    if ($startedHere) { [void](Invoke-Self @('stop')) }

    # One record per feature, committed with the mod: which game build and mod version it last passed on.
    $resultsDir = Join-Path $accDir 'results'
    New-Item -ItemType Directory -Force $resultsDir | Out-Null
    $today = Get-Date -Format 'yyyy-MM-dd'
    foreach ($f in $featureFiles) {
      $rel = $f.Substring($repoRoot.Length + 1).Replace('\', '/')
      $rec = [ordered]@{ feature = $featureNames[$f]; file = $rel; date = $today; gameBuild = $gameBuild; modVersion = $modVersion
        scenarios = @($scenarios | Where-Object { $_.File -eq $f } | ForEach-Object { [ordered]@{ name = $_.Name; verdict = $_.Verdict; control = $_.Control; reason = $_.Reason } }) }
      [IO.File]::WriteAllText((Join-Path $resultsDir ([IO.Path]::GetFileNameWithoutExtension($f) + '.json')), ($rec | ConvertTo-Json -Depth 5))
    }

    $count = @{}; foreach ($v in 'pass', 'fail', 'flaky', 'blocked', 'skipped') { $count[$v] = @($scenarios | Where-Object { $_.Verdict -eq $v }).Count }
    $md = New-Object System.Text.StringBuilder
    [void]$md.AppendLine("# Acceptance run $(Get-Date -Format 'yyyy-MM-dd HH:mm')").AppendLine()
    [void]$md.AppendLine("Game build $gameBuild, $modId $modVersion. $($count.pass) pass, $($count.fail) fail, $($count.flaky) flaky, $($count.blocked) blocked, $($count.skipped) skipped.").AppendLine()
    [void]$md.AppendLine('| Feature | Scenario | Verdict | Control | Why |').AppendLine('|---|---|---|---|---|')
    foreach ($s in $scenarios) { [void]$md.AppendLine("| $($featureNames[$s.File]) | $($s.Name) | $($s.Verdict) | $($s.Control) | $(($s.Reason -replace '\|', '/')) |") }
    $errs = @($scenarios | ForEach-Object { $_.LogErrors } | Where-Object { $_ } | Sort-Object -Unique)
    if ($errs.Count) { [void]$md.AppendLine().AppendLine('## New error signatures in the log').AppendLine(); foreach ($e in $errs) { [void]$md.AppendLine("- ``$e``") } }
    if ($undefined.Count) { [void]$md.AppendLine().AppendLine('## Undefined steps').AppendLine(); foreach ($u in $undefined) { [void]$md.AppendLine("- $u") } }
    $orig = @($scenarios | Where-Object { $_.Tags -contains 'original-player' })
    if ($orig.Count) { [void]$md.AppendLine().AppendLine('## For the original player').AppendLine(); foreach ($s in $orig) { [void]$md.AppendLine("- $($featureNames[$s.File]): $($s.Name)") } }
    [void]$md.AppendLine().AppendLine("Each run's output: the .txt files beside this report.")
    [IO.File]::WriteAllText("$runDir\report.md", $md.ToString())
    Write-Host ""
    Write-Host "report: $runDir\report.md"
    Write-Host ("RESULT {0}: {1} pass, {2} fail, {3} flaky, {4} blocked, {5} skipped" -f $(if ($count.fail) { 'FAIL' } else { 'PASS' }), $count.pass, $count.fail, $count.flaky, $count.blocked, $count.skipped)
    if ($count.fail) { exit 1 }
    exit 0
  }

  'log' {
    if (-not (Test-Path $log)) { throw "no $log" }
    $text = ''
    if ($Since) {
      $whole = (Read-NewLog 0).text
      $k = $whole.LastIndexOf($Since)
      if ($k -lt 0) { Write-Host "marker '$Since' not found in Player.log"; exit 1 }
      $k = $whole.LastIndexOf("`n", $k) + 1   # from the start of the marker's line
      $text = $whole.Substring($k)
    } else {
      $pos = 0L
      if (-not $All -and (Test-Path "$state\log.pos")) { $pos = [long](Get-Content "$state\log.pos" | Select-Object -First 1) }
      $rd = Read-NewLog $pos
      $text = $rd.text
      "$($rd.end)" | Set-Content "$state\log.pos"
    }
    $lines = $text -split "`r?`n" | Where-Object { $_ -match $logRx }
    if (-not $lines) { '(no matching lines)' } else { $lines }
    break
  }

  'stop' {
    if ($Background) { $fg = Send 'focusguard' 5; if ($fg) { Write-Host "desktop focus during the session: $fg (expect focus_grabs=0)" } }
    Stop-Game
    if ($Background) {
      $w = (Get-Date).AddSeconds(30); while (@(Get-OurBgGames).Count -and (Get-Date) -lt $w) { Start-Sleep 1 }
      Remove-Item "$probeDir\autoload.txt" -Force -ErrorAction SilentlyContinue
      Report-BgEnd
      if (@(Get-OurBgGames).Count) { throw "instance '$Instance' is still running" }
      break
    }
    if (Get-Game) { throw 'game still running' }
    break
  }

  'restore' {
    if ($Background) {
      # Nothing of the owner's to put back: the run home is ours. Stop, report; delete the instance folder to start clean.
      if (Get-Game) { Write-Host (Stop-Game) }
      Report-BgEnd
      Write-Host "instance folder kept: $instDir (delete it to start from nothing; -FreshSaves re-copies the test saves)"
      break
    }
    if (Get-Game) { Write-Host (Stop-Game) }
    Remove-DevEntry $probeId
    if (Test-Path "$devDir\$probeId") { Remove-Item "$devDir\$probeId" -Recurse -Force; Write-Host "removed $devDir\$probeId" }
    foreach ($f in "$autoDirFg\autoload.txt", "$autoDirFg\oniprobe.cfg") { if (Test-Path $f) { Remove-Item $f -Force } }
    Write-Host "restored ($modId left installed and enabled)"
    break
  }

  'os' {
    # OS-level input for checks the in-process route cannot cover. Focuses the game window (steals focus).
    if ($Background) { throw 'os input takes the foreground and the real mouse: not available with -Background (use click/key/input/ui/click over HTTP, or keep the check for a foreground block)' }
    if (-not ('OniProbeOsIn' -as [type])) {
      Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class OniProbeOsIn {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, int data, UIntPtr extra);
  [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint type);
  public static void Key(byte vk, bool down) { keybd_event(vk, (byte)MapVirtualKey(vk, 0), down ? 0u : 2u, UIntPtr.Zero); }
}
'@
    }
    [OniProbeOsIn]::SetProcessDPIAware() | Out-Null
    $p = Get-Game; if (-not $p) { throw 'game not running' }
    $h = $p.MainWindowHandle
    function Focus-Game {
      if ([OniProbeOsIn]::IsIconic($h)) { [OniProbeOsIn]::ShowWindow($h, 9) | Out-Null }
      # A synthetic Alt press lets a background process take the foreground.
      [OniProbeOsIn]::Key(0x12, $true); [OniProbeOsIn]::Key(0x12, $false)
      [OniProbeOsIn]::SetForegroundWindow($h) | Out-Null
      Start-Sleep -Milliseconds 300
      return ([OniProbeOsIn]::GetForegroundWindow() -eq $h)
    }
    $vkMods = @{ shift = 0x10; ctrl = 0x11; alt = 0x12 }
    $modVks = @(); foreach ($m in ($Mods -split '[,+ ]' | Where-Object { $_ })) { $modVks += [byte]$vkMods[$m.ToLower()] }
    switch ($Arg1) {
      'focus' { "focused=$(Focus-Game)" }
      'wheel' {
        # Real mouse wheel at X Y: -Notches n (negative = down / towards the user). For scroll views and zoom.
        $f = Focus-Game
        $pt = New-Object OniProbeOsIn+POINT; $pt.X = [int]$Arg2; $pt.Y = [int]$Arg3
        [OniProbeOsIn]::ClientToScreen($h, [ref]$pt) | Out-Null
        [OniProbeOsIn]::SetCursorPos($pt.X, $pt.Y) | Out-Null; Start-Sleep -Milliseconds 150
        $n = [Math]::Abs($Notches); $d = $(if ($Notches -lt 0) { -120 } else { 120 })
        for ($i = 0; $i -lt $n; $i++) { [OniProbeOsIn]::mouse_event(0x0800, 0, 0, $d, [UIntPtr]::Zero); Start-Sleep -Milliseconds 60 }
        "ok wheel $Notches at client $Arg2,$Arg3 focused=$f"
      }
      { $_ -in 'click', 'move' } {
        $f = Focus-Game
        $pt = New-Object OniProbeOsIn+POINT; $pt.X = [int]$Arg2; $pt.Y = [int]$Arg3
        [OniProbeOsIn]::ClientToScreen($h, [ref]$pt) | Out-Null
        [OniProbeOsIn]::SetCursorPos($pt.X, $pt.Y) | Out-Null; Start-Sleep -Milliseconds 120
        if ($Arg1 -eq 'click') {
          foreach ($v in $modVks) { [OniProbeOsIn]::Key($v, $true) }; Start-Sleep -Milliseconds 80
          $dn = 0x0002; $up = 0x0004; if ($Button -eq 'right') { $dn = 0x0008; $up = 0x0010 }
          [OniProbeOsIn]::mouse_event($dn, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80
          [OniProbeOsIn]::mouse_event($up, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80
          foreach ($v in $modVks) { [OniProbeOsIn]::Key($v, $false) }
        }
        "ok $Arg1 at client $Arg2,$Arg3 (screen $($pt.X),$($pt.Y)) focused=$f"
      }
      'drag' {
        # Real left-button drag from X Y to -To "X2,Y2" in 12 steps, modifiers (-Mods alt) held throughout.
        $f = Focus-Game
        $toXY = $To.Split(','); if ($toXY.Count -ne 2) { throw 'os drag X Y -To "X2,Y2"' }
        $a = New-Object OniProbeOsIn+POINT; $a.X = [int]$Arg2; $a.Y = [int]$Arg3
        $b = New-Object OniProbeOsIn+POINT; $b.X = [int]$toXY[0]; $b.Y = [int]$toXY[1]
        [OniProbeOsIn]::ClientToScreen($h, [ref]$a) | Out-Null; [OniProbeOsIn]::ClientToScreen($h, [ref]$b) | Out-Null
        [OniProbeOsIn]::SetCursorPos($a.X, $a.Y) | Out-Null; Start-Sleep -Milliseconds 150
        foreach ($v in $modVks) { [OniProbeOsIn]::Key($v, $true) }; Start-Sleep -Milliseconds 120
        $dn = 0x0002; $up = 0x0004; if ($Button -eq 'right') { $dn = 0x0008; $up = 0x0010 }
        [OniProbeOsIn]::mouse_event($dn, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 120
        for ($i = 1; $i -le 12; $i++) {
          [OniProbeOsIn]::SetCursorPos([int]($a.X + ($b.X - $a.X) * $i / 12), [int]($a.Y + ($b.Y - $a.Y) * $i / 12)) | Out-Null
          Start-Sleep -Milliseconds 40
        }
        Start-Sleep -Milliseconds 120
        [OniProbeOsIn]::mouse_event($up, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 100
        foreach ($v in $modVks) { [OniProbeOsIn]::Key($v, $false) }
        "ok drag client $Arg2,$Arg3 -> $To mods=$Mods focused=$f"
      }
      'key' {
        $f = Focus-Game
        $vk = 0
        if ($Arg2 -match '^(0x[0-9a-fA-F]+|\d+)$') { $vk = [Convert]::ToInt32($Arg2, $(if ($Arg2 -like '0x*') { 16 } else { 10 })) }
        elseif ($Arg2.Length -eq 1) { $vk = [int][char]$Arg2.ToUpper() }
        elseif ($Arg2 -match '^F(\d+)$') { $vk = 0x6F + [int]$Matches[1] }
        else { $vk = @{ escape = 0x1B; enter = 0x0D; space = 0x20; tab = 0x09 }[$Arg2.ToLower()] }
        if (-not $vk) { throw "unknown key '$Arg2' (use a letter, F1..F12, escape/enter/space/tab or a VK code)" }
        foreach ($v in $modVks) { [OniProbeOsIn]::Key($v, $true) }; Start-Sleep -Milliseconds 50
        [OniProbeOsIn]::Key([byte]$vk, $true); Start-Sleep -Milliseconds 80; [OniProbeOsIn]::Key([byte]$vk, $false)
        foreach ($v in $modVks) { [OniProbeOsIn]::Key($v, $false) }
        "ok key $Arg2 (vk $vk) mods=$Mods focused=$f"
      }
      default { throw 'usage: oniprobe.ps1 os focus | os click X Y [-Mods shift] [-Button right] | os move X Y | os drag X Y -To "X2,Y2" [-Mods alt] | os key K [-Mods ctrl]' }
    }
    break
  }
}
# A command that got here succeeded: report it, whatever exit code a native tool it ran last left behind.
exit 0
