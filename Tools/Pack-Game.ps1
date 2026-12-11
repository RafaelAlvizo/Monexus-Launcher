#Requires -Version 7.2
param(
    [string]$BuildDir,
    [string]$GameId = 'sidney-harbour',
    [ValidatePattern('^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$')][string]$ReleaseVersion,
    [string]$ChannelDir = "$PSScriptRoot/../artifacts/local/channel",
    [string]$ManifestThumbprint,
    [ValidatePattern('^[A-Fa-f0-9]{40}$')][string]$CodeSignThumbprint,
    [string]$SignTool = 'signtool.exe',
    [uri]$TimestampUrl = 'http://timestamp.digicert.com',
    [string]$GameRepo,
    [ValidatePattern('^[a-f0-9]{40}$')][string]$ReleaseCommit
)
. "$PSScriptRoot/Environment.ps1"
$games = @(Get-Content "$Repo/Launcher/games.json" -Raw | ConvertFrom-Json | Where-Object Id -ceq $GameId)
if ($games.Count -ne 1) { throw "Unknown or duplicate library game: $GameId" }
$game = $games[0]
$isHarbour = $GameId -ceq 'sidney-harbour'
if (!$isHarbour -and (!$BuildDir -or !$ReleaseVersion -or $GameRepo -or $ReleaseCommit)) {
    throw 'A library game requires its own -BuildDir and -ReleaseVersion.'
}
if ($isHarbour -and $ReleaseVersion) { throw 'The Sidney Harbour version comes from its Unity release stamp.' }
if (!$BuildDir) {
    if (!$GameRepo) { $GameRepo = "$PSScriptRoot/../../SidneyHarbor/SidneyHarbor" }
    $BuildDir = Join-Path $GameRepo 'Builds/Release/windows'
}
$build = (Resolve-Path -LiteralPath $BuildDir).Path
$sourceInfo = $null
if ($isHarbour -and !$GameRepo -and $build -match '^(.*)[\\/]Builds[\\/]Release[\\/]windows$' -and (Test-Path -LiteralPath "$($Matches[1])/.git")) {
    $GameRepo = $Matches[1]
}
if ($GameRepo) {
    $expected = (Resolve-Path -LiteralPath (Join-Path $GameRepo 'Builds/Release/windows')).Path
    if ($build -ne $expected) { throw 'The selected build must belong to the selected Unity checkout.' }
    $sourceArgs = @{ GameRepo = $GameRepo }
    if ($ReleaseCommit) { $sourceArgs.ReleaseCommit = $ReleaseCommit }
    $sourceInfo = & "$PSScriptRoot/Get-GameReleaseSource.ps1" @sourceArgs
} elseif ($isHarbour -and ($ManifestThumbprint -or $CodeSignThumbprint -or $ReleaseCommit)) {
    throw 'Use -GameRepo for a signed release from SidneyHarbourMain. A standalone -BuildDir is for local test packages.'
}
$cert = Get-ReleaseCertificate $ManifestThumbprint
$dest = [IO.Directory]::CreateDirectory([IO.Path]::GetFullPath($ChannelDir)).FullName
if (($dest + '\').StartsWith($build.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Place the channel outside the Unity build.' }
$required = @($game.Executable) + @($game.RequiredFiles)
if ($isHarbour) { $required += 'version.txt','ATTRIBUTIONS.md' }
foreach ($file in $required) {
    if (-not [IO.File]::Exists((Join-Path $build $file))) { throw "Incomplete game release. Missing $file" }
}
$version = $ReleaseVersion
if ($isHarbour) {
    $assembly = [IO.File]::ReadAllBytes((Join-Path $build 'SidneyHarbor_Data/Managed/Assembly-CSharp.dll'))
    if (-not [Text.Encoding]::Latin1.GetString($assembly).Contains('SidReleaseGuard')) { throw 'Use the SIDNEY_RELEASE build made with Tools/release.ps1.' }
    $stamp = Get-Content -LiteralPath (Join-Path $build 'version.txt') -Raw
    if ($stamp -notmatch '(?m)^version=((?:0|[1-9]\d*)\.(?:0|[1-9]\d*)\.(?:0|[1-9]\d*))\r?$') { throw 'Invalid release version.txt.' }
    $version = $Matches[1]
}
$items = @(Get-ChildItem -LiteralPath $build -Force -Recurse)
foreach ($item in $items) {
    if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.Name -match '^(UserData|RuntimeData|accounts|Reports|LocalToolData|\.itch|\.git|.*\.local\.txt|\.env.*|sidney_account\.json|sidney_save.*\.json|sidney_settings\.json|sidney_restriction\.json|Play\.cmd|build-info\.txt|.*\.log|.*\.pdb|.*_DoNotShip|.*_ButDontShipItWithYourGame)$') {
        throw "The release contains a development or private file: $($item.FullName)"
    }
}
$filename = "$($game.PackagePrefix)-$version.zip"
$package = Join-Path $dest $filename
if (Test-Path -LiteralPath $package) { throw "Package $filename already exists. Use a new version or clean test channel." }
$tmp = "$package.$([guid]::NewGuid()).tmp"
$signedCopy = $null
try {
    if ($CodeSignThumbprint) {
        $signedCopy = Join-Path $Work ('signed-game-' + [guid]::NewGuid().ToString('N'))
        Copy-Item -LiteralPath $build -Destination $signedCopy -Recurse -Force
        $build = $signedCopy
        $player = Join-Path $build $game.Executable
        Invoke-Checked $SignTool @('sign','/sha1',$CodeSignThumbprint,'/fd','SHA256','/tr',$TimestampUrl.AbsoluteUri,'/td','SHA256',$player)
        Invoke-Checked $SignTool @('verify','/pa',$player)
        $items = @(Get-ChildItem -LiteralPath $build -Recurse -Force)
    }
    [IO.Compression.ZipFile]::CreateFromDirectory($build, $tmp, [IO.Compression.CompressionLevel]::Fastest, $false)
    $manifest = [ordered]@{
        Version = $version
        FileName = $filename
        Size = (Get-Item $tmp).Length
        InstalledSize = [long](($items | Where-Object { -not $_.PSIsContainer } | Measure-Object Length -Sum).Sum)
        SHA256 = (Get-FileHash -LiteralPath $tmp -Algorithm SHA256).Hash
    }
    if ($sourceInfo) {
        $confirmed = & "$PSScriptRoot/Get-GameReleaseSource.ps1" @sourceArgs
        if ($confirmed.Commit -cne $sourceInfo.Commit -or $confirmed.Version -ne $version -or $sourceInfo.Version -ne $version) {
            throw 'The Unity release changed during packaging. Retry with a stable build.'
        }
        $manifest['Source'] = $confirmed
    }
    [IO.File]::Move($tmp, $package)
    Save-SignedFeed ([Text.Encoding]::UTF8.GetBytes(($manifest | ConvertTo-Json -Compress))) (Join-Path $dest $game.Manifest) $cert
    Write-Host "Game $version ready in $dest"
} finally {
    if ([IO.File]::Exists($tmp)) { [IO.File]::Delete($tmp) }
    if ($signedCopy -and (Test-Path -LiteralPath $signedCopy)) {
        $target = (Resolve-Path -LiteralPath $signedCopy).Path
        if ((Split-Path $target) -eq (Resolve-Path $Work).Path -and (Split-Path $target -Leaf) -match '^signed-game-[0-9a-f]{32}$') {
            Remove-Item -LiteralPath $target -Recurse -Force
        }
    }
}
