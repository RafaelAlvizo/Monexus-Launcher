#Requires -Version 7.2
[CmdletBinding(DefaultParameterSetName='Local')]
param(
    [Parameter(Mandatory)][ValidatePattern('^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$')][string]$Version,
    [Parameter(ParameterSetName='Public',Mandatory)][switch]$Public,
    [Parameter(ParameterSetName='Beta',Mandatory)][switch]$UnsignedBeta,
    [Parameter(ParameterSetName='Public',Mandatory)][Parameter(ParameterSetName='Beta',Mandatory)][uri]$PublicChannelUrl,
    [Parameter(ParameterSetName='Public',Mandatory)][ValidatePattern('^[A-Fa-f0-9]{40}$')][string]$CodeSignThumbprint,
    [Parameter(ParameterSetName='Public')][uri]$TimestampUrl = 'http://timestamp.digicert.com',
    [Parameter(ParameterSetName='Local')][string]$LocalGameDirectory,
    [string]$ManifestThumbprint,
    [string]$ChannelDir
)
. "$PSScriptRoot/Environment.ps1"
$online = $Public -or $UnsignedBeta
if ($online -and (-not $ManifestThumbprint -or $PublicChannelUrl.Scheme -ne 'https' -or $PublicChannelUrl.UserInfo -or $PublicChannelUrl.Query -or $PublicChannelUrl.Fragment)) {
    throw 'A public channel requires a manifest signing certificate and an HTTPS directory URL.'
}
if (-not $ChannelDir) {
    $mode = if ($UnsignedBeta) { 'beta' } elseif ($Public) { 'public' } else { 'local' }
    $ChannelDir = Join-Path $Repo "artifacts/$mode/channel"
}
$dest = [IO.Directory]::CreateDirectory([IO.Path]::GetFullPath($ChannelDir)).FullName
$site = Join-Path (Split-Path $dest) 'site'
if ($online) {
    $location = $PublicChannelUrl.AbsoluteUri
} else {
    $location = $dest
    if ($LocalGameDirectory) { $LocalGameDirectory = [IO.Path]::GetFullPath($LocalGameDirectory) }
}
$cert = Get-ReleaseCertificate $ManifestThumbprint
$rsa = [Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPublicKey($cert)
try { $publicKey = [Convert]::ToBase64String($rsa.ExportSubjectPublicKeyInfo()) } finally { $rsa.Dispose() }
# A fresh publish directory prevents old config, symbols or files from entering the installer.
$run = Join-Path $Work ("pack-" + [guid]::NewGuid().ToString('N'))
$publish = Join-Path $run 'publish'
$releases = Join-Path $run 'releases'
$project = Join-Path $Repo 'Launcher/Launcher.csproj'
Push-Location $Repo
try {
    Invoke-Checked $Dotnet @('publish',$project,'-c','Release','-r','win-x64','--self-contained','true','-o',$publish,
        '-p:RestoreLockedMode=true','-p:PublishSingleFile=true','-p:IncludeNativeLibrariesForSelfExtract=true','-p:DebugType=None',"-p:Version=$Version")
    $settings = @{ Location = $location; PublicKey = $publicKey; LocalGameDirectory = $LocalGameDirectory }
    [IO.File]::WriteAllText((Join-Path $publish 'channel.json'), ($settings | ConvertTo-Json))
    $id = if ($online) { 'Monexus.SidneyHarbour' } else { 'Monexus.SidneyHarbour.Test' }
    $packArgs = @('pack','--packId',$id,'--packTitle','Sidney Harbour','--packAuthors','Monexus','--packVersion',$Version,
        '--packDir',$publish,'--outputDir',$releases,'--mainExe','SidneyHarbourLauncher.exe','--icon',"$Repo/Launcher/Assets/harbour.ico",
        '--runtime','win-x64','--shortcuts','StartMenuRoot','--delta','None')
    if ($Public) { $packArgs += @('--signParams',"/sha1 $CodeSignThumbprint /fd sha256 /tr $($TimestampUrl.AbsoluteUri) /td sha256") }
    Invoke-Checked $Vpk $packArgs
    $package = @(Get-ChildItem -LiteralPath $releases -Filter '*-full.nupkg' -File)
    $setup = @(Get-ChildItem -LiteralPath $releases -Filter '*-Setup.exe' -File)
    if ($package.Count -ne 1 -or $setup.Count -ne 1) { throw 'Unexpected Velopack output.' }
    $feed = [IO.File]::ReadAllBytes((Join-Path $releases 'releases.win.json'))
    $downloads = [IO.Directory]::CreateDirectory((Join-Path $site 'downloads')).FullName
    if ($Public) {
        $sig = Get-AuthenticodeSignature -LiteralPath $setup[0].FullName
        if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Thumbprint -ne $CodeSignThumbprint) { throw 'Setup signature verification failed.' }
    }
    $publishedPackage = Join-Path $dest $package[0].Name
    if (Test-Path -LiteralPath $publishedPackage) { throw "Version $Version already exists in this channel." }
    $installer = Join-Path $downloads 'SidneyHarbourSetup.exe'
    $temporaryInstaller = "$installer.$([guid]::NewGuid()).tmp"
    try {
        [IO.File]::Copy($setup[0].FullName, $temporaryInstaller)
        $deadline = [DateTime]::UtcNow.AddMinutes(2)
        while ($true) {
            try { [IO.File]::Move($temporaryInstaller, $installer, $true); break }
            catch {
                if ((($_.Exception.GetBaseException().HResult -band 65535) -notin 5,32,33) -or [DateTime]::UtcNow -gt $deadline) { throw }
                Start-Sleep -Seconds 2
            }
        }
    } finally { if ([IO.File]::Exists($temporaryInstaller)) { [IO.File]::Delete($temporaryInstaller) } }
    [IO.File]::Move($package[0].FullName, $publishedPackage)
    Save-SignedFeed $feed (Join-Path $dest 'launcher.json') $cert
    & "$PSScriptRoot/Write-LauncherSite.ps1" -Destination $site -UnsignedBeta:$UnsignedBeta
    Write-Host "Installer: $downloads\SidneyHarbourSetup.exe"
    Write-Host "Release channel: $dest"
} finally {
    Pop-Location
    $resolvedWork = [IO.Path]::GetFullPath($Work).TrimEnd('\') + '\'
    $resolvedRun = [IO.Path]::GetFullPath($run)
    if ($resolvedRun.StartsWith($resolvedWork,[StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $resolvedRun)) {
        Remove-Item -LiteralPath $resolvedRun -Recurse -Force
    }
}
