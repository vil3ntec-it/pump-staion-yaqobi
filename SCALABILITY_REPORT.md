# What the station can support

**Decision — controlled pilot only. FAIL for an unrestricted commercial rollout with a hard 100 ms ceiling.** A successful finite test cannot establish unlimited scale. No new account, liter or record cap was introduced.

|Question|Status and scope|
|---|---|
|1. Daily transactions|PASS for a synthetic run of 10,660 local RetailRow inserts with 10.125 L each and no write errors. A certified transactions-per-day maximum is NOT TESTED. This was a short run with concurrent page reads, not a full day of mixed shift and reconciliation work.|
|2. Historical years|PASS for storing 3,650 generated days at 10k sales/day in a schema probe. The second complete ledger held 4,158 synthetic days. Ten calendar years of upgrades, reporting and use are NOT TESTED.|
|3. Simultaneous users|PASS for 50 logical tasks on one desktop process and 100 stations in waves of 50 on a local API. 50 payments to one account reconciled. Fifty independent desktop writers editing the same bill or drawing from one tank are NOT TESTED.|
|4. Storage|ESTIMATED retail subset plus the fixed customer fixture, 1.03 GB at year 1, 4.59 GB at year 5, 9.03 GB at year 10. See assumptions below.|
|5. 4 GB computers|NOT TESTED. Avoid certifying. See [hardware](HARDWARE_REQUIREMENTS.md).|
|6. Thirty days offline|PASS separately for equivalent local queue volume and for loopback HTTP replay to PostgreSQL. Both reconciled 300,000 records plus 3,000 retry attempts. NOT TESTED for elapsed 30 days with device restarts and unstable WAN.|
|7. 100k L per day|PASS for the fixed 10k × 10 L SQL fixture, 107,932.5 L in a separate 10,660 sale service run, and one million purchased liters using the purchase service. NOT TESTED for an entire station close at that volume.|
|8. 36.5M sales|PASS for 50M SQL records and for bounded reads and real inserts against a complete 10 GB desktop schema after 41.58M synthetic seed rows. NOT TESTED for full application workflows at this scale.|
|9. Main limits|FAIL for universal latency. Full feeds, month source loading, partial-name scans, multi-writer tails, cold code paths and broad exports still need work.|
|10. Ready to sell without restrictions|FAIL. Validate the release gates below before committing customer financial records at target scale.|

## Capacity estimates

The SQL file held 8,991,039,488 bytes at 36.5M and 12,280,066,048 at 50M. The difference implies about 243.63 bytes per additional retail fixture. The starting file with 300,000 customer accounts and 50,000 debt rows held 140,480,512 bytes. Use decimal GB. The estimate is 140,480,512 + 3,650,000 × years × 243.63 bytes. Real files differ with notes, deleted rows, indexes, languages and secondary accounts.

This is a lower-scope estimate. It excludes subsequent debt growth, 365,000 purchases per year, photos, shift records, printed exports, retained sync data, journals and server replicas. The outbox fixture alone reached 262,400,873 bytes of test directory usage at 300,000 pending operations including the local ledgers. Do not count this as incremental cost per operation. At the 10-year retail estimate, 14 independent full uncompressed snapshots alone could occupy about 126 GB per station. One hundred identical stations would generate 3.65 billion sales over 3,650 days. PostgreSQL storage cannot be inferred by multiplying the desktop file size.

## Release gates

1. Verify the full cashier path through visible confirmation, persisted queue, restart and reconciliation. Exercise both a full and a slow disk under real load.
2. Bound complete history, named postings and reporting reads. Verify month opening, archive, edit, undo, print and receipt totals with backdates across multiple years.
3. Test real conflicting writes from independent devices to one tank, one customer, one shift and one expense. Require explicit handling of stale edits and reconcile final stock to physical readings. The current tests cannot establish serializable business transactions across devices.
4. Run a multi-day soak with logging, backup, disconnection and partial network delivery, followed by a power-loss and restore drill on target machines. Check maximum latency as well as percentiles. Reassess commercial readiness using field results.

The target of no slowdown above 1 or 10 GB is stricter than the original percentile targets. Different cache warmth, compiler initialization, other disk activity and small samples prevent a claim of less than 1% degradation.
