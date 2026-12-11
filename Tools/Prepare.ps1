#Requires -Version 7.2
. "$PSScriptRoot/Environment.ps1"
if (-not (Test-Path -LiteralPath $Dotnet)) {
    $sdk = '10.0.405'
    $zip = Join-Path $Work 'sdk.zip'
    $url = "https://builds.dotnet.microsoft.com/dotnet/Sdk/$sdk/dotnet-sdk-$sdk-win-x64.zip"
    $hash = '0f6f74b00a3a610520f722ae54ef00fdd5039df797eae23f42ed705a0d7d156759ca4aedbf888f5039d60d75e9a547e330e03e3f73a567a06c519fb09237c282'
    Invoke-Checked curl.exe @('--fail','--location','--retry','2','--output',$zip,$url)
    if ((Get-FileHash $zip -Algorithm SHA512).Hash -ne $hash) { throw 'The .NET SDK checksum did not match.' }
    [void][IO.Directory]::CreateDirectory($env:DOTNET_ROOT)
    Invoke-Checked tar.exe @('-xf',$zip,'-C',$env:DOTNET_ROOT)
}
if (-not (Test-Path $Vpk)) {
    Invoke-Checked $Dotnet @('tool','install','vpk','--tool-path',(Split-Path $Vpk),'--version',$VpkVersion)
}
& $Vpk -h | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Velopack CLI failed to start.' }
