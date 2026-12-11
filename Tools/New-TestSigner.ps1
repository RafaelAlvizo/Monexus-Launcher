#Requires -Version 7.2
. "$PSScriptRoot/Environment.ps1"
$path = Join-Path $Work 'test-signer.txt'
if (Test-Path $path) {
    (Get-ReleaseCertificate).Thumbprint
    return
}
$cert = New-SelfSignedCertificate -Type Custom -Subject 'CN=Sidney Harbour Local Feed Test' -CertStoreLocation Cert:\CurrentUser\My -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 -KeyUsage DigitalSignature -KeyExportPolicy NonExportable -NotAfter (Get-Date).AddYears(2)
[IO.File]::WriteAllText($path, $cert.Thumbprint)
$cert.Thumbprint
