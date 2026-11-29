# PreToolUse guard for Oxygen Not Included mod work. Reads the hook's JSON on stdin and answers with a permission
# decision on stdout; silent (no decision) when nothing applies.
#  - Writing Debug.LogError into C# is denied: the game treats an error log line as a crash and opens its crash screen.
#  - A build or copy that deploys into the player's real game profile (-p:Deploy=true without -p:OniUserDir) asks first:
#    deploying there is done only when the player asks for it; tests deploy into their own run home.
$ErrorActionPreference = 'Stop'
try {
    $raw = [Console]::In.ReadToEnd()
    $call = $raw | ConvertFrom-Json
} catch {
    exit 0
}

function Write-Decision([string]$decision, [string]$reason) {
    $out = @{ hookSpecificOutput = @{ hookEventName = 'PreToolUse'; permissionDecision = $decision; permissionDecisionReason = $reason } }
    [Console]::Out.Write(($out | ConvertTo-Json -Compress -Depth 4))
    exit 0
}

$tool = [string]$call.tool_name
$toolInput = $call.tool_input

if ($tool -eq 'Write' -or $tool -eq 'Edit') {
    $path = [string]$toolInput.file_path
    $text = if ($tool -eq 'Write') { [string]$toolInput.content } else { [string]$toolInput.new_string }
    if ($path -match '\.cs$' -and $text -match 'Debug\.LogError\s*\(') {
        Write-Decision 'deny' 'Debug.LogError makes Oxygen Not Included open its crash screen. Log a warning once instead (the mod''s Log.WarnOnce, or Debug.LogWarning).'
    }
}

if ($tool -eq 'Bash' -or $tool -eq 'PowerShell') {
    $command = [string]$toolInput.command
    if ($command -match '(?i)Deploy=true' -and $command -notmatch '(?i)OniUserDir=') {
        Write-Decision 'ask' 'This build deploys the mod into the player''s real game profile (Documents\Klei\OxygenNotIncluded\mods\Dev). Only do that when the player asked for an install; tests deploy into their own run home.'
    }
}
exit 0
