# Fuel station reproducibility kit

Use only temporary synthetic data. Commands are relative to this repository. Use .NET 8 SDK, Node 24 with node:sqlite and Persian ICU calendar data, PowerShell 7 and an SSD. The measured runs used Windows x64. Reserve at least 40 GB for both large runs, WAL, retries and tools. Repeated runs create additional databases. Keep the machine plugged in. The large scripts check free space between chunks. No command needs a real customer file, account or URL.

```powershell
$env:TEMP=$env:TMP='D:\CodexWork\Temp'
$env:DOTNET_CLI_HOME='D:\CodexWork\Caches\dotnet'
$env:NUGET_PACKAGES='D:\CodexWork\Caches\nuget'
$dir="tools/scale-audit"
dotnet build $dir -c Release
$dll="$dir/bin/Release/net8.0/ScaleAudit.dll"
$export=(dotnet $dll schema | Select-Object -Last 1 | ConvertFrom-Json).result.dir
node "$dir/scale.cjs" "$export/schema.json" 10000,100000,1000000
node "$dir/scale.cjs" "$export/schema.json"
node "$dir/recovery.cjs"
dotnet $dll purchases 1000
dotnet $dll edits
dotnet $dll debts 300000
dotnet $dll lookup 25000
dotnet $dll lookup 300000
dotnet $dll operators 5
dotnet $dll operators 60
dotnet $dll soak 5
dotnet $dll queue 300000
# readMs, incomingMs and ackMs time local queue reads, receiver writes and source confirmations.
# batchApplyMs also includes mapping and intentional retries. No HTTP is involved here.
dotnet $dll restore 10000
dotnet $dll large 10
# Optional full backup and restore in a separate run. Reserve 70 GB or more.
dotnet $dll large 10 --backup
dotnet test "$dir/financial" -c Release
dotnet test native/PumpYaqobi.Tests -c Release --filter 'FullyQualifiedName~ScaleSafety|FullyQualifiedName~ParchaBackdate|FullyQualifiedName~WaraqPostingDb|FullyQualifiedName~History|FullyQualifiedName~Sync|FullyQualifiedName~Storage|FullyQualifiedName~Backup'
```

- Check each exit status and the terminal reconciliation row. A partial log is not evidence of success. Each fresh process writes NDJSON under its printed temporary directory. Retain results separately from large databases. Use a trusted schema from this build only. The DDL is executed locally. Never supply a database or customer export.
- For a baseline, copy just this tools subdirectory to the same relative path in an isolated checkout of a96d659. Build there with separate output directories. Compare identical sample sizes, runtime and hardware. Run sequentially on an idle PC for procurement decisions. Keep cold results separate. To probe drift, repeat the 60-second per-rate suite for hours, retaining each log. Restarted processes cannot establish absence of a process memory leak.
- `scale.cjs` strips the three new indexes during schema replay. The old and indexed prefix/blank probes run on the same file at 1M. The largest step rechecks the indexed plan. The final foreign-key check only covers the exported subset. Optional SALES_ONLY skips the debtor fixtures. Whole-liter aggregate SQL is only for the integer fixtures. It would truncate fractional liters in a real report.
- `large` creates a complete desktop ledger and seeds dated history in 10k SQL chunks. The argument selects 1–10 decimal GB **for the test**. It measures 100 normal calls to LedgerService.AddAsync at each threshold and 100 EF reads of the most recent 50 rows. These bypass UI rendering. Only measured writes generate sync operations. The final assertions check the total count, sale names and pending queue.
- `operators` runs 50 tasks over one factory with concurrent first-page queries. The duration is 1–60 seconds per rate, except the 2-second burst. Compare writeMs and fromDueMs. Future arrivals are reserved by workers, so this is a bounded generator. Reader activity ends after the last reservation. The rates are offered load, not guarantees.
- `lookup` takes a positive multiple of 1000. It tests selective name searches including the first compilation and posts one empty sheet eight times. It does not simulate a whole customer browser. The baseline materializes a large debtor graph on posting. Start with 25k.
- `debts` seeds accounts with one outstanding bill each in bounded chunks. Fifty tasks add distinct partial payments to one account. Reload and verify the balance, outbox and whole-ledger sum. The financial test project uses a temporary desktop AppHost per fixture.
- `soak` runs mixed local traffic for a requested number of one-minute rounds in the same process. Each round schedules 480 sales, 60 purchases, 60 fuel receipts, rolling totals and concurrent page delivery to a second SQLite database. Check both databases at the end. For a 24-hour run pass 1440 and provision space in advance.
- `queue` exercises the real local outbox and a second SQLite ledger, no transport. Every hundredth batch is replayed before ACK. The field duplicates counts attempted replay operations. It is **not** the number of duplicate rows found. `recovery.cjs` tests process exit with a WAL transaction still open. `restore` intentionally overwrites only its new test ledger.

## Optional local server tests

Use a separate test-only checkout of the matching Shop backend at 60f7504, with its server dependencies installed and the license and core test fixtures present. The service is a separate repository. Use an isolated test environment with no production .env, mail or bot secrets. The suite includes schema replacement in its own PostgreSQL database. The launcher creates a fresh loopback-only cluster with a random password, checks its directory and stops it afterwards. Output is kept in the temporary directory. Do not upload raw server logs as they may contain test credentials.

```powershell
pwsh -File tools/scale-audit/server.ps1 -Server D:\qa\shop\server -PgBin D:\qa\pgsql\bin
pwsh -File tools/scale-audit/server.ps1 -Server D:\qa\shop\server -PgBin D:\qa\pgsql\bin -Scale -ParallelStations 1
pwsh -File tools/scale-audit/server.ps1 -Server D:\qa\shop\server -PgBin D:\qa\pgsql\bin -Scale -ParallelStations 50
pwsh -File tools/scale-audit/server.ps1 -Server D:\qa\shop\server -PgBin D:\qa\pgsql\bin -Backlog
```

The regular mode exercises twelve existing suites including pg_dump and psql. Scale runs the existing station test in waves of 50, with a fetch timing preload writing only route-level statistics to http.ndjson. The expected refusal after unlinking a device is included in the non-2xx count. Backlog sends 300,000 generated changes, repeats 3,000 before pulling from a second cursor, and writes summary.ndjson. It verifies operation IDs indirectly through the duplicate acknowledgments and checks every row ID, quantity, price, date, fuel and name on readback. For each run check the exit status, summary and cluster shutdown. Keep the local PostgreSQL binaries on PATH only for the test process.

Archive only sanitized metrics. Testing customer hardware, WAN and physical power interruptions requires a separately provisioned lab.
