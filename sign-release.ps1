param(
    [Parameter(Mandatory=$true)][string]$CertificateThumbprint,
    [string]$TimestampUrl = 'http://timestamp.digicert.com'
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$signTool = 'C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64\signtool.exe'
$app = Join-Path $root 'bin\Release\SwiftSweep.exe'
$installer = Join-Path $root 'Installer\bin\Release\SwiftSweep-Release-1-Setup.exe'
if (-not (Test-Path $signTool)) { throw "signtool.exe not found: $signTool" }
& (Join-Path $root 'build-release.bat')
if ($LASTEXITCODE -ne 0) { throw 'Application build failed.' }
& $signTool sign /sha1 $CertificateThumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $app
if ($LASTEXITCODE -ne 0) { throw 'Application signing failed.' }
try {
    $env:SWIFTSWEEP_SKIP_APP_BUILD = '1'
    & (Join-Path $root 'build-installer.bat')
    if ($LASTEXITCODE -ne 0) { throw 'Installer build failed.' }
} finally {
    Remove-Item Env:\SWIFTSWEEP_SKIP_APP_BUILD -ErrorAction SilentlyContinue
}
& $signTool sign /sha1 $CertificateThumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $installer
if ($LASTEXITCODE -ne 0) { throw 'Installer signing failed.' }
& $signTool verify /pa /all $app
& $signTool verify /pa /all $installer
Write-Output "Signed release ready: $installer"
