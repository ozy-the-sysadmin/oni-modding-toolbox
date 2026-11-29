<#
.SYNOPSIS
  Art jobs for an image model (Gemini): template sheets, cutting the returned image into game parts, rendering frames,
  the animated preview. The process: the oni-modding skill, reference/art-with-gemini.md.

.EXAMPLE
  art.ps1 template -Job _previews\art\zombie-walk\hands.job.json
  art.ps1 cut -Layout _previews\art\zombie-walk\hands.layout.json -Image $env:USERPROFILE\Downloads\Gemini_Generated_Image.png
  art.ps1 cut -Layout ... -Image ... -Only hand_a,hand_c        # redo: re-cut these slots, keep the others
  art.ps1 render -Data _previews\art\zombie-walk\game -Anim floor_floor_1_0_loop -Frames 0,4,8,12 -Out walk.png
  art.ps1 preview -Dir _previews\art\zombie-walk                # writes preview.html next to the job's job.js
  art.ps1 key -Image concept.jpg -Out concept.png -Background white   # green out of a whole image
  art.ps1 latest                                                # newest image in Downloads (what the owner just saved)
#>
param(
  [Parameter(Mandatory, Position = 0)][ValidateSet('template', 'cut', 'key', 'render', 'preview', 'latest')][string]$Command,
  [string]$Job, [string]$Layout, [string]$Image, [string]$Out, [string]$Only,
  [string]$Data, [string]$Anim, [string]$Frames = '0', [double]$Scale = 1, [string]$Parts, [string]$Dir, [string]$Background,
  [int]$KeyLow = 25, [int]$KeyHigh = 100
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing, System.Web.Extensions
if (-not ('ArtTools' -as [type])) {
  Add-Type -Path (Join-Path $PSScriptRoot 'ArtTools.cs') -ReferencedAssemblies System.Drawing, System.Web.Extensions, System.Core
}
function Full([string]$p) {
  if (-not $p) { return $null }
  if (-not [IO.Path]::IsPathRooted($p)) { $p = Join-Path (Get-Location).ProviderPath $p }
  [IO.Path]::GetFullPath($p)
}

switch ($Command) {
  'template' {
    $j = Full $Job
    $o = if ($Out) { Full $Out } else { Split-Path $j }
    [ArtTools]::Template($j, $o)
  }
  'cut' {
    $l = Full $Layout
    if (-not $Image) { $Image = (& $PSCommandPath latest) }
    $name = (Split-Path $l -Leaf) -replace '\.layout\.json$', ''
    $o = if ($Out) { Full $Out } else { Join-Path (Split-Path $l) "parts" }
    Write-Output "cutting $Image by $name into $o"
    [ArtTools]::Cut($l, (Full $Image), $o, $Only, $KeyLow, $KeyHigh)
    Write-Output "check: $(Join-Path $o '_check.png')"
  }
  'key' {
    [ArtTools]::KeyImage((Full $Image), (Full $Out), $Background, $KeyLow, $KeyHigh)
  }
  'render' {
    [ArtTools]::Render((Full $Data), $Anim, $Frames, $Scale, (Full $Parts), (Full $Out))
  }
  'preview' {
    $d = Full $Dir
    Copy-Item (Join-Path $PSScriptRoot 'preview.html') (Join-Path $d 'preview.html') -Force
    Write-Output (Join-Path $d 'preview.html')
  }
  'latest' {
    $dl = Join-Path $env:USERPROFILE 'Downloads'
    $f = Get-ChildItem "$dl\*" -File -Include *.png, *.jpg, *.jpeg, *.webp | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $f) { throw "no image in $dl" }
    $f.FullName
  }
}


