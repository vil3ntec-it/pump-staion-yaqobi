# Desktop responsiveness and input verification

Use the Windows desktop .NET 8 SDK on an isolated machine. Run tests sequentially for latency comparisons. These probes create synthetic data under TEMP. Do not give them a customer database. Keep logs on the test drive. Run each CLI mode in its own process.

```powershell
$lab = Join-Path $env:TEMP ("receipt-check-" + [guid]::NewGuid())
New-Item -ItemType Directory -Path $lab | Out-Null
$env:TEMP = $env:TMP = $lab
dotnet publish native/PumpYaqobi.UiTests -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -p:PublishSingleFile=false -p:DebugType=none -p:DebugSymbols=false -o "$lab/pub"
if ($LASTEXITCODE) { throw 'Build failed' }
$exe = "$lab/pub/PumpYaqobi.UiTests.exe"
$env:PUMP_START_DELAY = '1'
& $exe receiptscale 1000 desktop type add
& $exe receiptscale 1000 desktop type filled
& $exe receiptscale 10000 desktop type filled
Remove-Item Env:PUMP_START_DELAY
& $exe receiptscale 1000 add
& $exe person
& $exe typeall
$env:PUMP_UI_INVENTORY = '1'
$env:PUMP_SCALE_ROWS = '1000000'
& $exe years
```

Check the exit code after each run. The receipt probe measures window navigation, first layout, entry into an editable account column, optional synthetic assignment and a commit verified from a new context. Times from dispatch through edit are cumulative from the click equivalent. Echo and verifiedWrite start at the edit. Typing here uses the actual editor Text property. Run typeall and keys separately for keyboard paths. Last-row scrolling uses the outer page scroll used by the desktop. The optional add case invokes a batch of 1,000 directly, beyond the usual add button. Desktop preserves the normal eight-second retention of recently visited grids. Without desktop, the existing test harness releases hidden grids immediately. Both matter. A headless layout does not measure monitor presentation time.

The years scenario records mounted controls by section and sub-section with PUMP_UI_INVENTORY. Counts are structural inventory, not proof of editing every field. The scale argument targets the seeded sales dataset, not a million records in each section. Inspect the log for exceptions, skips and slow operations independently of the exit code. The separate tools/directory-scale project measures the directory service, not a full table redraw.

## Reproduced on Windows x64, Core i7-7500U, 16 GB RAM

Same headless release harness with immediate grid release and 1,000 empty receipt rows. One run per build is shown, not a percentile or capacity guarantee. Load on this machine varied. The data below predates the final color-only adjustments.

| Metric (ms) | Before | After |
| --- | ---: | ---: |
| First editable cell | 1304.82 | 749.88 |
| Next visit with grid released | 1087.86 | 408.75 |
| Third visit with grid released | 1086.44 | 510.97 |
| Add 1,000 and refresh, separate stress run | 4497.72 | 479.47 |

FAIL at 300 ms for cold receipt entry. The initial measurement of the unmodified grid found 29 rows built and 708 + 295 ms spent measuring them. Bounding the extra rows and reducing template elements cut work to 19 realized rows at 1440 x 900. The pending receipt service still materializes the queue and computes totals over it. Do not extrapolate this test to millions of pending receipts. No change to the per-row rounding rule.

In a separate desktop-mode run during concurrent tests, first edit took 1253.13 ms. Two immediate reopens took 125.72 and 134.71 ms. Editor echo took 23.56, 2.37 and 1.50 ms. Write and readback took 113.89, 54.04 and 42.65 ms, respectively. The optional batch reconciled to 2,000 records. These are not steady-state percentiles.

## Windows publisher

The native update signature, copy-integrity seal and Windows publisher identity are independent. The optional WINDOWS_PUBLISHER_SHA256 repository variable is the public certificate fingerprint, never a private key. Configuring it enforces embedded, trusted and timestamped signatures on both application hosts, setup and portable launcher before packaging checksums. It does not sign anything. Without a pin the build explicitly reports verification unavailable. A CA-issued signing identity and a signed-installer compatible seal workflow are still required. Do not append a seal after Authenticode signing or append an Authenticode certificate after an EOF-only seal.

Run native/installer/test/publisher.ps1 with -SignedSdkTool pointing to the local SDK signtool.exe and -UnsignedApp to an unsigned test executable. It checks a known signed binary, rejects a mismatched pin and rejects unsigned content in a multi-file batch.

## Larger runs

Set PUMP_UI_INVENTORY=1 and PUMP_SCALE_ROWS=10000000 for the ten-million **sales** tier. At this size, run on a spare machine with at least 40 GB free for database, journal, snapshots and scratch files, monitor process working set, and stop the isolated probe if resources run low. MEMORY lines report working set and managed heap at checkpoints. The timer starts after seeding. An incomplete, over-budget or stopped run is a failure even if other checks look good. Check for two matching CHECK lines, FINISH and explicit exclusions. The separate tools/month-scale command with arguments 25000000 --window creates 25 million rows per ledger in four ledgers (100 million combined). Run it separately and allow at least 60 GB free.

A preliminary 10M run alongside the dense monthly probe hit the 30s history timeout, then the test was stopped by a 3500 MiB process guard. The initial checksum covered 10,000,000 distinct sale IDs, 124,995,029 liters, gross 7,749,691,798 and receipts 2,000,266,800. This is not a capacity pass. Profile previously repeated the ledger history scan even while only the staff tab was visible. The history read now runs on demand off the UI thread, with cancellation on leaving the tab or profile. No financial calculations changed. Recheck history, account, tab switching and cancelled reads after upgrades.