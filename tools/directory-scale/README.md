# Debtor directory probe

Run on an isolated test machine with .NET 8. The program accepts only a row count. It creates a fresh database with a random temporary directory and prints the path. No connection to a production service is needed.

    $env:TEMP = $env:TMP = 'D:/CodexWork/Temp'
    dotnet run -c Release --project tools/directory-scale -- 100000

Use 10000, 100000, 1000000, 5000000, 10000000 or 20000000. Reserve at least 20 GB for the last case. The database is retained in the printed directory for inspection. Remove that synthetic directory after the process exits. Do not pass a live database.

Each synthetic person has a primary account and no debt rows. These figures are service measurements, not screen render or financial posting throughput. The generator uses bounded batches. It validates counts, identity mapping and foreign keys before indexing. Timings include the original unindexed substring lookup, index construction, a 192-card window, whole-name and substring results, a missing term and a frequent term. Each search scenario has eleven samples. Run the probe separately from load tests when comparing machines.

The optional search index is local to the ledger. The app builds it on demand when multiple pages are needed. Existing tables and monetary columns are not rewritten. A transaction advances each chunk together with the search postings. Until completion ordinary reads are used. Closing the view cancels further chunks. Committed inserts, renames, phone edits and deletions maintain the index in the same database transaction. The application still filters by ledger, active record and invoice type and checks the original text comparison. An older SQLite runtime lacking FTS5 trigram support must not be used to write an indexed ledger. Make a verified pre-upgrade backup before rollout.

Additional tests in DebtorDirectoryTests cover multiple pages with identical names, opening a non-visible person, backdated shift selection, both types of account, balance parity, index interruption and retries. The existing tools/scale-audit kit separately exercises backup restoration, local replay and a disposable test server.