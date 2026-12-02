<#
.SYNOPSIS
    Releases an Oxygen Not Included mod: a new version, tagged in git, built and uploaded to the Steam Workshop as
    Klei's uploader does.

.DESCRIPTION
    Works on the mod repository given by -Repo (default: the git repository of the current folder). Every upload is a
    release with its own version:

      1. The tree must be clean and level with origin/<Branch> (default main): what is uploaded is what others see.
      2. The version: the highest release tag v<x.y.z> plus one minor when a waiting change note is "new", plus one
         patch otherwise (-Bump or -Version to choose); 0.1.0 for the first release.
      3. The change notes waiting in changes\ (<topic>.<kind>.md, kind new, changed or fixed) go into CHANGELOG.md and
         the Workshop change note and are deleted, in a commit "Release v<version>", tagged v<version>.
      4. The build of that commit (its version comes from the tag, kit\OniModVersion.props) is uploaded.
      5. The commit and tag are pushed to origin/<Branch> (merging first if someone pushed meanwhile).
    If the build or the upload fails, the release commit and tag are taken back and nothing is pushed.

    The mod's Workshop files sit in <repo>\workshop (or <repo>\tools\workshop): description.bbcode (Steam markup, at
    most 8000 characters), preview.png (square thumbnail) and item-id.txt (written by the first upload; the release
    commits it).

    The first upload creates the Workshop item as Private (only its owner can see or subscribe). Later uploads update
    the same item and keep its visibility, title and description unless -Visibility or -UpdateDescription is given
    (changes made on the Workshop page are kept).

    The upload is one zip of the mod's files, published through Steam's single-file Workshop API by the uploader in
    ..\uploader (built against the game's Steamworks.NET): the format of every item made with Klei's uploader. The game
    reads a zip or a folder, but tools such as the Mod Updater mod (half a million players) only handle the zip: a
    SteamCMD folder upload shows "out of date" there and cannot be force-updated. Steam must be running and signed in as
    the item's owner; no password is asked. Nothing about the account is written to any repository.

    An item first uploaded as a folder (SteamCMD) cannot become a single file: publish a new item with -NewItem.

    Packaging reuses the mod's own deploy step (dotnet build -p:Deploy=true -p:OniUserDir=<staging>), so the upload holds
    exactly the files a local install gets.

.EXAMPLE
    publish.ps1 -DryRun                  # what would be released: version, notes, commits; builds the zip, changes nothing
    publish.ps1                          # release: next version, change notes, tag, upload, push
    publish.ps1 -Bump major              # 1.0.0 on release day, with -Visibility Public
    publish.ps1 -Visibility Unlisted     # testers with the link can subscribe
    publish.ps1 -UpdateDescription       # push description.bbcode and the title again
    publish.ps1 -ChangeNote "Rebuilt for game build 764025."   # a line of its own, with or without notes in changes\
    publish.ps1 -NewItem                 # a new item even though item-id.txt names one
#>
param(
    [ValidateSet('Private', 'FriendsOnly', 'Unlisted', 'Public')]
    [string]$Visibility,
    [switch]$UpdateDescription,
    [string]$ChangeNote,
    [ValidateSet('major', 'minor', 'patch')]
    [string]$Bump,
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version,
    [string]$Branch = 'main',
    [switch]$DryRun,
    [switch]$NewItem,
    [string]$Repo,
    [string]$Project,
    [string]$GameManaged = $env:GameManaged
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'release-lib.ps1')

function Invoke-Git {
    # git with the exit code checked. Its notes on stderr are no error (Windows PowerShell would stop on them).
    $ErrorActionPreference = 'Continue'
    $out =& git -C $repo @args 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -ne 0) {
        throw "git $($args -join ' ') failed:`n$($out -join "`n")"
    }
    $out
}

if (-not $Repo) {
    $Repo = (git rev-parse --show-toplevel).Trim()
}
$repo = [IO.Path]::GetFullPath($Repo)
$here = @("$repo\workshop", "$repo\tools\workshop") | Where-Object { Test-Path "$_\description.bbcode" } | Select-Object -First 1
if (-not $here) {
    throw "No workshop\description.bbcode (or tools\workshop\description.bbcode) in $repo."
}
if (-not $Project) {
    $found = @(Get-ChildItem "$repo\src" -Filter *.csproj -Recurse -Depth 1 -ErrorAction SilentlyContinue)
    if ($found.Count -ne 1) {
        throw "Give -Project <path to the mod's .csproj> ($($found.Count) projects under $repo\src)."
    }
    $Project = $found[0].FullName
}
$modName = [IO.Path]::GetFileNameWithoutExtension($Project)
$cache = Join-Path $env:LOCALAPPDATA 'oni-modding-toolbox'
$work = Join-Path $cache "workshop\$modName"
$content = Join-Path $work "home\mods\Dev\$modName"
$idFile = Join-Path $here 'item-id.txt'
$uploader = Join-Path $PSScriptRoot '..\uploader\OniWorkshopUpload.csproj'
$exe = Join-Path $PSScriptRoot '..\uploader\bin\Release\OniWorkshopUpload.exe'

# A release is a commit others have: clean tree (a waiting change note counts even untracked), level with the remote.
$dirty = @(git -C $repo status --porcelain --untracked-files=no) + @(git -C $repo status --porcelain --untracked-files=all -- changes)
$dirty = @($dirty | Where-Object { $_ })
if ($dirty.Count -gt 0 -and -not $DryRun) {
    throw "Commit or stash these changes first:`n$($dirty -join "`n")"
}
if ($dirty.Count -gt 0) {
    Write-Warning 'Uncommitted changes: this dry run does not match a commit.'
}
Invoke-Git fetch --quiet --tags origin | Out-Null
$head = (Invoke-Git rev-parse HEAD) -join ''
$remoteHead = (git -C $repo rev-parse --verify --quiet "origin/$Branch") -join ''
if ($head -ne $remoteHead) {
    $why = "HEAD ($($head.Substring(0, 7))) is not origin/$Branch$(if ($remoteHead) { " ($($remoteHead.Substring(0, 7)))" })." +
        " Release from a checkout of origin/$Branch (merge or push first), or name the branch with -Branch."
    if (-not $DryRun) {
        throw $why
    }
    Write-Warning $why
}

$tags = @(Get-ReleaseTags $repo)
$lastTag = if ($tags.Count -gt 0) { $tags[0] } else { $null }
$notes = @(Get-ChangeNotes $repo)
if ($notes.Count -eq 0 -and -not $ChangeNote) {
    $msg = 'No change notes in changes\ and no -ChangeNote: say what this release brings.'
    if (-not $DryRun) {
        throw $msg
    }
    Write-Warning $msg
}
if (-not $Version) {
    $Version = Get-NextVersion $lastTag $notes $Bump
}
$tag = "v$Version"
if ($tags -contains $tag) {
    throw "$tag exists already."
}
if ($lastTag -and [version]$Version -le [version]$lastTag.Substring(1)) {
    throw "$tag is not above the last release, $lastTag."
}
$section = Format-ChangelogSection $Version $notes $ChangeNote
$workshopNote = Format-WorkshopNote $Version $notes $ChangeNote
$range = if ($lastTag) { "$lastTag..HEAD" } else { 'HEAD' }
$commits = @(git -C $repo log --no-merges --format='  %h %s' $range)

Write-Host "Release $tag (last: $(if ($lastTag) { $lastTag } else { 'none' })); $($commits.Count) commits since:"
$commits | Select-Object -First 40 | ForEach-Object { Write-Host $_ }
if ($commits.Count -gt 40) {
    Write-Host "  ... and $($commits.Count - 40) more"
}
Write-Host "`nCHANGELOG.md entry:`n$section"

# Release commit and tag first, so the build carries the version from the tag. Taken back if anything fails below.
$released = $false
if (-not $DryRun) {
    Add-ChangelogSection $repo $section
    foreach ($note in $notes) {
        Invoke-Git rm --quiet -- $note.File | Out-Null
    }
    Invoke-Git add -- CHANGELOG.md | Out-Null
    Invoke-Git commit --quiet -m "Release $tag" -m $section | Out-Null
    Invoke-Git tag -a $tag -m $tag -m $section | Out-Null
    $released = $true
}

try {
    if (Test-Path $work) {
        Remove-Item -Recurse -Force $work
    }
    New-Item -ItemType Directory -Force (Join-Path $work 'home') | Out-Null

    $buildArgs = @($Project, '-c', 'Release', '-p:Deploy=true', "-p:OniUserDir=$work\home")
    if ($DryRun) {
        $buildArgs += "-p:OniModVersion=$Version"
    }
    if ($GameManaged) {
        $buildArgs += "-p:GameManaged=$GameManaged"
    }
    dotnet build @buildArgs
    if ($LASTEXITCODE -ne 0) {
        throw 'Build failed.'
    }
    if (-not (Test-Path (Join-Path $content "$modName.dll"))) {
        throw "The build did not deploy into $content."
    }
    $built = (Select-String -Path (Join-Path $content 'mod_info.yaml') -Pattern '^version:\s*"?([^"\s]+)').Matches[0].Groups[1].Value
    if ($built -ne $Version) {
        throw "The build is version '$built', not ${Version}: does the mod's toolbox version have kit\OniModVersion.props?"
    }
    # The DLL must carry no local path (the build maps source paths away).
    $dllText = [IO.File]::ReadAllText((Join-Path $content "$modName.dll"), [Text.Encoding]::Unicode) + [IO.File]::ReadAllText((Join-Path $content "$modName.dll"), [Text.Encoding]::ASCII)
    if ($dllText -match 'Users\\') {
        throw 'The DLL contains a local path (Users\...): check PathMap before uploading.'
    }

    $itemId = '0'
    if ((Test-Path $idFile) -and -not $NewItem) {
        $itemId = (Get-Content $idFile -Raw).Trim()
    }
    $isNew = $itemId -eq '0'
    if ($isNew -and -not $Visibility) {
        $Visibility = 'Private'
    }

    $upArgs = @('publish', '--folder', $content, '--preview', (Join-Path $here 'preview.png'), '--note', $workshopNote)
    if (-not $isNew) {
        $upArgs += @('--id', $itemId)
    }
    if ($isNew -or $UpdateDescription) {
        $title = (Select-String -Path (Join-Path (Split-Path $Project) 'mod.yaml') -Pattern '^title:\s*"?([^"]+)"?\s*$').Matches[0].Groups[1].Value
        $descriptionFile = Join-Path $here 'description.bbcode'
        $length = [IO.File]::ReadAllText($descriptionFile, [Text.Encoding]::UTF8).Length
        if ($length -gt 8000) {
            throw "description.bbcode has $length characters; the Workshop allows 8000."
        }
        $upArgs += @('--title', $title, '--description-file', $descriptionFile)
    }
    if ($Visibility) {
        $upArgs += @('--visibility', $Visibility)
    }

    # Against the installed game (kit\OniGamePaths.props), never a reference copy: it needs the game's steam_api64.dll.
    $savedManaged = $env:GameManaged
    $env:GameManaged = $null
    try {
        dotnet build $uploader -c Release -nologo -v q | Out-Null
    } finally {
        $env:GameManaged = $savedManaged
    }
    if ($LASTEXITCODE -ne 0) {
        throw "Building the uploader failed: dotnet build $uploader"
    }

    Write-Host "Package: $content (uploaded as one zip, as Klei's uploader does)"
    Write-Host ("Item: " + $(if ($isNew) { 'new' } else { $itemId }) + "; visibility: " + $(if ($Visibility) { $Visibility } else { 'unchanged' }))
    Write-Host "Workshop change note:`n$workshopNote"
    if ($DryRun) {
        $zip = Join-Path $work "$modName.zip"
        & $exe zip $content $zip
        Write-Host "Dry run: nothing committed, tagged or uploaded; the zip players would get: $zip"
        return
    }

    # steam_api writes notes on stderr; Windows PowerShell would turn them into errors under 'Stop'.
    $ErrorActionPreference = 'Continue'
    $out = @(& $exe @upArgs 2>&1 | ForEach-Object { "$_" })
    $code = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    $out | ForEach-Object { Write-Host $_ }
    if ($code -ne 0) {
        throw "Upload failed (exit code $code)."
    }
} catch {
    if ($released) {
        git -C $repo tag -d $tag 2>&1 | Out-Null
        git -C $repo reset --quiet --keep HEAD~1 2>&1 | Out-Null
        Write-Warning "Release $tag taken back: no commit, no tag, change notes restored."
    }
    throw
}

$itemId = ($out | Select-String -Pattern '^ITEM (\d+)$' | Select-Object -Last 1).Matches[0].Groups[1].Value
if ($isNew) {
    Set-Content -Path $idFile -Value $itemId -Encoding ascii
    Invoke-Git add -- $idFile | Out-Null
    Invoke-Git commit --quiet -m "Workshop item $itemId" -m "Created by the upload of $tag." | Out-Null
}
Write-Host "https://steamcommunity.com/sharedfiles/filedetails/?id=$itemId"

# Uploaded: the release must reach the remote. Someone may have pushed meanwhile; merge then (the tag stays put).
$ErrorActionPreference = 'Continue'
git -C $repo push --quiet --atomic origin "HEAD:refs/heads/$Branch" "refs/tags/$tag" 2>&1 | Out-Null
if ($LASTEXITCODE -ne 0) {
    git -C $repo fetch --quiet origin 2>&1 | Out-Null
    git -C $repo merge --quiet --no-edit "origin/$Branch" 2>&1 | Out-Null
    if ($LASTEXITCODE -eq 0) {
        git -C $repo push --quiet --atomic origin "HEAD:refs/heads/$Branch" "refs/tags/$tag" 2>&1 | Out-Null
    }
}
if ($LASTEXITCODE -ne 0) {
    Write-Warning "Uploaded as $tag, but the push failed. Merge origin/$Branch, then: git push origin HEAD:$Branch $tag"
    return
}
Write-Host "Released $tag; pushed to origin/$Branch with its tag."
