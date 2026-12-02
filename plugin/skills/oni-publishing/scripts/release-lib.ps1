# Shared by publish.ps1 and whats-new.ps1: release tags and change notes of a mod repository.
#
# Releases are annotated tags v<major>.<minor>.<patch>. Change notes wait in <repo>\changes\ as one small file per
# change, <topic>.<kind>.md, kind new, changed or fixed, holding one line or more for players (a leading "- " is
# optional). Separate files, so agents working in parallel never conflict over them. A release gathers them into
# CHANGELOG.md and the Workshop change note, and deletes them.

$script:ChangeKinds = [ordered]@{ new = 'New'; changed = 'Changed'; fixed = 'Fixed' }

function Get-ReleaseTags([string]$repo) {
    # Every release tag, highest version first.
    @(git -C $repo tag -l 'v*' |
        Where-Object { $_ -match '^v(\d+)\.(\d+)\.(\d+)$' } |
        Sort-Object { [version]$_.Substring(1) } -Descending)
}

function Get-ChangeNotes([string]$repo) {
    # The waiting change notes: objects { File, Kind, Lines }. Throws on a file whose kind is not known.
    $dir = Join-Path $repo 'changes'
    if (-not (Test-Path $dir)) {
        return @()
    }
    $notes = @()
    foreach ($file in Get-ChildItem $dir -Filter '*.md' -File | Where-Object { $_.Name -ne 'README.md' } | Sort-Object Name) {
        if ($file.Name -notmatch '^.+\.(\w+)\.md$' -or -not $script:ChangeKinds.Contains($Matches[1])) {
            throw "changes\$($file.Name): name it <topic>.<kind>.md, kind one of: $($script:ChangeKinds.Keys -join ', ')."
        }
        $kind = $Matches[1]
        $lines = @(Get-Content $file.FullName -Encoding UTF8 |
            ForEach-Object { ($_ -replace '^\s*[-*]\s+', '').Trim() } |
            Where-Object { $_ })
        if ($lines.Count -eq 0) {
            throw "changes\$($file.Name) is empty."
        }
        $notes += [pscustomobject]@{ File = $file.FullName; Kind = $kind; Lines = $lines }
    }
    $notes
}

function Get-NextVersion([string]$lastTag, $notes, [string]$bump) {
    # Next version after $lastTag (none: 0.1.0). $bump: major, minor, patch, or '' for minor when a note is "new",
    # patch otherwise.
    if (-not $lastTag) {
        return '0.1.0'
    }
    $v = [version]$lastTag.Substring(1)
    if (-not $bump) {
        $bump = if (@($notes | Where-Object Kind -eq 'new').Count -gt 0) { 'minor' } else { 'patch' }
    }
    switch ($bump) {
        'major' { "$($v.Major + 1).0.0" }
        'minor' { "$($v.Major).$($v.Minor + 1).0" }
        'patch' { "$($v.Major).$($v.Minor).$($v.Build + 1)" }
        default { throw "Unknown bump '$bump'." }
    }
}

function Format-ChangelogSection([string]$version, $notes, [string]$extra) {
    # Markdown for CHANGELOG.md.
    $out = @("## v$version - $(Get-Date -Format 'yyyy-MM-dd')", '')
    foreach ($kind in $script:ChangeKinds.Keys) {
        $items = @($notes | Where-Object Kind -eq $kind | ForEach-Object { $_.Lines })
        if ($items.Count -gt 0) {
            $out += "### $($script:ChangeKinds[$kind])"
            $out += $items | ForEach-Object { "- $_" }
            $out += ''
        }
    }
    if ($extra) {
        $out += $extra
        $out += ''
    }
    $out -join "`n"
}

function Format-WorkshopNote([string]$version, $notes, [string]$extra) {
    # Steam markup for the Workshop change note.
    $out = @("[b]v$version[/b]")
    foreach ($kind in $script:ChangeKinds.Keys) {
        $items = @($notes | Where-Object Kind -eq $kind | ForEach-Object { $_.Lines })
        if ($items.Count -gt 0) {
            $out += "$($script:ChangeKinds[$kind]):"
            $out += '[list]'
            $out += $items | ForEach-Object { "[*]$_" }
            $out += '[/list]'
        }
    }
    if ($extra) {
        $out += $extra
    }
    $out -join "`n"
}

function Add-ChangelogSection([string]$repo, [string]$section) {
    # Puts $section above the newest entry of <repo>\CHANGELOG.md, creating the file if needed.
    $path = Join-Path $repo 'CHANGELOG.md'
    $text = if (Test-Path $path) { [IO.File]::ReadAllText($path, [Text.Encoding]::UTF8) -replace "`r`n", "`n" } else { "# Changelog`n`nWhat each Workshop release brought. Written by the release script from the notes in changes\.`n" }
    $at = [regex]::Match($text, '(?m)^## ')
    $text = if ($at.Success) { $text.Insert($at.Index, $section + "`n") } else { $text.TrimEnd() + "`n`n" + $section }
    [IO.File]::WriteAllText($path, $text, (New-Object Text.UTF8Encoding $false))
}
