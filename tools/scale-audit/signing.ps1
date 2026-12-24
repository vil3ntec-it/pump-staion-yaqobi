# Run with pwsh. No production keys, accounts, or output files.
$ErrorActionPreference = 'Stop'
$workflow = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../../.github/workflows/build-native.yml')
$part = [regex]::Match($workflow, '(?ms)^          UPDATE_SIGNING_KEY: [^\r\n]+\r?\n          UPDATE_PUBLIC_KEY: [^\r\n]+\r?\n        run: \|\r?\n(?<body>.*?)(?=^      [^ ])')
if (!$part.Success) { throw 'Signing step missing' }
$run = [scriptblock]::Create($part.Groups['body'].Value.Replace("exit 0", "return"))
$dir = [IO.Directory]::CreateTempSubdirectory('signed-manifest-').FullName
$previousPrivate = $env:UPDATE_SIGNING_KEY
$previousPublic = $env:UPDATE_PUBLIC_KEY
$signer = [Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256)
$other = [Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256)
Push-Location $dir
try {
    New-Item -ItemType Directory rel | Out-Null
    [IO.File]::WriteAllText("$dir/rel/SHA256SUMS.txt", "synthetic manifest")
    $env:UPDATE_PUBLIC_KEY = [Convert]::ToBase64String($signer.ExportSubjectPublicKeyInfo())
    foreach ($case in 'missing','wrong','correct') {
        $env:UPDATE_SIGNING_KEY = switch ($case) {
            missing { '' }
            wrong { $other.ExportPkcs8PrivateKeyPem() }
            correct { $signer.ExportPkcs8PrivateKeyPem() }
        }
        $failed = $false
        try { & $run } catch { $failed = $true }
        if ($failed -ne ($case -ne 'correct')) { throw "Unexpected signing result for $case" }
        if ($failed -and (Test-Path rel/SHA256SUMS.txt.sig)) { throw 'Rejected signature left in output' }
    }
    $data = [IO.File]::ReadAllBytes("$dir/rel/SHA256SUMS.txt")
    $signature = [IO.File]::ReadAllBytes("$dir/rel/SHA256SUMS.txt.sig")
    if (!$signer.VerifyData($data,$signature,[Security.Cryptography.HashAlgorithmName]::SHA256)) { throw 'Verification failed' }
    $data[0] = 0
    if ($signer.VerifyData($data,$signature,[Security.Cryptography.HashAlgorithmName]::SHA256)) { throw 'Modified manifest accepted' }
    Write-Output 'PASS missing, mismatched, valid and modified manifest'
} finally {
    Pop-Location
    $env:UPDATE_SIGNING_KEY = $previousPrivate
    $env:UPDATE_PUBLIC_KEY = $previousPublic
    $signer.Dispose()
    $other.Dispose()
}
