<#
.SYNOPSIS
    What is new on a mod's branch since its last release: the commits, the change notes waiting in changes\, the version
    the next release would get, and the commits that carry no change note. Reads only; fetches origin first.

.EXAMPLE
    whats-new.ps1                        # origin/main of the repository of the current folder
    whats-new.ps1 -Ref HEAD              # the local checkout instead
    whats-new.ps1 -Since v0.2.0          # since an older release
#>
param(
    [string]$Repo,
    [string]$Ref = 'origin/main',
    [string]$Since
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'release-lib.ps1')

if (-not $Repo) {
    $Repo = (git rev-parse --show-toplevel).Trim()
}
$repo = [IO.Path]::GetFullPath($Repo)
$ErrorActionPreference = 'Continue'
git -C $repo fetch --quiet --tags origin 2>&1 | Out-Null
$ErrorActionPreference = 'Stop'

$tags = @(Get-ReleaseTags $repo)
$lastTag = if ($Since) { $Since } elseif ($tags.Count -gt 0) { $tags[0] } else { $null }
$range = if ($lastTag) { "$lastTag..$Ref" } else { $Ref }

# Change notes as they are at $Ref (a note added in a commit is in that commit's tree).
$notes = @()
$noteFiles = @(git -C $repo ls-tree -r --name-only "$Ref" -- changes/ | Where-Object { $_ -match '\.md$' -and $_ -notmatch 'README\.md$' })
foreach ($path in $noteFiles) {
    if ($path -match '/(.+)\.(\w+)\.md$') {
        $lines = @(git -C $repo show "${Ref}:$path" | ForEach-Object { ($_ -replace '^\s*[-*]\s+', '').Trim() } | Where-Object { $_ })
        $notes += [pscustomobject]@{ File = $path; Kind = $Matches[2]; Lines = $lines }
    }
}
$next = Get-NextVersion $(if ($tags.Count -gt 0) { $tags[0] } else { $null }) $notes ''

Write-Host "$Ref since $(if ($lastTag) { $lastTag } else { 'the first commit' }); next release: v$next"
Write-Host ''
Write-Host 'Change notes waiting:'
if ($notes.Count -eq 0) {
    Write-Host '  (none)'
}
foreach ($kind in $script:ChangeKinds.Keys) {
    foreach ($note in @($notes | Where-Object Kind -eq $kind)) {
        $note.Lines | ForEach-Object { Write-Host "  [$($script:ChangeKinds[$kind])] $_" }
    }
}

# Commits, each marked with whether it added a change note.
Write-Host ''
Write-Host 'Commits (* = adds a change note):'
$commits = @(git -C $repo log --no-merges --format='%h %s' $range)
foreach ($line in $commits) {
    $hash = $line.Split(' ')[0]
    $added = @(git -C $repo diff-tree --no-commit-id --name-only --diff-filter=A -r $hash -- changes/ | Where-Object { $_ -notmatch 'README\.md$' })
    Write-Host ("  " + $(if ($added.Count -gt 0) { '* ' } else { '  ' }) + $line)
}
if ($commits.Count -eq 0) {
    Write-Host '  (none)'
}
