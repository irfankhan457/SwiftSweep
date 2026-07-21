param(
    [Parameter(Mandatory=$true)][string]$DownloadUrl,
    [Parameter(Mandatory=$true)][string]$Publisher,
    [string]$Version = '1.0.0.0',
    [string]$ReleaseNotesUrl = ''
)
$installer = Join-Path $PSScriptRoot 'Installer\bin\Release\SwiftSweep-Release-1-Setup.exe'
if (-not (Test-Path $installer)) { throw 'Build and sign the installer first.' }
$signature = Get-AuthenticodeSignature -LiteralPath $installer
if ($signature.Status -ne 'Valid') { throw "Installer signature is not trusted: $($signature.Status)" }
$manifest = [ordered]@{
    Version = $Version
    DownloadUrl = $DownloadUrl
    Sha256 = (Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash
    Publisher = $Publisher
    ReleaseNotesUrl = $ReleaseNotesUrl
    Mandatory = $false
}
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'update-manifest.json') -Encoding UTF8
Write-Output 'Signed update manifest metadata created: update-manifest.json'
