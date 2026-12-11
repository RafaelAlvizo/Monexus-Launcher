# PowerShell 7 on Windows. Dot-source to use the repository-local .NET toolchain.
#Requires -Version 7.2
$ErrorActionPreference = 'Stop'
$Repo = Split-Path $PSScriptRoot
$Work = Join-Path $Repo '.work'
foreach ($dir in 'temp','cli','nuget','http','tools') {
    [void][IO.Directory]::CreateDirectory((Join-Path $Work $dir))
}
$env:TEMP = $env:TMP = Join-Path $Work 'temp'
$env:DOTNET_CLI_HOME = Join-Path $Work 'cli'
$env:NUGET_PACKAGES = Join-Path $Work 'nuget'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $Work 'http'
$env:NUGET_PLUGINS_CACHE_PATH = Join-Path $Work 'plugins'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $Work 'bundle'
$env:DOTNET_ROOT = Join-Path $Work 'sdk'
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
$Dotnet = Join-Path $env:DOTNET_ROOT 'dotnet.exe'
$Vpk = Join-Path $Work 'tools/vpk.exe'
$VpkVersion = '1.2.161'
function Invoke-Checked([string]$Program, [string[]]$Arguments) {
    & $Program @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Program exited with code $LASTEXITCODE" }
}
function Get-ReleaseCertificate([string]$Thumbprint) {
    if (-not $Thumbprint) {
        $Thumbprint = (Get-Content -LiteralPath (Join-Path $Work 'test-signer.txt') -Raw).Trim()
    }
    if ($Thumbprint -notmatch '^[A-Fa-f0-9]{40}$') { throw 'Expected a certificate thumbprint.' }
    $cert = Get-Item -LiteralPath "Cert:\CurrentUser\My\$Thumbprint"
    if (-not $cert.HasPrivateKey) { throw 'The manifest signing key is unavailable.' }
    return $cert
}
function Save-SignedFeed([byte[]]$Payload, [string]$Path, $Certificate) {
    $prefix = [Text.Encoding]::UTF8.GetBytes([IO.Path]::GetFileName($Path) + [char]10)
    $rsa = [Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($Certificate)
    try {
        $sig = $rsa.SignData([byte[]]($prefix + $Payload), 'SHA256', [Security.Cryptography.RSASignaturePadding]::Pkcs1)
    } finally { $rsa.Dispose() }
    $envelope = @{ Payload = [Convert]::ToBase64String($Payload); Signature = [Convert]::ToBase64String($sig) }
    $tmp = "$Path.$([guid]::NewGuid()).tmp"
    [IO.File]::WriteAllText($tmp, ($envelope | ConvertTo-Json -Compress))
    [IO.File]::Move($tmp, $Path, $true)
}
