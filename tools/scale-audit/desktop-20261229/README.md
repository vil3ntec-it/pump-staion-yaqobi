# FuelBase desktop pressure measurements

**Release gate FAIL.** Several first opens, second opens and account operations exceeded 300 ms. A fast second visit cannot substitute for the initial open. These runs establish neither a sustained transaction rate nor a period of safe operation without backups.

## Measurement boundary

The local lab used Windows 10 Pro, an i7-7500U with two cores and four threads, 16 GB of RAM and an SSD. The desktop audit ran the actual Avalonia controls with headless Skia at 1440 × 900 in a self-contained .NET 8 x64 ReadyToRun test host. The per-process managed heap limit was 800 MiB. A watchdog stopped tests on inactivity or excessive memory use. The synthetic operator started on Settings. A visit measures navigation through awaited loading and layout. It excludes seed generation, login, startup, hardware display, pending balances and background computations. The shared machine had variable load.

Each large file started as a copy of a synthetic database. The generator added rows with distinct primary and sync keys in transactions of at most 250,000 rows, committed them, checked SQLite counts, launched the app and reclaimed only the marked lab folder. Values such as day, amount and owner repeat intentionally. The active counts are checked at generation time. Automatic application writes and explicit edit probes can change the database after that. A row is not a separate table, independent customer or user transaction. See [driver instructions](../../../native/PumpYaqobi.UiTests/DENSE_ROUTES.md).

## Combined route sweep

[Initial row counts](Fixture.csv) include 100,003,488 RasidEntries in a 15,960,690,688-byte file. There were 600 debtors, 640 accounts, 64,400 debt rows and 3,488 ParchaReceipts before opening the file. The large table holds legacy account receipts. The two sweeps used independent copies and eleven process groups per sweep. A linked file name in the source column identifies the local raw log. Both timing columns are milliseconds. The two visits are too few to report a reliable P95.

| Run | Both visits within 300 ms | At least one over, both measured | Incomplete pairs |
|---|---:|---:|---:|
| [Rev37](All37.csv) | 28 | 56 | 8 |
| [Rev41](All41.csv) | 51 | 41 | 0 |

Some Rev37 visits overlapped compilation. Rev41 ran after the large legacy conversion and under lighter CPU load. This is a coverage comparison across different conditions. It cannot isolate the effect of one change. In Rev41 only five of the twenty top-level routes met the budget on both visits. Settings was already active. The camera route had no camera devices. Neither messaging delivery nor physical cameras were exercised by timing their views.

## Targeted checks

| Operation | Before | After | Result and scope |
|---|---:|---:|---|
| Attendance previous page, 200,013,952 rows | 35,308 ms inactivity stop | 83.47 / 137.31 ms | PASS for both returns to ID 1. Whole screen still FAIL |
| 12 earlier purchases deep inside a day, 100,000,249 rows | 65,472.874 ms | 0.272 ms | PASS for the paired SQLite query only. Same 12 IDs, old query first. EF service took 1.062–19.777 ms in eight separate calls |
| In-memory conversion of 16,384 old receipts | 8,076.957 ms | 28.134 ms | PASS for this calculation only. All four totals, order and second conversion checked |
| In-memory conversion of 160,000 old receipts | NOT TESTED | 419.428 ms | FAIL. No persistence or layout in this number |
| First conversion and opening the person | Rev40 stopped after 155 s idle | 222,195.27 ms | FAIL. Rev41 completed under a longer timeout. This does not prove a speedup |
| Reopen account in a new process after conversion | NOT TESTED | 4,085.94 / 4,593.28 ms | FAIL |
| Tank view with dense purchase ledger | Earlier process stopped | 450 s inactivity stop | FAIL. The full tail is still read for exact decimal totals |
| Empty and populated ParchaReceipts, 100,003,488 rows each | Separate fixtures | 907.24 / 1,246.65 ms first opens | FAIL. Repeat visits took 0.63 / 0.48 ms |

The independent post-reopen receipt check compared the original sample and converted account. There were 160,505 expected and actual rows in account 1, including 160,005 converted entries. All four header and row totals matched, with 80,002,800 in the petrol fuel field and zeros in the others. The rollback test injects a failure after the first write batch, checks original rows, migration marker and operation count, retries and reopens. These checks cover the tested account and failure mode only.

The legacy worker uses the same calculation, permissions, EF stamp, soft deletion and sync path. It holds a writer transaction until all batches complete. Large conversions may contend with other writers. The page reader still materializes the selected person's rows. Totals, month reports and first-use control creation remain release blockers. Further changes require separate measurement of storage, layout, cancellation, memory and full financial completion.

## Counts by visit and independent pressure runs

[Counts by route](Rows-92.csv) pairs each time with its matching navigation log and database file length at process start. The initial 49 tables contained 100,268,059 rows in total. Seventeen were empty. The conversion raised DebtRows to 224,425 and produced 321,163 SyncOps in the test file. Each of the 184 timings matches its route, process and visit. In 54 routes the probe also supplied a collection count on each visit. The other 38 routes leave these two fields empty. The collection can be a page or a summary. It does not measure the entire ledger, pixels shown, records read from disk or unique customers.

[Independent file counts](Volumes.csv) covers 33 separately created databases with at least 100 million additional rows across 19 target tables up to and including U41. Multiple tests use the same table shape. The third column counts active records in the target table and the fourth records logical file bytes. Columns five and six count timing observations with and without a measured duration. File names refer to the local evidence package. Do not add counts across experiments to derive a capacity result.

In a further run, the Reports fixture contained 100,001,744 active reports and 100,000,000 newly inserted active day shifts, independently counted after commit. Logical database size was 42,340,233,216 bytes. The first five interface attempts were stopped by the disk guard before navigation. They are NOT TESTED for latency. No 500-million-row pass is claimed.

## December 30 follow-up

[Invoice lookup samples](Invoices.csv) are real InvoiceService.ForAccountAsync calls on a synthetic 1,001,744-invoice SQLite file. Host load varied. Both versions read the same fixture in sequence. Rev43 ran before Rev46. All twelve ordered ID lists matched, including overlapping alias, name and account matches. Timings include EF query compilation on initial calls and exclude database setup (3,329 ms and 3,700 ms including schema checks). This is only one part of opening an account. The temporary file was removed after verification.

The existing schema upgrade transaction creates two partial indexes for live non-null account links and debt aliases. Existing rows remain unchanged. Upgrading a large database must read the invoices to build these indexes once and needs free space. Older versions can ignore the indexes. The schema recovery test drops both indexes on a synthetic legacy file and verifies recreation. Repeated debt report and purchase tail totals can be reused only in a new read transaction on the same live SQLite connection handle with matching data version and total changes. Mutable editor objects are rebuilt.
