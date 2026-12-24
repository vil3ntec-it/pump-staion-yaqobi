# Financial integrity and account separation

## Evidence and corrections

|Path|Status|Evidence|
|---|---|---|
|Older date and multiple diesel pumps|PASS after reproduced failure|A blank diesel card could replace the last saved pump in the same shift on an earlier sheet. Verify day and night, original sheet identity, repeat edit, other date and petrol preservation in ParchaBackdateTests.|
|Ambiguous plain debtor|PASS after reproduced failure|Two ambiguous cases could choose a person by ranking. MatchWaraqName now blocks that automatic reassignment, preserves the earlier posting and asks for clarification. A full unambiguous name still works. Existing slash behavior is retained.|
|Sheet precision|PASS for fixtures|Ten pumps with Persian digits and repeated access to the earlier date produced 78.125 L petrol, 83.125 L diesel and AFN 9,956.09375 before the existing safe rounding rule. Day/night measurements and test liters have regression coverage.|
|Expenses, safe, exchange and companies|PASS for fixtures|Repeated posting, correction of debt and expense, two similarly named companies, separate AFN safe and USD exchange deductions and reopening were checked. See tools/scale-audit/financial and the native posting suites.|
|Purchases|PASS|1,000 purchases of 800 kg at density 0.8, USD 700 per ton, rate 70. Checked 1,000 L and AFN 39,200 individually, then 500,000 L per fuel and AFN 39,200,000 in aggregate.|
|Outstanding balances|PASS for concurrent additions|300,000 separate money accounts each owed 600. Fifty tasks added distinct payments of 10.01 to one account. All 51 rows on that account reloaded, 500.50 received, 99.50 outstanding, 179,999,499.50 total across accounts, 50 pending operations. P95 save 295.704 ms, maximum observed 812.659 ms. This exercises separate receipt rows, not simultaneous replacement of one balance.|
|Sale registration and retry|PASS for measured runs|Generic ledger insertion and chronological reads were concurrent. Counts, distinct names and pending operations matched. Real outbox transfer between local stores compared the identifiers, names, dates, fuel, liters and unit prices.|
|Tank split, pricing, archive, profit, receipt, undo, print and shifts|PASS in selected regression cases|Examples include TankSplit, DrawPrice, StorageBuyEdit, DebtReceipt, PurchaseCompanyParity, RealProfit, ProfitLossParity, ReportSuite, HistoryPdf and WaraqPostingFuzz. These checks do not certify every combination at load.|
|Physical inventory and conflicting edits|NOT TESTED at target scale|Simultaneous sales against the same tank, between-tank transfers, evaporation, discounts, canceled deliveries, same-row replacement, two devices closing one shift, currency rounding over years and a complete annual accounting close remain release risks.|

## Arithmetic and transaction boundaries

Business code uses .NET decimal. SQLite stores decimal values as text. DebtCalculationService.Normalize derives a money amount and remaining balance using the existing two-place midpoint-away-from-zero rule. Some safe summaries intentionally round to whole AFN. The new streaming totals keep decimal arithmetic. No conversion to binary floating-point was added to financial calculations. Whole-liter casts and JavaScript timing statistics in the synthetic SQL harness are unsuitable for production financial reports.

Changes committed through EF use ledger save and operation tracking. The synchronization test used 1,500 batches of 200, reopened the queue, replayed 3,000 entries before acknowledging and compared source to receiver by SyncUid. Final receiver count and unique identities were 300,000, pending zero, 3,037,500 L and gross AFN 182,250,000. There were zero duplicate receiver rows or missing fixture IDs. Test data were inserts. It did not inspect every real outgoing field delta. Real-time convergence of conflicting edits, incremental payload size for every table and full remote financial atomicity are NOT TESTED.

PASS for a pair of concurrent edits to one RetailRow loaded twice. The updates contained only Name and Rasid. Both arrived on the replica, liters remained unchanged, net 507.25 and no echo was queued. An attempt to save the detached record into a second ledger with the same numeric key was rejected. This covers one table and independent fields. It cannot establish a universal merge rule for competing writes to the same field.

A page-level database transaction protects the writes that reach commit. Individual operation failures can be recorded separately. Slips, sheet posting and other ledgers also have distinct service calls. A transaction that spans every business action and a remote server was not established. Recheck after a crash between service calls, an interrupted acknowledgment and a payment correction.

## Test coverage and security

### Release manifest · FAIL

The [3.1.314 build log](https://github.com/vil3ntec-it/pump-staion-yaqobi/actions/runs/51577699551/job/159411721872) explicitly warned that UPDATE_SIGNING_KEY was unavailable and the detached signature for SHA256SUMS.txt was skipped. Upload of the checksums succeeded. The separate internal file integrity step reported 11 files for each architecture. Neither that step nor these observations attest to Windows Authenticode. No signing keys or trust settings were changed during the audit.

Before general rollout, restore the approved private signing key through the release owner's secret management process. Verify it matches the trusted public key and issue a new signed build. Check signature verification and an upgrade from an existing installation on clean x86 and x64 machines. Do not rotate trust or turn off verification to get a passing build. This requirement is independent of the latency and recovery gates.

### Executed checks

- The [full desktop CI run](https://github.com/vil3ntec-it/pump-staion-yaqobi/actions/runs/51570452801) passed 2,753 tests on Linux and the same 2,753 on Windows with zero skipped in each. The separate financial project passed four checks. These results cover #914. They do not establish a universal time bound.

- Earlier selected desktop suite with both accounting corrections passed 681 tests. The subsequent targeted suite passed 355 tests. All five ScaleSafetyTests passed after the last index change. These sets overlap and should not be added. Early search fixture inserts failed on a repeated synthetic LegacyId. Distinct fixture IDs corrected the setup without weakening the uniqueness rule.
- The 355 include AuthService, SecurityHardening, Permission, LicenseGuard, LicenseHardening, SyncConflict, TwoComputersSync, backup seal and restore checks. Authorization remains required. Queued ledger additions recheck write permission before saving.
- The separate service's 126 PostgreSQL checks cover account, public view, role and device behavior, retry, isolation and backup. The independent scale test registered 100 stations and saw zero incorrect account responses or cross-station records for its fixtures. The test helper changes rate limits and uses test authentication. Production limits, secrets, live TLS, hosted backup access, bot delivery and the deployed runtime remain unverified. These are defensive regression results only. There is no claim of a vulnerability-free system.

See [recovery](BACKUP_RECOVERY_REPORT.md), [benchmarks](LOAD_TEST_REPORT.md) and [the remaining release gates](SCALABILITY_REPORT.md).
