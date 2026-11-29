<#
.SYNOPSIS
    Builds an Oxygen Not Included mod from its committed tree and uploads it to the Steam Workshop as Klei's uploader does.

.DESCRIPTION
    Works on the mod repository given by -Repo (default: the git repository of the current folder). The mod's own
    Workshop files sit in <repo>\workshop (or <repo>\tools\workshop): description.bbcode (Steam markup, at most 8000
    characters), preview.png (square thumbnail) and item-id.txt (written by the first upload; commit it).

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
    publish.ps1                          # first upload: creates the item, Private
    publish.ps1                          # update: new build, change note from the last commit
    publish.ps1 -Visibility Unlisted     # testers with the link can subscribe
    publish.ps1 -UpdateDescription       # push description.bbcode and the title again
    publish.ps1 -NewItem                 # a new item even though item-id.txt names one
    publish.ps1 -DryRun                  # build and zip, upload nothing
#>
param(
    [ValidateSet('Private', 'FriendsOnly', 'Unlisted', 'Public')]
    [string]$Visibility,
    [switch]$UpdateDescription,
    [string]$ChangeNote,
    [switch]$DryRun,
    [switch]$NewItem,
    [string]$Repo,
    [string]$Project,
    [string]$GameManaged = $env:GameManaged
)

$ErrorActionPreference = 'Stop'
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

# The upload must match a commit: a change note names it and the build is reproducible from it.
$dirty = git -C $repo status --porcelain --untracked-files=no
if ($dirty -and -not $DryRun) {
    throw "Commit or stash these changes first:`n$dirty"
}
if ($dirty) {
    Write-Warning 'Uncommitted changes: this dry run does not match a commit.'
}
$commit = (git -C $repo log -1 --format='%h %s').Trim()

if (Test-Path $work) {
    Remove-Item -Recurse -Force $work
}
New-Item -ItemType Directory -Force (Join-Path $work 'home') | Out-Null

$buildArgs = @($Project, '-c', 'Release', '-p:Deploy=true', "-p:OniUserDir=$work\home")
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
if (-not $ChangeNote) {
    $ChangeNote = $commit
}

$upArgs = @('publish', '--folder', $content, '--preview', (Join-Path $here 'preview.png'), '--note', $ChangeNote)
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
Write-Host ("Item: " + $(if ($isNew) { 'new' } else { $itemId }) + "; visibility: " + $(if ($Visibility) { $Visibility } else { 'unchanged' }) + "; change note: $ChangeNote")
if ($DryRun) {
    $zip = Join-Path $work "$modName.zip"
    & $exe zip $content $zip
    Write-Host "Dry run: nothing uploaded; the zip players would get: $zip"
    return
}

# steam_api writes notes on stderr; Windows PowerShell would turn them into errors under 'Stop'.
$ErrorActionPreference = 'Continue'
$out = @(& $exe @upArgs 2>&1 | ForEach-Object { "$_" })
$code = $LASTEXITCODE
$ErrorActionPreference = 'Stop'
$out | ForEach-Object { Write-Host $_ }
if ($code -ne 0) {
    throw "Upload failed (exit code $code). Nothing was recorded."
}
$itemId = ($out | Select-String -Pattern '^ITEM (\d+)$' | Select-Object -Last 1).Matches[0].Groups[1].Value
if ($isNew) {
    Set-Content -Path $idFile -Value $itemId -Encoding ascii
    Write-Host "New item created; commit $idFile."
}
Write-Host "https://steamcommunity.com/sharedfiles/filedetails/?id=$itemId"
