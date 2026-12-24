# Database audit · desktop and account service

Reference desktop a96d659, release 3.1.311. The desktop project is named PumpYaqobi. This review treats FuelBase as that product. See [measurements](LOAD_TEST_REPORT.md) and [test code](tools/scale-audit/README.md).

## Where the records live

- Avalonia calls the .NET 8 application layer and EF Core SQLite services. PumpDbFactory holds the selected ledger path and options, creates short-lived contexts and uses connection pooling. WAL is enabled on initialization. The connection string carries a 30-second default timeout and the connection interceptor issues busy_timeout=5000. Neither sets a response deadline of 100 ms.
- PumpDbContext owns mapping and save behavior. Local integer keys identify relationships. SyncUid provides the replicated row identity. OpLog produces SyncOps. The queue must survive until ACK. ParchaReport references day/night shifts. Waraq entries, shifts, pumps and transactions are distinct from RetailRows. SrcKey links generated postings to their source. Main and subsidiary DebtAccounts hold separate money and fuel rows. DateShamsi, DateKey and MonthKey support different display and selection rules. Deletes can be logical.
- The account and sync API is in the separate Shop service. CloudLink.Sync sends and pulls v1 operations. The Node/Express service uses PostgreSQL in the server tests. PGlite in memory also supported a subset of these tests. Telegram and account web interfaces use separate entry points. No server migrations or live probes were performed.
- One writer can make progress per SQLite ledger at a time. An insert semaphore on the factory admits generic ledger additions sequentially, rechecking permission and rejecting a changed ledger before saving. Other processes, debt payments, archive operations and edits are outside this gate. SQLite lock handling still applies. An incoming page uses one transaction including raw commands and debt normalization. Terminal failures before commit can roll back the page. Per-operation failure, skip and defer counters still require caller handling. There is no distributed transaction.

## Plans and changes

|Probe|Observed plan before|Change and result|
|---|---|---|
|Active source prefix, 1M sales|SCAN RetailRows|Partial NOCASE index IX_RetailRows_SrcPrefix. Range search, P95 737.325 → 0.056 ms|
|Available manual slot in month, 1M sales|MonthKey index and temp sort|IX_RetailRows_Blanks on MonthKey,DateKey,Id for unlinked active unnamed rows. P95 59.385 → 0.009 ms on a miss|
|Search for a near-tail customer, 300k|A standalone instr substring probe scanned Debtors. Exact equality used IX_Debtors_Name|Add IX_Debtors_ActiveSearch on IsNoInvoice,Name,Phone for active rows. EF substring median 523.408 → 95.800 ms. Still linear in the active partition|
|50-row chronological page|DateKey and rowid range|Existing index sufficient for this probe. No additional duplicate index|
|Date range grouped by fuel|DateKey range and temporary grouping tree|Year-to-date scan exceeds the target. Raw test only, see reporting limits below|

The source lookup and empty-slot timing statements are in scale.cjs. ScaleSafetyTests also checks the EF source plan. The paired retail indexes took 2476.437 ms to build at 1M, adding 249856 bytes in this sparse fixture. Indexing a populated 10 GB ledger from scratch was NOT TESTED. The debtor index adds write and disk cost. Existing indexes remain in place because the sample cannot establish redundancy across all screens.

## Rollout and recovery

Take and verify a fresh backup first. Allow a maintenance window and free space for the DB, WAL, any temporary sort and rollback copies. PumpDbFactory.EnsureReady applies CREATE INDEX IF NOT EXISTS after column and source-key upgrades and before stamping the schema. No customer table is replaced. A test drops the two retail indexes in a disposable ledger, starts twice and checks the row and indexed plan. A failed startup should be investigated before reopening for writes. On a copy, verify database integrity, foreign keys, counts and totals. The older build can ignore these indexes. Do not restore a stale snapshot over later payments. Test upgrade and rollback on a copy of the oldest supported ledger before broad deployment.

## Unresolved work by query path

1. HistoryService streams two card counts, but still visits all qualifying rows. FeedAsync and the view model retain complete feeds and filtered rows. LedgerService.ListAsync with no month, DebtorService.LoadAllAsync and full customer ledgers can grow without bound. The measured keyset query is a benchmark. It does not replace the screen's all-month export and editable history contract. Implement stable cursor paging for both display and export, with fixture parity for ties and edits.
2. ToolsDataService.MonthSourceAsync reads seven full lists for MonthReportSectionViewModel. Pump monthly PDF also reads dips. Its opening stock depends on prior periods. A bounded source must reconcile prior balances, undated entries, backdated edits, both fuels and reversals before replacing it. No production rollup or partition scheme was introduced.
3. Named postings still expand the directory for fuzzy, slash and ambiguous matches. LoadFullAsync issues separate queries per account for the fuel rows, money rows and receipt log. Restrict queries by account IDs and compare ordering, blank-slot reuse and permission boundaries before replacing them. The new storage lookup removes repeated scans over tank fills, but purchases and fills are still materialized.
4. No production query statistics, pool saturation, deadlock trace, long WAL checkpoint history or multi-year PostgreSQL growth sample was available. No remote pool retuning, cache infrastructure or financial deletion policy is justified by these measurements.
