# Windows PowerShell 7. Only run against a reviewed main build. The digest
# must come from the corresponding Actions artifact name, never the branch.
param(
    [Parameter(Mandatory)] [string] $Manifest,
    [Parameter(Mandatory)] [ValidatePattern('^[0-9a-fA-F]{64}$')] [string] $ExpectedSha256,
    [Parameter(Mandatory)] [string] $KeyFile,
    [Parameter(Mandatory)] [string] $PublicKey
)
$ErrorActionPreference = 'Stop'
$bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Manifest).Path)
if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) -ne $ExpectedSha256) {
    throw 'Manifest differs from the Actions build'
}
$text = [Text.Encoding]::UTF8.GetString($bytes)
$names = @('PumpYaqobi-Setup\.exe','PumpYaqobi-Portable\.exe','PumpYaqobi-Windows\.zip',
    'PumpYaqobi-Windows-x86\.zip','PumpYaqobi-app-[0-9a-f]{8}\.zip','PumpYaqobi-app-[0-9a-f]{8}\.zip')
$lines = $text.Split([char]10)
if ($lines.Count -ne 7 -or $lines[6] -or $lines[4].Substring(66) -ceq $lines[5].Substring(66)) {
    throw 'Expected the six distinct Windows assets'
}
for ($i = 0; $i -lt $names.Length; $i++) {
    if ($lines[$i] -cnotmatch ('^[a-f0-9]{64}  ' + $names[$i] + '$')) { throw 'Unexpected manifest entry' }
}
$key = [Security.Cryptography.ECDsa]::Create()
try {
    $encrypted = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $KeyFile).Path)
    $raw = [Security.Cryptography.ProtectedData]::Unprotect($encrypted, $null, 'CurrentUser')
    try {
        $read = 0
        $key.ImportPkcs8PrivateKey($raw, [ref]$read)
        if ($read -ne $raw.Length -or $key.ExportParameters($false).Curve.Oid.Value -ne '1.2.840.10045.3.1.7' -or
            [Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo()) -cne $PublicKey) { throw 'Wrong signing identity' }
    } finally { [Array]::Clear($raw) }
    $format = [Security.Cryptography.DSASignatureFormat]::IeeeP1363FixedFieldConcatenation
    $hash = [Security.Cryptography.HashAlgorithmName]::SHA256
    $sig = $key.SignData($bytes, $hash, $format)
    if (!$key.VerifyData($bytes, $sig, $hash, $format)) { throw 'Signature self-check failed' }
    [Convert]::ToBase64String($sig)
} finally { $key.Dispose() }
