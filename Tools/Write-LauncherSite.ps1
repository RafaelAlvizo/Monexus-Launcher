#Requires -Version 7.2
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
$source = Join-Path (Split-Path $PSScriptRoot) 'site'
$page = [IO.File]::ReadAllText((Join-Path $source 'index.html'))
if (!(Test-Path -LiteralPath (Join-Path $Destination 'downloads/SidneyHarbourSetup.exe') -PathType Leaf)) {
    throw 'Place the packaged launcher installer in the downloads directory before enabling the link.'
}
$slot = [regex]'(?s)<div data-download-status>.*?</div>\s*<template data-launcher>\s*(.*?)\s*</template>'
if ($slot.Matches($page).Count -ne 1) { throw 'Missing launcher download slot.' }
$page = $slot.Replace($page, '$1')
[void][IO.Directory]::CreateDirectory((Join-Path $Destination 'assets'))
[IO.File]::WriteAllText((Join-Path $Destination 'index.html'), $page)
Copy-Item -LiteralPath (Join-Path $source 'site.css') -Destination $Destination -Force
Copy-Item -Path "$source/assets/*" -Destination (Join-Path $Destination 'assets') -Force
