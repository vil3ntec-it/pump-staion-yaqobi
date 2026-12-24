# Optimization changelog · 2026-12-24

Baseline a96d659. All data experiments used new synthetic ledgers.

|Area|Change|Regression or measurement|
|---|---|---|
|Backdated slips, #912|Carry the loaded diesel shift identity. Reopening a date on a fresh form must preserve the existing pump on that sheet.|ParchaBackdateTests, both shifts, repeated edit and decimal readings|
|Debt posting, #913|Do not silently choose between different people on an ambiguous plain name. Retain an earlier posting and ask for clarification. Preserve explicit slash matching.|WaraqPostingDbTests, formerly incorrect same-name and unequal-length cases|
|Generic ledger|Queue inserts per factory with cancellation, a second permission check and a path check.|ScaleSafetyTests and 50-worker operator suite|
|Database|Three additive partial indexes, no table replacement or schema conversion.|Reinstall and plan test, phone and partial-name regression, scale.cjs|
|Sheet posting|Skip eager debtor and account loading only when there are no names and no prior debt postings.|Empty sheet benchmarks and posting regression suite|
|Synchronization|Enlist page commands and debt normalization in one SQLite transaction. Preserve per-operation results.|Mixed incoming page, replay and 300k local transfer|
|History|Stream debt and retail card summaries. Read history in the background and reject stale request or ledger results.|Card/feed parity, history and PDF suites|
|Tank costing|Stream shift quantities and adjustments using decimal. Group fills once by purchase.|TankSplit, StorageBuyEdit, DrawPrice and one million purchased liters|
|Test tooling|Synthetic data, queue replay, ledger and account stress, crash fixture, backup restore, financial checks and local API launcher.|[Instructions](tools/scale-audit/README.md)|

No visual redesign, shortcuts, licenses, account roles, synchronization endpoint changes or new production infrastructure. The name clarification applies only to a reproduced wrong-account case. Neither a data cap nor automatic history deletion was introduced. See [remaining limits](SCALABILITY_REPORT.md) before rollout.
