# FuelBase desktop route checks

Run in a disposable Windows session with the .NET 8 SDK. The years runner seeds a fresh SQLite database in TEMP. Keep it away from installed station profiles. Use a new temporary directory per process. There is no production connection parameter.

```powershell
$env:TEMP = $env:TMP = (New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))).FullName
$env:PUMP_SCALE_ROWS='100000'
$env:PUMP_ROUTE_AUDIT='*'
$env:PUMP_ROUTE_PASSES='1'
$env:PUMP_UI_INVENTORY='1'
$env:PUMP_ROUTE_SCROLL='1'
dotnet run -c Release --project native/PumpYaqobi.UiTests -- years
$env:PUMP_QUERY_AUDIT='1'
dotnet run --no-build -c Release --project native/PumpYaqobi.UiTests -- years
```

To reproduce worker contention, start another disposable process with PUMP_QUERY_AUDIT=1 and PUMP_RECEIPT_PRESSURE=1, then run the same years command. Only this opt-in check temporarily occupies four pool workers for 1.5 seconds. It alternates between the first and last receipt pages six times after warm-up, verifies the actual row IDs and fails above 300 ms. It measures the view model up to row replacement. Painting, first open, outstanding receipt totals and the 100M-row fixture need separate measurements.

Remove PUMP_RECEIPT_PRESSURE before measuring other queries. Remove PUMP_QUERY_AUDIT before measuring UI again. It takes precedence. A comma-separated route filter such as `debt/person/archive,invoices,history/chakana,rasid` also opens the required parents. An asterisk selects every registered section, its direct children, the history kinds and the extra paths in YearsAudit.Routes. The fixture puts every fourth invoice up to ID 1744 in pending status for these checks.

- ROUTE gives cumulative milliseconds through dispatch, completed navigation, and settled Avalonia headless layout, plus mounted state, row count when instrumented (-1 otherwise) and working set. A visit above 300 ms or a failed mount makes the run fail. These timings omit setup, background totals, the physical display and network.
- SCROLL samples the page scroll surface separately. STATIC and absent scroll samples do not prove scrolling performance. INVENTORY counts visible controls and does not exercise every control.
- QUERY runs first-page service reads five times, including cold access and older periods for paged histories. Failures, empty results or samples over 300 ms produce a nonzero exit. These are separate from UI timings.
- PUMP_SCALE_ROWS sets the retail volume only. The normal fixture has 600 customers. Do not generalize timings to other volumes or treat one sample as P95. Keep raw logs and take independent counts of any custom fixture. Verify the process exit code and end marker. Missing measurements remain untested.

The new invoice status/number index is installed by the existing transactional index patch with CREATE INDEX IF NOT EXISTS. It does not rewrite invoice values. Allow time and disk headroom for first startup after an upgrade. Verify the backup before upgrading a live station.

## Ledger paging regression

Run the same UI test executable with the argument `ledgerperf` in an isolated temporary directory. It seeds four months per ledger with 3000, 200, 80 and 50 rows. Each first-page measurement starts before changing the month. The navigation check compares every page with the ordered IDs from the synthetic database, including ties and the partial final page. The median of three repeated month changes and every next-page move are checked against 300 ms. The separate COLD lines report the initial section load, including any budget breach. The exit code alone cannot certify cold starts, aggregate completion or production-scale workloads.
