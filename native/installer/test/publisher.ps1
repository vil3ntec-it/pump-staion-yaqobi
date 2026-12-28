#Requires -Version 7.0
# The trusted sample is supplied by the local Windows SDK, never a test trust root.
[CmdletBinding()]
param([Parameter(Mandatory)][string] $SignedSdkTool, [Parameter(Mandatory)][string] $UnsignedApp)
$ErrorActionPreference = 'Stop'
$verify = Join-Path $PSScriptRoot '../verify-publisher.ps1'
$pin = (Get-AuthenticodeSignature -LiteralPath $SignedSdkTool).SignerCertificate.GetCertHashString('SHA256')
& $verify -Path $SignedSdkTool -CertificateSha256 $pin
function Assert-Rejected([string[]] $Files, [string] $Fingerprint, [string] $Reason) {
    try { & $verify -Path $Files -CertificateSha256 $Fingerprint }
    catch {
        if ($_.Exception.Message -notlike "*$Reason*") { throw }
        Write-Output "Rejected as expected: $Reason"
        return
    }
    throw "Publisher check accepted an invalid package: $Reason"
}
Assert-Rejected @($SignedSdkTool) ('0' * 64) 'Unexpected publisher'
Assert-Rejected @($SignedSdkTool, $UnsignedApp) $pin 'No valid embedded'
