# FuelBase desktop measurements · 28 December 2026

**HOLD** for the 100 ms target. Synthetic local desktop data only. No customer ledger, deployment, remote subscription, payment, QR or bot was used.

Windows · Intel Core i7-7500U · 16 GB RAM · .NET 8 Release · headless Avalonia with Skia, 1440 × 900. One independent five-year fixture per run, 600 debtors, 64,400 debt rows, plus the specified count of retail sales distributed through the five-year ledger. Other tables do not each contain a million rows. The sample is not a concurrency test or a 10 GB endurance run.

## Results in milliseconds

|Sales|Main and subpages|Window before → after|History home before → after|Sales snapshot before → after|Pages >100 ms after|Peak working set after (MiB)|
|---:|---:|---:|---:|---:|---:|---:|
|100000|37|8823 → 10032|1882 → 820|4068 → 4123|29|1116|
|200000|37|7959 → 6760|2306 → 1048|4279 → 5628|27|980|
|1000000|37|9608 → 6936|13762 → 2533|NOT TESTED|29|2120|

Single observations include cold compilation and scheduling noise. The first runs overlapped other test activity. Use the isolated card timing below to interpret the change. Main section timing measures navigation through first layout. The revised probe explicitly selects the large debtor by name, which adds one scroll sample page to the second series. The history home is distinct from opening the full retail feed.

## Repeated history service reads

Median of four warm calls per database following one discarded call. Identical original database per pair. Allocations are cumulative managed allocations during one call, not peak process memory. Each version reads all 13 cards.

|Sales|Before ms|After ms|Allocated before (MB)|After (MB)|
|---:|---:|---:|---:|---:|
|100000|604.04|657.01|95.4|28.6|
|200000|807.69|388.73|140.6|31.8|
|1000000|2936.79|1066.31|502.2|57.4|

**FAIL** at 100 ms for all three. The smallest tier had higher median latency despite fewer allocations. The scan is linear. It still visits every active row. The implementation preserves the same EF visibility filters, decimal reader, whitespace rules and latest-date selection.

## Record checks and interaction costs

|Sales|Observed before and after each run|Frames after|Scrolling pages with p95 ≥100 ms including capture|Maximum page p95 (ms)|Four text-input events (ms)|
|---:|---|---:|---:|---|---|
|100000|PASS CHECK rows=100000 liters=1242481 gross=77033822 received=20218800|1008|3/42|history/shift 405.59|57, 37, 16, 16|
|200000|PASS CHECK rows=200000 liters=2496755 gross=154798810 received=40259600|1008|1/42|history/waraq 105.89|49, 25, 24, 16|
|1000000|PASS CHECK rows=1000000 liters=12492787 gross=774552794 received=200096400|984|1/41|history/shift 104.77|62, 33, 27, 1|

Only counts, distinct synthetic IDs and integral liters, gross and receipts are checked on the synthetic retail rows. Zero derived balance mismatches in the separate existing parity check. This does not establish recovery after power loss, long-term reliability, simultaneous writes, or zero defects. The original 30-second wait for background repair timed out once. Opt-in runs give this initial maintenance operation 180 seconds and keep individual navigation waits at 30 seconds. In the custom screenshot tour, Shift+3 protected a focused text box as designed. The row count stayed at 29 there and fell to 26 after focus left the editor. No keyboard policy was changed.

**NOT TESTED** at one million rows for the station snapshot and the full retail history feed. Both paths materialize the entire retail ledger. They need a bounded design that preserves full exports and filtering. Other 12 historical detail pages were exercised. No scroll measurement is assigned to a screen without a scrollable outer PageScroll. The scroll test uses offset changes, 12 down and 12 up, and separates layout from CPU frame capture. This does not measure physical input latency or GPU frame presentation.

## Per-page scroll after changes

Cells show layout p95 / layout plus capture p95, in milliseconds. A dash denotes no measured displacement for that screen.

