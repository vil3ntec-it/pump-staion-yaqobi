# Fuel station desktop performance review

**Decision on 2026-12-24 — FAIL for the requested universal 100 ms ceiling.** Two accounting defects were reproduced and corrected. The large-file sale path passed the 100 ms sample check when warm. Search, cold calls, heavy contention and full scans remain material limitations. Restrict deployment to a monitored pilot until the [release gates](SCALABILITY_REPORT.md) are satisfied.

## Project scope

**Release check — 3.1.314.** The [Windows build](https://github.com/vil3ntec-it/pump-staion-yaqobi/actions/runs/51577699551/job/159411721872) passed 2,753 tests, ran the portable check and uploaded the installer and archives. The workflow also reported a missing UPDATE_SIGNING_KEY and did not generate SHA256SUMS.txt.sig. Treat the absent manifest signature as an open release blocker. See [integrity](DATA_INTEGRITY_REPORT.md). Publishing the files does not certify them for general distribution.

This repository implements the Windows station desktop under native, using Avalonia, view models, application services, EF Core SQLite, local reporting and printing. An offline ledger is selected through PumpDbFactory. SyncOps and SyncStore mediate changes with the separate Shop API. The web viewer, employee and Telegram paths have separate entry points. Tests used isolated ledgers and a separate checkout of the shared account service. No live customer files or production database were used.

The review covered entry points and high-impact paths. It is not a line-by-line certification of every screen, hardware variant or connected deployment. Baseline a96d659 and staged revisions through #912, #913 and #914 were used. Where relevant the changed files were compared to the local test build. Audit results and test code are separate from the runtime changes.

## Before and after

Durations in ms except where shown. P95 is a percentile. A single observation above 100 ms fails the strict maximum even if P95 is low. The script bundles and application measurements cover different layers.

|Measured path|Before|After|Interpretation|
|---|---:|---:|---|
|Source lookup P95 on 1M, SQL|737.325|0.056|Index range replaces scan|
|Blank candidate miss P95 on 1M, SQL|59.385|0.009|No temporary sort|
|Empty sheet posting median, 25k accounts|4,074.070|14.832|No eager customer graph on an empty sheet|
|Same empty posting P95, 8 calls|8,324.689|336.007|FAIL cold tail|
|Peak process memory for 25k lookup and post, bytes|318,484,480|102,612,992|Includes fixture creation|
|Selective EF search P95, 25k|288.394|163.839|FAIL 100 ms|
|Selective EF search median, 300k|523.408|95.800|Before and after the search index on the modified build|
|Selective EF search P95, 300k|1,273.031|349.161|FAIL 100 ms and 200 ms|
|Purchase P95, 1,000 purchases|20.240|19.990|Similar. Mean increased from 14.509 to 17.214|
|Sale P95 at 50 offered/s, short run|23.941|20.960|No errors in either run|
|Sale P95 at 100 offered/s, short run|4,301.171|1,965.390|FAIL. Waits remain|
|Sale P95 at 500 offered/s, burst|2,806.167|427.523|FAIL. Completed 169.77/s after|
|Local queue replay for 300k, seconds|1,732.197|606.331|No missing or duplicate receiver IDs|
|Backup then restore, 10k rows, one run|254 and 2,289|424 and 341|PASS for restored balances, no performance guarantee|

The sales and backup numbers varied with competing jobs. The short modified run preceded the final debtor index, which does not index sale rows. The longer runs used the final build. The 300k before-search comparison used the intermediate build to avoid instantiating the old 300k-person graph. The SQL index tests share one database and are not randomized trials. The comparison cannot attribute every timing difference solely to the changes.

## What the operator will notice

- **Sale and history page.** PASS for 100 warm direct writes at 1 GB and 100 at 10 GB. At 10 GB, P95 4.905, maximum 26.852. A first-page EF query reached P95 1.232. FAIL for the cold maximum of 1,778.388 on the fresh database. A 50-row EF read omits complete history preparation, filtering and rendering.
- **Operator traffic.** At 100/s, the longer local run after bulk generation had write P95 13.031. During heavy concurrent generation, the same schedule reached 365.626. This points to contention sensitivity. Device service time and checkpoint attribution were not separately traced. Backpressure does not increase disk throughput.
- **Typing.** Desktop waraqtype under heavy load retained the string and persisted 777 × 62 = 48,174 but observed a 173 ms pause with 27 ms GC in that slice. FAIL at both the built-in 120 ms limit and 100 ms. Two follow-ups without the bulk generator peaked at 36 and 38 ms, PASS for these samples. Before the final changes, runs also ranged from 66 to 310 ms.
- **Account browser.** Partial name or phone matching remains linear. The focused read of an account with 51 rows is fast. Unbounded customer cards or loading all entries for one debtor remain unqualified.
- **History and report generation.** Two card scans now use bounded memory and the history data request is off the UI thread. Materializing whole detail feeds and rebuilding all row view models can still block the UI. A yearly SQL proxy exceeded five seconds. The actual report includes additional relationships, shifts, prior tank balances, dip adjustments and financial rules.
- **Startup and navigation.** The [132-label five-year UI comparison](tools/scale-audit/UI_MEASUREMENTS.md) reported a best headless window opening of 4,061 → 4,088 ms, FAIL against 3 seconds even before including the full process startup. Dashboard navigation reached 507 → 435 ms, PASS against 1 second for the sampled navigation, FAIL against 100 ms. History navigation 555 → 504 ms and debtor history 441 → 501 ms both exceed 500 ms. Monthly report subpage 225 → 217 ms. The runner uses minimum times on Linux. Full Windows launch timing is NOT TESTED. Even the best observations exceed 100 ms on 63 of 132 labels. The existing CI regression check passes on relative slowdown criteria.
- **PDF, receipts and printing.** NOT TESTED to a latency limit. The functional PDF, layout, shortcuts, report and UI checks provide regression evidence. No physical printer was used.

## Further evidence

[Database and access plans](DATABASE_AUDIT.md) · [Financial checks](DATA_INTEGRITY_REPORT.md) · [Load measurements](LOAD_TEST_REPORT.md) · [Capacity answers](SCALABILITY_REPORT.md) · [Recovery](BACKUP_RECOVERY_REPORT.md) · [Hardware](HARDWARE_REQUIREMENTS.md) · [Changelog](OPTIMIZATION_CHANGELOG.md) · [Reproduction](tools/scale-audit/README.md)
