# Dense monthly ledgers and page activation

28 December 2026 · Windows, Core i7-7500U, 16 GB, .NET SDK 8.0.428, Release. Local synthetic data only. See [station sample](STATION.md) for the separate five-year dataset at lower density.

Run from the repository root using a dedicated temporary directory on a test volume. The tool creates a new subdirectory and prints the path. It does not accept an existing ledger. Keep at least 25 GB free for the 10M tier and monitor free space. Close the test before removing only its synthetic directory. The optional window uses Avalonia Headless and Skia at 1366 × 768.

    $env:TEMP = $env:TMP = 'D:/CodexWork/Temp'
    dotnet run -c Release --project tools/month-scale -- 10000000 --window
    dotnet test native/PumpYaqobi.Tests -c Release --filter FullyQualifiedName~DenseLedgerTests
    dotnet run -c Release --project native/PumpYaqobi.UiTests -- warm

## What was measured

Four tables, 10,000,000 active rows **per table on one date**, plus one row each in the adjacent month. This stresses identical sort keys. No production records, remote accounts or online services. Seeding used SQL batches of 10,000. The recorded reruns reused the completed indexed fixture to measure changes without reseeding. The standalone command now combines the same tests. Database size was 7.87 GB before and 9.72 GB after adding eight partial indexes. Existing databases build those indexes on initial open. Allow time and disk space, back up first, and test upgrades on a copy. No financial tables or rows are rewritten by the index change.

|Table|Ordered SQL 257 rows before → after (ms)|Full decimal sample before projection → after (s)|Sum checked|
|---|---:|---:|---:|
|RetailRows|2963.43 → 0.50|95.24 → 57.66|1355000000|
|Expenses|3597.43 → 0.66|54.80 → 39.98|12500000|
|SafeEntries|4264.27 → 0.74|55.97 → 46.15|12500000|
|ExchangeRows|3663.73 → 0.35|104.43 → 18.11|10000000|

Raw SQL readings are single observations of the same limited SELECT. Original plans sorted into a temporary B-tree. The new plans used ActiveMonthDate. The earlier unbounded editor was not attempted at 10M. Full sample timings compare streaming complete entities with streaming just calculator inputs. The tool checks the single decimal expression shown in Program.cs per table. Full product summaries have separate smaller tests.

## Observations

PASS for counts, first and last IDs, same-date cursor round trips, exact sample sums, month listing and adjacent small month. FIRST is a warm first-page service read over 30 observations after one warm-up. Filters are month, year and all. BOUNDARIES includes last, previous and next combined. Peak working set is for the service probe only.

```text
FIRST RetailRows 1404/12 n=30 p50=4.45 p95=7.99 max=62.55 ms
BOUNDARIES RetailRows 1404/12 end/back/next=43.33 ms
FIRST RetailRows 1404/ n=30 p50=10.05 p95=14.45 max=21.84 ms
BOUNDARIES RetailRows 1404/ end/back/next=29.72 ms
FIRST RetailRows  n=30 p50=8.40 p95=9.94 max=14.45 ms
BOUNDARIES RetailRows  end/back/next=24.09 ms
MONTHS RetailRows 18.04 ms
TOTAL RetailRows 1355000000.000 57.66s peakMiB=88
FIRST Expenses 1404/12 n=30 p50=5.35 p95=14.59 max=35.00 ms
BOUNDARIES Expenses 1404/12 end/back/next=75.93 ms
FIRST Expenses 1404/ n=30 p50=13.66 p95=57.80 max=63.82 ms
BOUNDARIES Expenses 1404/ end/back/next=38.40 ms
FIRST Expenses  n=30 p50=10.32 p95=15.55 max=21.42 ms
BOUNDARIES Expenses  end/back/next=20.10 ms
MONTHS Expenses 2.72 ms
TOTAL Expenses 12500000.00 39.98s peakMiB=95
FIRST SafeEntries 1404/12 n=30 p50=2.87 p95=4.18 max=4.36 ms
BOUNDARIES SafeEntries 1404/12 end/back/next=16.30 ms
FIRST SafeEntries 1404/ n=30 p50=8.41 p95=11.87 max=12.45 ms
BOUNDARIES SafeEntries 1404/ end/back/next=21.92 ms
FIRST SafeEntries  n=30 p50=6.16 p95=9.43 max=9.69 ms
BOUNDARIES SafeEntries  end/back/next=15.87 ms
MONTHS SafeEntries 1.98 ms
TOTAL SafeEntries 12500000.00 46.15s peakMiB=95
FIRST ExchangeRows 1404/12 n=30 p50=2.88 p95=4.11 max=4.38 ms
BOUNDARIES ExchangeRows 1404/12 end/back/next=15.96 ms
FIRST ExchangeRows 1404/ n=30 p50=8.12 p95=11.32 max=11.62 ms
BOUNDARIES ExchangeRows 1404/ end/back/next=20.81 ms
FIRST ExchangeRows  n=30 p50=7.71 p95=9.78 max=9.83 ms
BOUNDARIES ExchangeRows  end/back/next=16.36 ms
MONTHS ExchangeRows 1.89 ms
TOTAL ExchangeRows 10000000 18.11s peakMiB=96
```

FAIL against 100 ms for several screen changes. WINDOW includes layout, dispatch and CPU frame capture. 20 measured trips per direction and 24 scroll steps per section. HIDDEN measures settling of a pending summary task after hiding the section 650 ms into the visit. Each section must also reopen and read the other month. This run overlapped other work on the machine. The grid test exercises section views directly, not the complete desktop shell.

```text
WINDOW chakana dense95=247.62 previous95=109.82 moves=24 scroll95=52.63 ms
HIDDEN chakana pending=True settled=40.92 ms
WINDOW expenses dense95=133.88 previous95=95.02 moves=24 scroll95=72.13 ms
HIDDEN expenses pending=True settled=31.34 ms
WINDOW safe dense95=153.93 previous95=104.40 moves=24 scroll95=84.10 ms
HIDDEN safe pending=True settled=31.23 ms
WINDOW sarrafi dense95=488.76 previous95=315.98 moves=24 scroll95=54.86 ms
HIDDEN sarrafi pending=True settled=102.90 ms
```

The shell probe observed zero of 37 pages prepared before sign-in. The first local warm audit exceeded its existing 400 ms limit in six sections (431 to 937 ms). Bringing work forward into login would conflict with on-demand loading. Hidden ledger summaries are canceled. Writes, backups, synchronization and authentication remain independent of view visibility. Visited views retain state.

NOT TESTED at this density for other tables, every month of five years, concurrent operators, physical phones, large exports, low-RAM hardware, real traffic or power failures. ESTIMATED size for these four tables alone at 10M per month per table for 60 months is about 583 GB if growth is linear, before logs and backups. The test volume had about 90 GB free. No system-wide latency or security guarantee.
