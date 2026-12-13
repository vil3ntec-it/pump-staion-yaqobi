param([Parameter(Mandatory)][string]$Launcher, [switch]$Window)
$ErrorActionPreference = 'Stop'
$launcherFile = (Resolve-Path -LiteralPath $Launcher).Path
$root = Join-Path ([IO.Path]::GetTempPath()) ('pump-usb-check-' + [guid]::NewGuid().ToString('N'))
$a = Join-Path $root 'فلش اول'
$b = Join-Path $root 'copy نقل'
$storage = 'PumpYaqobi-USB'
$null = New-Item -ItemType Directory -Path $a,$b
function Probe([string]$location, [string[]]$flags, [int]$expected = 0) {
    $file = Join-Path $location 'PumpYaqobi-Portable.exe'
    $p = Start-Process $file -ArgumentList ($flags + '--integrity') -WorkingDirectory $root -PassThru -WindowStyle Hidden
    try {
        if (!$p.WaitForExit(180000)) { $p.Kill(); throw 'Portable check timed out' }
        if ($p.ExitCode -ne $expected) { throw "Portable check returned $($p.ExitCode), expected $expected" }
    } finally { $p.Dispose() }
}
function OpenWindow([string]$location) {
    $file = Join-Path $location 'PumpYaqobi-Portable.exe'
    $boot = Start-Process $file -WorkingDirectory $root -PassThru -WindowStyle Hidden
    if (!$boot.WaitForExit(180000) -or $boot.ExitCode -ne 0) { throw 'Portable window launch failed' }
    $prefix = [IO.Path]::GetFullPath((Join-Path $location $storage)) + '\'
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $child = $null
    try {
        do {
            Start-Sleep -Milliseconds 250
            $child = Get-Process -Name PumpYaqobi -ErrorAction SilentlyContinue | Where-Object {
                $_.Path -and $_.Path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)
            } | Select-Object -First 1
            $db = Get-ChildItem -LiteralPath (Join-Path $prefix 'data') -Filter '*.db' -File -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
        } until (($child.MainWindowHandle -and $db) -or $watch.Elapsed.TotalSeconds -gt 60)
        if (!$child.MainWindowHandle -or !$db) { throw 'No real application window and database in the USB workspace' }
        Write-Host "Window opened with a local database in $($watch.ElapsedMilliseconds) ms"
    } finally {
        if ($child -and !$child.HasExited) {
            $null = $child.CloseMainWindow()
            if (!$child.WaitForExit(10000)) { $child.Kill(); $child.WaitForExit() }
        }
        $boot.Dispose()
    }
}
try {
    Copy-Item -LiteralPath $launcherFile -Destination $a
    $os = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture
    $arch = if ("$os" -eq 'X64') { 'x64' } else { 'x86' }
    Probe $a @()
    $workspace = Join-Path $a $storage
    $cache = Get-ChildItem $workspace -Directory -Filter "$arch-*" | Select-Object -First 1
    if (!$cache) { throw "Expected $arch for $os. Found $((Get-ChildItem $workspace -Directory).Name -join ', ')" }
    $ready = Join-Path $cache.FullName 'portable.ready'
    $stamp = (Get-Item $ready).LastWriteTimeUtc
    Probe $a @()
    if ((Get-Item $ready).LastWriteTimeUtc -ne $stamp) { throw 'Warm launch extracted the archive again' }
    Probe $a @('--portable-x86')
    if (!(Get-ChildItem $workspace -Directory -Filter 'x86-*')) { throw 'Missing x86 runtime' }
    if ($Window) { OpenWindow $a }
    $data = Join-Path $workspace 'data'
    $null = New-Item -ItemType Directory -Path $data -Force
    [IO.File]::WriteAllText((Join-Path $data 'portable-test.txt'), 'persistent')
    # The release file plus its workspace are sufficient on a second path.
    Copy-Item -LiteralPath $launcherFile -Destination $b
    Copy-Item -LiteralPath $workspace -Destination $b -Recurse
    if ($Window) {
        $sourceDb = Join-Path $data 'pump.db'
        $copyDb = Join-Path $b "$storage\data\pump.db"
        if (!(Test-Path $copyDb) -or (Get-FileHash $sourceDb).Hash -ne (Get-FileHash $copyDb).Hash) {
            throw 'The copied ledger differs from the closed original'
        }
    }
    # Simulate an interrupted copy which retained the ready marker and the executable.
    $dll = Join-Path $b "$storage\$($cache.Name)\PumpYaqobi.dll"
    [IO.File]::WriteAllBytes($dll, [byte[]](1,2))
    Probe $b @()
    if ((Get-FileHash $dll).Hash -ne (Get-FileHash (Join-Path $cache.FullName 'PumpYaqobi.dll')).Hash) {
        throw 'The launcher did not repair the incomplete copied runtime'
    }
    if ($Window) { OpenWindow $b }
    if ([IO.File]::ReadAllText((Join-Path $b "$storage\data\portable-test.txt")) -ne 'persistent') { throw 'Copy lost data' }
    $broken = Join-Path $root 'unwritable target'
    $null = New-Item -ItemType Directory $broken
    Copy-Item -LiteralPath $launcherFile -Destination $broken
    [IO.File]::WriteAllText((Join-Path $broken $storage), 'occupied')
    Probe $broken @() 1
    Write-Host 'Portable cold start, warm reuse, architecture selection, relocation and error handling passed.'
} finally {
    $verified = [IO.Path]::GetFullPath($root)
    if ([IO.Path]::GetDirectoryName($verified) -eq [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') -and
        [IO.Path]::GetFileName($verified) -match '^pump-usb-check-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $verified -Recurse -Force -ErrorAction SilentlyContinue
    }
}
