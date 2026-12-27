# Debtor directory probe

Run on an isolated test machine with .NET 8. The program accepts only a row count. It creates a fresh database with a random temporary directory and prints the path. No connection to a production service is needed.

    $env:TEMP = $env:TMP = 'D:/CodexWork/Temp'
    dotnet run -c Release --project tools/directory-scale -- 100000

Use 10000, 100000, 1000000, 5000000, 10000000 or 20000000. Reserve at least 20 GB for the last case. The database is retained in the printed directory for inspection. Remove that synthetic directory after the process exits. Do not pass a live database.

Each synthetic person has a primary account and no debt rows. These figures are service measurements, not screen render or financial posting throughput. The generator uses bounded batches. It validates counts, identity mapping and foreign keys before indexing. Timings include the original unindexed substring lookup, index construction, a 192-card window, whole-name and substring results, a missing term and a frequent term. Each search scenario has eleven samples. Run the probe separately from load tests when comparing machines.

The optional search index is local to the ledger. The app builds it on demand when multiple pages are needed. Existing tables and monetary columns are not rewritten. A transaction advances each chunk together with the search postings. Until completion ordinary reads are used. Closing the view cancels further chunks. Committed inserts, renames, phone edits and deletions maintain the index in the same database transaction. The application still filters by ledger, active record and invoice type and checks the original text comparison. An older SQLite runtime lacking FTS5 trigram support must not be used to write an indexed ledger. Make a verified pre-upgrade backup before rollout.

Additional tests in DebtorDirectoryTests cover multiple pages with identical names, opening a non-visible person, backdated shift selection, both types of account, balance parity, index interruption and retries. The existing tools/scale-audit kit separately exercises backup restoration, local replay and a disposable test server.
## Measurements on 28 December 2026

Windows 10 Pro, Core i7-7500U, 16 GB RAM, local synthetic SQLite file. The machine also ran other work. Samples are observations and do not establish production capacity.

* 20,000,000 people and 20,000,000 matching primary accounts. No transaction rows in this directory test. Foreign key and identity checks passed. File size before and after indexing was 7,515,582,464 and 8,455,319,552 bytes. The initial index build took 821.3 seconds. The original unindexed final-name predicate took 29,186 and 9,806 ms.
* After indexing, a warm 192-person page took 14.67 ms median and 41.91 ms maximum over eleven samples. The first cold page took 554.07 ms. Indexed full-name service search took 57.04 ms median and 293.31 ms maximum.
* A separate headless Avalonia window probe used the same ten synthetic names before and after removing the delay for longer terms. Text-to-layout median went from 204.65 to 91.65 ms, maximum from 231.8 to 133.2 ms. Six final samples met 100 ms. First layout took 1591.9 ms and next page 156.7 ms. Rapid input replacement selected the intended identity. These times exclude physical display and network latency.
* The keyboard regression test failed with a null person instead of ID 198 before the ordinal fix. It now checks both filtered and unfiltered cross-page jumps and out-of-range numbers. The five-year UI probe checks identity at position 300 and the row count of the heavy account. Earlier runs that reported 0 ms for position 300 are invalid for that operation.

**FAIL** for a universal 100 ms ceiling. **NOT TESTED** for 20 million populated financial histories, 4 GB hardware and simultaneous production operators at this scale. Do not extrapolate these directory measurements to those workloads.
