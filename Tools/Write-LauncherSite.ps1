#Requires -Version 7.2
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
$source = Join-Path (Split-Path $PSScriptRoot) 'site'
$page = [IO.File]::ReadAllText((Join-Path $source 'index.html'))
# The static public page uses itch.io. The packaged edition includes the installer next to the page.
$variants = [regex]'(?s)<div data-itch>.*?</div>\s*<template data-launcher>\s*(.*?)\s*</template>'
$page = $variants.Replace($page, '$1')
if ($page.Contains('data-itch') -or $page.Contains('data-launcher') -or !$page.Contains('href="downloads/SidneyHarbourSetup.exe"')) {
    throw 'The launcher download sections are missing or incomplete.'
}
[void][IO.Directory]::CreateDirectory((Join-Path $Destination 'assets'))
[IO.File]::WriteAllText((Join-Path $Destination 'index.html'), $page)
Copy-Item -LiteralPath (Join-Path $source 'site.css') -Destination $Destination -Force
Copy-Item -Path "$source/assets/*" -Destination (Join-Path $Destination 'assets') -Force
