#Requires -Version 7.2
param(
    [string]$GameRepo = "$PSScriptRoot/../../SidneyHarbor/SidneyHarbor",
    [ValidatePattern('^[a-f0-9]{40}$')][string]$ReleaseCommit
)
$ErrorActionPreference = 'Stop'
$checkout = (Resolve-Path -LiteralPath $GameRepo).Path
$branch = 'SidneyHarbourMain'
$repository = 'RafaelAlvizo/SidneyHarbour'

function Read-Git([string[]]$Arguments) {
    $result = & git -C $checkout @Arguments
    if ($LASTEXITCODE -ne 0 -or !$result) { throw 'Could not verify the Unity checkout or its remote branch.' }
    return ($result -join [Environment]::NewLine).Trim()
}

$origin = Read-Git @('remote','get-url','origin')
if ($origin -notmatch '^(?:https://github\.com/|git@github\.com:|ssh://git@github\.com/)RafaelAlvizo/SidneyHarbour(?:\.git)?/?$') {
    throw "Expected origin to point to $repository."
}
if ((Read-Git @('branch','--show-current')) -cne $branch) { throw "Use a Unity checkout on $branch." }
$head = Read-Git @('rev-parse','--verify','HEAD')
$remote = Read-Git @('ls-remote','--exit-code','--heads','origin',"refs/heads/$branch")
$tip = ($remote -split '\s+')[0]
if ($ReleaseCommit) {
    if ($head -cne $ReleaseCommit) { throw 'The tested release commit must match the checkout.' }
    & git -C $checkout merge-base --is-ancestor $ReleaseCommit $tip
    if ($LASTEXITCODE -ne 0) { throw "Fetch origin/$branch and verify that the tested commit belongs to its history." }
} elseif ($tip -cne $head) { throw "The Unity checkout differs from origin/$branch. Sync the release checkout and rebuild." }

# Unity's release.ps1 records the build source before it finishes the release folder.
# version.txt alone can be rewritten when rechecking an older build with -SkipBuild.
$release = Join-Path $checkout 'Builds/Release'
$built = ConvertFrom-StringData (Get-Content -LiteralPath "$release/built-from.txt" -Raw)
$player = ConvertFrom-StringData (Get-Content -LiteralPath "$release/windows/version.txt" -Raw)
if ($built.version -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$' -or
    $built.version -ne $player.version -or $built.source -notmatch '^[a-f0-9]{4,40}$' -or
    $built.source -cne $player.commit -or (Read-Git @('rev-parse','--verify',($built.source + '^{commit}'))) -cne $head) {
    throw "The Unity release does not match origin/$branch. Build a fresh release with Tools/release.ps1."
}
[pscustomobject]@{ Repository = $repository; Branch = $branch; Commit = $head; Version = $built.version }
