# First open on the Windows desktop

**FAIL** for the 300 ms release criterion. On the candidate, 5 of 20 primary sections and 53 of 94 total routes were both mounted and below 300 ms. These counts include a separate first visit to Settings. No estimate for larger data sets is implied.

| Route | Prior ms | Candidate ms |
|---|---:|---:|
| Shifts | 62107.56 | 2912.19 |
| Profit | 2528.42 | 2121.26 |
| Monthly statement | Out of memory | 10074.32 |
| Storage, grouped | 16828.00 | 24105.75 |
| Storage, separate process | 17117.17 | 17983.32 |

- [All routes](FirstOpen.csv) show the first visit in milliseconds. The opening task and layout must finish and the route must be mounted. Dispatch alone is insufficient. A failed mount is recorded without a numeric latency. This does not measure monitor scanout, all pending asynchronous totals, or user login.
- [Initial counts](Counts.csv) describe one synthetic SQLite file. The 1,000,000 reports have one day shift each. Expenses also total 1,000,000. Other tables vary. Values repeat and the data do not model 1,000,000 unique customers. The 3 million-row tables each retained 1,000,000 live rows after the paired sweeps. SQLite quick_check returned ok, foreign_key_check returned no rows, and no added report was missing its matching day shift.
- [Process conditions](Conditions.csv) include starting CPU, memory and top-level routes. One visit per candidate per route, with no scrolling. No P95 or causal speedup claim. Windows desktop, i7-7500U, 16 GB, win-x64 self-contained .NET 8 Release ReadyToRun, desktop UI test harness with 800 MiB managed heap ceiling. Other applications and automatic local backup work varied. A partial lab backup grew during the grouped storage run. Both storage measurements missed budget. No evidence of faster storage opening.
- Prior is 59ce26e locally. Candidate includes f20aa84 plus the storage change alongside this report. Both used the same isolated database with new indexes already in place. This excludes index construction and makes the prior run different from a pre-upgrade installation. No concurrent compilation or unit testing during these two sweeps. The test process began on Settings. The solo run from Account replaces this already-open route in the table. The separate tank run is supplementary.
- The profile began with the existing years test fixture and 100,000 synthetic sales. Repeated rows filled Reports and ShiftDataSet to 1,000,000 from 1,744 each, and Expenses from 6,980. Inserts used batches of up to 25,000, cycling the initial rows by ID with distinct sync keys and matching shift IDs. The local harness selected only this marked test file. [Desktop probe instructions](../../../native/PumpYaqobi.UiTests/ROUTE_AUDIT.md) and [single-table pressure driver](../../../native/PumpYaqobi.UiTests/DENSE_ROUTES.md) describe related runs with fresh fixtures. They do not reproduce this combined profile by default.

The shift price calculation still reads all applicable sales on a cold snapshot. Full-period profit and the monthly statement also read historical inputs. Limiting retained memory fixes the observed monthly statement crash but does not make the cold scan constant time. Additional work needs measured, transactionally maintained summaries with reconciliation across edits, deletes, sync, restore and existing station upgrades before this budget can be certified.

## Follow-up after the storage regression

[First visits on the next candidate](Followup.csv) cover all 94 previous paths. The baseline is the candidate column above. The grouped storage visit took 2350.52 ms, compared with 24105.75 ms. A separate storage visit took 5300.98 ms. Both still fail. An instrumented build of the prior code spent approximately 19.9 s selecting 14 distinct dates and 10.4 s scanning the sales rows in one diagnostic run. The new reader seeks each earlier occupied day directly in the fuel/date index within one snapshot. All-time expense reads count identical amounts on a live-row index, with a decimal precision guard and fallback to the original sequential sum. No application-level rounding was added.

58/94 routes and 6/20 main sections passed in this sweep. Eight previously failing routes passed and three previously passing routes missed budget. Shifts and profit still fail. The test PC was shared and disk maintenance overlapped this run. An extra repeat started with 100% CPU utilization and recorded 82598.32 ms for dashboard and 13267.50 ms for shifts. The repeat was not a controlled idle benchmark. Treat the timings as observations under varying contention. No commercial release recommendation follows from this result. 191 targeted tests passed locally.
