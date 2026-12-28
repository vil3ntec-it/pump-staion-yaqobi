# Run with pwsh. No production keys, accounts, or output files.
$ErrorActionPreference = 'Stop'
$workflow = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../../.github/workflows/build-native.yml')
$part = [regex]::Match($workflow, '(?ms)^          UPDATE_SIGNING_KEY: [^\r\n]+\r?\n          UPDATE_PUBLIC_KEY: [^\r\n]+\r?\n        run: \|\r?\n(?<body>.*?)(?=^      [^ ])')
if (!$part.Success) { throw 'Signing step missing' }
$run = [scriptblock]::Create($part.Groups['body'].Value.Replace("exit 0", "return"))
$dir = [IO.Directory]::CreateTempSubdirectory('signed-manifest-').FullName
$previousSignature = $env:UPDATE_SIGNATURE
$env:UPDATE_SIGNATURE = $null
$previousPrivate = $env:UPDATE_SIGNING_KEY
$previousPublic = $env:UPDATE_PUBLIC_KEY
$signer = [Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256)
$other = [Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256)
Push-Location $dir
try {
    New-Item -ItemType Directory rel | Out-Null
    [IO.File]::WriteAllText("$dir/rel/SHA256SUMS.txt", "synthetic manifest")
    $env:UPDATE_PUBLIC_KEY = [Convert]::ToBase64String($signer.ExportSubjectPublicKeyInfo())
    if ($IsWindows) {
        $names = 'Setup.exe','Portable.exe','Windows.zip','Windows-x86.zip','app-0123abcd.zip','app-fedcba98.zip'
        $lines = $names | ForEach-Object { ('a' * 64) + '  PumpYaqobi-' + $_ }
        $fixture = [Text.Encoding]::UTF8.GetBytes(($lines -join "`n") + "`n")
        $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($fixture))
        [IO.File]::WriteAllBytes("$dir/fixture.txt",$fixture)
        $keyBytes = $signer.ExportPkcs8PrivateKey()
        try {
            [IO.File]::WriteAllBytes("$dir/fixture.dpapi", [Security.Cryptography.ProtectedData]::Protect($keyBytes,$null,'CurrentUser'))
        } finally { [Array]::Clear($keyBytes) }
        $options = @{Manifest="$dir/fixture.txt"; KeyFile="$dir/fixture.dpapi"; PublicKey=$env:UPDATE_PUBLIC_KEY}
        $reply = & "$PSScriptRoot/sign-update.ps1" @options -ExpectedSha256 $digest
        if (!$signer.VerifyData($fixture,[Convert]::FromBase64String($reply),[Security.Cryptography.HashAlgorithmName]::SHA256)) { throw 'Invalid offline signature' }
        $failed = $false
        try { & "$PSScriptRoot/sign-update.ps1" @options -ExpectedSha256 ('0' * 64) } catch { $failed = $true }
        if (!$failed) { throw 'Accepted wrong artifact' }
        Write-Output 'PASS protected synthetic signing key and independent digest check'
    }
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
    $env:UPDATE_SIGNING_KEY = $null
    $env:UPDATE_SIGNATURE = [Convert]::ToBase64String($signature)
    Remove-Item -LiteralPath "$dir/rel/SHA256SUMS.txt.sig"
    & $run
    if ([Convert]::ToBase64String([IO.File]::ReadAllBytes("$dir/rel/SHA256SUMS.txt.sig")) -cne $env:UPDATE_SIGNATURE) { throw 'Detached signature changed' }
    Remove-Item -LiteralPath "$dir/rel/SHA256SUMS.txt.sig"
    foreach ($case in 'wrong','short','ambiguous','changed') {
        $env:UPDATE_SIGNING_KEY = $null
        $env:UPDATE_SIGNATURE = [Convert]::ToBase64String($signature)
        switch ($case) {
            wrong { $env:UPDATE_SIGNATURE = [Convert]::ToBase64String($other.SignData($data,[Security.Cryptography.HashAlgorithmName]::SHA256)) }
            short { $env:UPDATE_SIGNATURE = 'IQ==' }
            ambiguous { $env:UPDATE_SIGNING_KEY = $signer.ExportPkcs8PrivateKeyPem() }
            changed { [IO.File]::AppendAllText("$dir/rel/SHA256SUMS.txt", "x") }
        }
        $failed = $false
        try { & $run } catch { $failed = $true }
        if (!$failed -or (Test-Path rel/SHA256SUMS.txt.sig)) { throw "Accepted unsafe response: $case" }
    }
    $data[0] = 0
    if ($signer.VerifyData($data,$signature,[Security.Cryptography.HashAlgorithmName]::SHA256)) { throw 'Modified manifest accepted' }
    Write-Output 'PASS missing, mismatched, valid, modified, detached, truncated and ambiguous signatures'
} finally {
    Pop-Location
    $env:UPDATE_SIGNATURE = $previousSignature
    $env:UPDATE_SIGNING_KEY = $previousPrivate
    $env:UPDATE_PUBLIC_KEY = $previousPublic
    $signer.Dispose()
    $other.Dispose()
}