|Page|100k|200k|1M|
|---|---:|---:|---:|
|account/vip|24.34 / 28.63|20.84 / 28.26|25.12 / 27.62|
|amanat|78.82 / 81.37|72.65 / 76.61|32.46 / 51.22|
|attendance|59.2 / 67.48|23.08 / 38.15|39.12 / 41.26|
|dashboard|35.16 / 41.04|35.89 / 40.29|47.47 / 51.16|
|debt|93.47 / 101.69|69.11 / 75.8|75.83 / 83.81|
|debt/membership|37.64 / 58.78|40.36 / 48.06|52.41 / 62.13|
|debt/oldloans|51.31 / 64.84|30.54 / 40.37|45.86 / 57.11|
|debt/person|58.73 / 69.63|60.45 / 72.32|45.01 / 60|
|debtrasid|34.1 / 36.47|20.19 / 28.87|27.99 / 30.36|
|debtrasid/chakana|34.19 / 44.38|43.8 / 46.13|31.98 / 42.66|
|debtrasid/debtsum|37.52 / 47.6|36.68 / 45.6|58.46 / 72.82|
|debtrasid/debtsummoney|78.9 / 126.98|47.08 / 64.44|50.56 / 68.28|
|expenses|31.15 / 42.63|22.28 / 26.16|65.71 / 74.65|
|history/amanat|30.73 / 45.11|33.48 / 46.47|49.33 / 64.37|
|history/attend|50 / 61.39|61.64 / 90.01|46.2 / 61.45|
|history/chakana|27.97 / 39.35|43.99 / 78.06|—|
|history/company|36.22 / 48.52|51.24 / 71.02|57.3 / 69.7|
|history/debt|39.18 / 58.01|57.22 / 66.58|57.58 / 69.55|
|history/expense|44.39 / 59.96|29.89 / 40.53|31.96 / 52.34|
|history/invoice|40.25 / 51.12|57.7 / 68.12|44.95 / 54|
|history/rasid|33.86 / 41.54|32 / 53.21|38.87 / 62.63|
|history/safe|45.44 / 59.93|51.63 / 61.37|52.69 / 61.24|
|history/sarrafi|59.14 / 84.73|53.23 / 74.29|69.06 / 85.9|
|history/shift|333 / 405.59|62.77 / 79.93|93.71 / 104.77|
|history/storage|43.63 / 65.23|31.99 / 45.29|28.61 / 43.35|
|history/waraq|61.63 / 77.83|95.85 / 105.89|59.71 / 69.04|
|invoices|31.72 / 35.43|20.42 / 23.43|27.31 / 29.82|
|invoices/invrate|54.59 / 81.35|58.2 / 72.13|71.85 / 99.47|
|noinv|25 / 39.63|35.9 / 44.96|25.21 / 29.06|
|profit|28.94 / 39.44|24.3 / 33.06|25.16 / 28.68|
|profit/ratehist|48.33 / 81.49|37.98 / 53.01|40.54 / 57.62|
|rasid|72.79 / 78.16|64.08 / 73.6|86.84 / 96.86|
|safe|45.23 / 60.28|43.99 / 60.88|69.7 / 79.59|
|sarrafi|35.53 / 38.61|24.68 / 27.45|46.24 / 49.01|
|settings/apps|24.53 / 29.61|20.41 / 22.7|24.1 / 30.69|
|settings/backups|26.54 / 34.64|22.94 / 29.47|23.79 / 25.87|
|settings/keys|19.42 / 27.94|19.12 / 21.37|23.43 / 29.79|
|settings/sync|26.4 / 30.64|25.17 / 28.25|20.32 / 24.68|
|shifts|27.16 / 31.85|22.72 / 31.35|27.97 / 32.36|
|storage|27.44 / 37.3|48.12 / 61.67|23.83 / 26.79|
|storage/tanker|52.95 / 62.12|30.08 / 42.93|36.38 / 58.51|
|waraq/sheet|30.83 / 46.69|34.68 / 58.5|21.95 / 35.22|

## Reproduction

Use the code from PR #922 and run from the native directory with a dedicated local temporary directory. Run sequentially on an idle PC. Exit 1 is expected on any measurement exceeding the existing 3000 ms slow gate. Keep the logs and require CHECK lines before and after each run and the FINISH line.

    dotnet build PumpYaqobi.UiTests -c Release
    $env:PUMP_YEARS_SETTLED = "1"
    foreach ($n in 100000,200000,1000000) {
        $env:PUMP_SCALE_ROWS = "$n"
        dotnet PumpYaqobi.UiTests/bin/Release/net8.0/PumpYaqobi.UiTests.dll years *> "$env:TEMP/scale-$n.log"
    }

For the paired service measurements use the same isolated databases, an authorized synthetic admin session and HistoryService.CardsAsync. Record Stopwatch elapsed time and GC.GetTotalAllocatedBytes deltas. Run the original and revised code separately. Do not use production databases.
