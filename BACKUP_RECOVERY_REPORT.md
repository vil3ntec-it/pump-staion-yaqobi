# Backup and recovery

**PASS for the bounded exercises. NOT TESTED for site disaster recovery.**

|Exercise|Evidence|
|---|---|
|Desktop backup and restore|BackupService.WriteSnapshot and Restore against a fresh temporary database. Wrote another sale and a cash adjustment after snapshot, then restored and reopened. 10,000 sales, 101,250 L, net AFN 3,800.50 from 5,000.75 less 1,200.25. The extra sale did not survive the intentional rewind.|
|Baseline vs modified test build|Snapshot 254 → 424 ms. Restore 2,289 → 341 ms. Snapshots 9,101,312 → 9,105,408 bytes. One trial per build, different system load. No causal speed claim.|
|Unreadable input|Inspect rejected a separate 8,192-byte zero file. The service's table and count checks are partial. They do not prove every page is intact.|
|Interrupted process|recovery.cjs used a new SQLite WAL file, synchronous FULL, child exit code 73 after a committed sale and before committing a large update. quick_check returned ok. Reopened with one row, 10,125 ml and 60,750 cents. This models a process exit only.|
|Server restore|The first in-memory suite could not execute pg_dump and lacked sibling fixtures. With the complete fixtures and a fresh loopback PostgreSQL 17.12 cluster, 126 tests passed including the pump-isolation dump, schema recreation and psql restore case. Only synthetic stations were present. Both temporary PostgreSQL servers were confirmed stopped after the initial runs.|
|Local outbox|Reopened via a new factory and delivered 300,000 changes with retries. See [integrity](DATA_INTEGRITY_REPORT.md).|
|Large snapshot and restore|PASS. Reused the completed 10,002,112,512-byte synthetic source with a fresh destination. VACUUM INTO produced a 9,537,789,952-byte snapshot in 282.729 s. Desktop Restore took 45.475 s. The subsequent SQL verification counted 41,580,300 active rows, checked liters and price for both fixture groups, computed 415,803,037.5 liters and AFN 24,948,182,250 gross and confirmed 300 pending operations. The complete drill took 387.414 s with peak working set 102,797,312 bytes. Use large 10 --backup to repeat with a newly seeded source.|

BackupService defines daily snapshots, a retention count of 14, five pre-restore safety copies and ten encrypted copies. Check SnapshotToday, LastSnapshotError and Prune for policy. Automatic scheduling through missed days and low-disk retention were not exercised for weeks. The sync log is not a verified incremental backup. No new automatic pruning or destructive migration was added.

## Recovery procedure

1. Stop writes and synchronization. Preserve the current ledger and its sidecars together before any attempt to recover it. Keep the last known-good installer.
2. Restore a verified snapshot to a separate empty location. Keep backups private and maintain a protected off-device copy with the credentials needed for restoration. Verify database integrity and foreign keys. Compare by date, fuel, station and row ID against the previous close, receipt journal, safe and exchange balances and pending operation counts.
3. Reconcile post-snapshot changes before switching. Preserve pending edits and confirmed cloud changes. Review conflicts explicitly. A restored older file can otherwise remove recent local sales. Run a controlled test push/pull with a synthetic station after upgrades.
4. Demonstrate rollback and confirm the actual recovery time and data gap before making a deployment decision. Avoid raw copies of an active SQLite main file without its WAL.

**NOT TESTED** for physical power loss, defective drives, a torn live ledger, key loss, disk exhaustion, concurrent sales during the large snapshot, an interrupted installer on each Windows version, or recovery of a live production station. No zero-loss guarantee follows from this drill.
