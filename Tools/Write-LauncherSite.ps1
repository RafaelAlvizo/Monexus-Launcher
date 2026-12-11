#Requires -Version 7.2
param([Parameter(Mandatory)][string]$Destination, [switch]$UnsignedBeta)
$ErrorActionPreference = 'Stop'
$source = Join-Path (Split-Path $PSScriptRoot) 'site'
$page = [IO.File]::ReadAllText((Join-Path $source 'index.html'))
if (!(Test-Path -LiteralPath (Join-Path $Destination 'downloads/SidneyHarbourSetup.exe') -PathType Leaf)) {
    throw 'Place the packaged launcher installer in the downloads directory before enabling the link.'
}
$edition = [regex]'(?s)<span class="file" data-edition>.*?</span>'
if ($edition.Matches($page).Count -ne 1) { throw 'Missing launcher edition label.' }
if (!$UnsignedBeta) {
    $page = $edition.Replace($page, '<span class="file">SidneyHarbourSetup.exe · 64-bit Windows</span>')
}
[void][IO.Directory]::CreateDirectory((Join-Path $Destination 'assets'))
[IO.File]::WriteAllText((Join-Path $Destination 'index.html'), $page)
Copy-Item -LiteralPath (Join-Path $source 'site.css') -Destination $Destination -Force
Copy-Item -Path "$source/assets/*" -Destination (Join-Path $Destination 'assets') -Force
