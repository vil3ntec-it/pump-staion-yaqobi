# Isolated desktop pressure test

Use Python 3.11 with SQLite JSON functions and the .NET 8 SDK. The Python driver launches the local desktop test executable with its own temporary directory and a 100,000-sale synthetic seed. It waits for the test process to release its connections, adds real rows in groups of at most 250,000 per transaction, verifies total and active counts, then releases the UI. It does not accept a database path. Use only a trusted build from this source.

Run from the repository root on Windows with TEMP and TMP on a test volume. Save the output **outside** the temporary fixture. One command tests one dense table, with two visits per selected route. Exit code 1 may mean a mounted route exceeded the time budget. Read the log for incomplete routes, process termination and pending totals. Exit code 2 means that the runner could not confirm a usable run. Check for missing requested paths even with exit code 0.

```powershell
$ui = 'native/PumpYaqobi.UiTests'
dotnet build $ui -c Release
$exe = "$ui/bin/Release/net8.0/PumpYaqobi.UiTests.exe"
python -B "$ui/dense_routes.py" $exe Attendance 10000 attendance | Tee-Object attendance-smoke.log
python -B "$ui/dense_routes.py" $exe ParchaReceipts 100000000 rasid --empty | Tee-Object empty.log
python -B "$ui/dense_routes.py" $exe Expenses 100000000 expenses,history/expense | Tee-Object expenses.log
python -B "$ui/dense_routes.py" $exe TankDips 100000000 storage | Tee-Object dips.log
```

The temporary directory is released after each process, including on a normal timeout. Do not overlap runs when measuring latency. The driver enforces a 16 GiB reserve with disk checks between chunks, a conservative preflight estimate, an 800 MiB managed heap ceiling and an adjustable watchdog in seconds. These limits are test safeguards. Disk use and native memory can exceed the managed heap. Run with --help to list allowed tables. The generator must have at least one template row in the selected table and fails if constraints reject the seed.

The route harness uses real Avalonia controls in headless Skia. It measures from the navigation command through the awaited load, dispatcher and layout. It does not measure a displayed hardware frame. The clock excludes seeding, startup and login. A settled route can contain pending totals. Monthly attendance, dip pages, rate history, tanker pages and ledger probes check return navigation or row identities where applicable. The expense probe types into synthetic fields. Read the PERSIST, ATT, DIP, COMPANY, SCROLL and ROUTE lines as separate observations. The budget is 300 ms per completed navigation. Two visits are insufficient to establish a P95.

The generator repeats template values with independent row IDs and synchronization IDs. A dense table can have many rows on one day and relatively few distinct account owners. Reports add a corresponding synthetic day shift. An empty receipt uses empty text and zero amounts. These cases do not demonstrate hundreds of millions of distinct customers or independent tables. A selected route might not read the entire table. In particular the staff shortage display uses daily sheets and settlements, not the legacy StaffShortages table. A pressure run skips the ordinary whole-book pre-navigation probes and announces this in the output. Run the unmodified default years mode separately for those checks.

The recorded Windows lab runs used separate ReadyToRun builds, an independently seeded template, and a shorter inactivity watchdog. This driver is for repeating the workload on a new checkout. Do not pool observations across machines, build configurations, data shapes or background loads.

## Controlled worker saturation

Run the following in a dedicated test process. It uses four occupied pool workers with a 1,500 ms release timer. It measures six alternating, verified tank measurement page commands without painting. The separate UI navigation mode walks into the generated measurements, checks for overlap and retraces the anchor IDs. Do not interpret worker saturation timings as screen timings.

```powershell
python -B "$ui/dense_routes.py" $exe TankDips 10000 storage --worker-pressure
```
