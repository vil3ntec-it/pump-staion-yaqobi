param(
    [Parameter(Mandatory)][string] $Server,
    [Parameter(Mandatory)][string] $PgBin,
    [switch] $Scale,
    [switch] $Backlog,
    [ValidateRange(1, 100)][int] $ParallelStations = 50
)
# Run in a fresh pwsh process with PostgreSQL 17 binaries and a test-only checkout.
$ErrorActionPreference = 'Stop'
$Server = (Resolve-Path -LiteralPath $Server).Path
$PgBin = (Resolve-Path -LiteralPath $PgBin).Path
$env:PATH = "$PgBin;$env:PATH"
$env:NODE_ENV = 'test'
$env:PUMP_BOT_DIR = (Resolve-Path "$PSScriptRoot/../../telegram-bot").Path
$env:SCALE = '100'
$env:SCALE_PAR = [string]$ParallelStations
$tests = if ($Scale) { 'test/pump-scale.test.js' } else {
    'test/pump-account.test.js test/pump-isolation.test.js test/pump-device.test.js test/pump-public.test.js test/role-route-isolation.test.js test/sync-outage.test.js test/sync-v1.test.js test/sync-v1-ack-cursor.test.js test/sync-resend-dropped.test.js test/sync-keep-local.test.js test/sync-device-bind.test.js test/sync-s26-offline-2g.test.js'.Split(' ')
}
Set-Location -LiteralPath $Server
if (Test-Path -LiteralPath '.env') { throw 'Use a separate checkout without a server .env' }
foreach ($file in $tests) {
    if (!(Test-Path -LiteralPath $file)) { throw "Missing $file" }
}
$p = [IO.Directory]::CreateTempSubdirectory('station-pg-').FullName
Write-Host "Test directory $p"
$env:PGPASSWORD = [guid]::NewGuid().ToString('N')
[IO.File]::WriteAllText("$p/password.txt", $env:PGPASSWORD)
try {
    initdb -D "$p/data" -U pumpqa --pwfile="$p/password.txt" -A scram-sha-256 -E UTF8 --locale=C > "$p/init.log"
    if ($LASTEXITCODE) { throw 'initdb failed' }
} finally { Remove-Item -LiteralPath "$p/password.txt" }
$port = Get-Random -Minimum 50000 -Maximum 58000
pg_ctl -D "$p/data" -o "-p $port -h 127.0.0.1 -c shared_buffers=32MB" -w -l "$p/server.log" start
if ($LASTEXITCODE) { throw 'Cluster start failed' }
try {
    $location = psql -X -h 127.0.0.1 -p $port -U pumpqa -d postgres -Atc 'SHOW data_directory'
    if ($LASTEXITCODE -or [IO.Path]::GetFullPath($location) -ne [IO.Path]::GetFullPath("$p/data")) {
        throw 'Wrong test cluster'
    }
    createdb -h 127.0.0.1 -p $port -U pumpqa pump_test
    if ($LASTEXITCODE) { throw 'createdb failed' }
    $env:TEST_DATABASE_URL = "postgresql://pumpqa:$($env:PGPASSWORD)@127.0.0.1:$port/pump_test"
    $env:DATABASE_URL = $env:TEST_DATABASE_URL
    if ($Backlog) {
        $env:PUMP_FRESH_CLUSTER = "$p/data"
        node "$PSScriptRoot/server-backlog.cjs" *> "$p/result.log"
    } elseif ($Scale) {
        $env:PUMP_TEST_METRICS = $p
        node --require "$PSScriptRoot/http-timing.cjs" test/pump-scale.test.js *> "$p/result.log"
    } else {
        node --test --test-concurrency=1 @tests *> "$p/result.log"
    }
    $rc = $LASTEXITCODE
    Get-Content "$p/result.log" | Select-String '^ℹ (tests|pass|fail|skipped|duration)|^# (tests|pass|fail|skipped)'
    if ($rc) { throw 'Server tests failed' }
} finally {
    pg_ctl -D "$p/data" -m fast -w -t 180 stop
    if ($LASTEXITCODE) { Write-Warning "Check cluster shutdown in $p/server.log" }
}
