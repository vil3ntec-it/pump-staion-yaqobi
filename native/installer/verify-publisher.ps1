#Requires -Version 7.0
# Independent of PYSEAL01 (copy integrity) and SHA256SUMS.sig (update identity).
# The pin is the public certificate's SHA-256 fingerprint, supplied by the release owner.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string[]] $Path,
    [Parameter(Mandatory)][ValidatePattern('^[a-fA-F0-9]{64}$')][string] $CertificateSha256
)
$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'Windows trust verification is required.' }
foreach ($file in $Path) {
    $item = Get-Item -LiteralPath $file -ErrorAction Stop
    if ($item.PSIsContainer -or $item.Extension -ne '.exe') { throw "Expected executable: $file" }
    $signature = Get-AuthenticodeSignature -LiteralPath $item.FullName
    if ($signature.Status -ne 'Valid' -or $signature.SignatureType -ne 'Authenticode') {
        throw "No valid embedded Windows publisher signature on $file ($($signature.Status))."
    }
    $cert = $signature.SignerCertificate
    if ($null -eq $cert -or $cert.GetCertHashString('SHA256') -ne $CertificateSha256) {
        throw "Unexpected publisher certificate on $file."
    }
    $eku = $cert.Extensions | Where-Object { $_.Oid.Value -eq '2.5.29.37' }
    if ('1.3.6.1.5.5.7.3.3' -notin $eku.EnhancedKeyUsages.Value) {
        throw "Missing code-signing usage on $file."
    }
    if ($null -eq $signature.TimeStamperCertificate) {
        throw "Missing timestamp on $file."
    }
    Write-Output "Verified Windows publisher on $($item.Name): $($cert.Subject)"
}
