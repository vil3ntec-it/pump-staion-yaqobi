# Load test report · 2026-12-24

**Desktop follow-up, December 29.** The [large desktop route audit](tools/scale-audit/desktop-20261229/README.md) failed the 300 ms release target. Its independent fixture sizes and screen timings should be read separately from the service benchmarks below.

[Reproduce](tools/scale-audit/README.md) · [Raw sanitized metrics](tools/scale-audit/results.json) · [Host](HARDWARE_REQUIREMENTS.md)

Milliseconds unless otherwise indicated. P50, P95 and P99 use the nearest rank, so P95 may be the largest observation in a small sample. Samples include the first call. CPU seconds, elapsed seconds, RSS, process peak bytes and total directory bytes are cumulative per .NET process. The separate Node script reports MiB and database pages × page size. The machines were shared with other work. These are engineering measurements, not lab-certified limits.

## Real service against a large local ledger

Complete desktop database created by PumpDbFactory. Seeded 10,000 rows per date in SQL, then used actual LedgerService.AddAsync and outbox generation for 100 sales per threshold with a concurrent workload elsewhere on the PC. Each measurement pairs a sale with a subsequent 50-row EF read. No desktop rendering in these timings.

|Stage|Seed rows|DB bytes|Mean write|P50|P95|P99|Max write|P95 read|Max read|Strict 100 ms for sample|
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
|Cold|0|987136|26.185|6.256|8.968|192.403|1778.388|2.771|133.478|FAIL|
|1 GB|4220000|1001058304|6.748|6.335|9.069|17.307|26.265|3.097|16.487|PASS|
|10 GB|41580000|10002112512|4.475|4.165|4.905|10.462|26.852|1.232|2.279|PASS|

PASS for reconciliation of 300 measured inserts, 300 pending operations, 41,580,000 synthetic rows and distinct sale names. Final test including the count and prefix scan took 583.931 seconds. The last 100 samples were warm. The cold 1,778 ms peak matters. No evidence here establishes constant-time performance for unbounded displays.

## Synthetic SQL subset

One SQLite file. Table definitions exported from the desktop app. 300k customers, 300k account records, 50k unpaid rows plus synthetic RetailRows. This fixture uses placeholder account mode 0 and alternating numeric fuel markers 0/1 for SQL grouping only. Domain-valid money accounts and fuel values are tested separately by the .NET harness. The column values in this SQL test have no accounting authority. Quantities are integral. Do not apply the integer aggregate to real fuel readings.

|Rows|DB bytes|Bulk rows/s for interval|50-row cursor P95|Day P95|Month to date P95|Year to date P95|
|---:|---:|---:|---:|---:|---:|---:|
|10000|142802944|100298.891|0.188|16.163|18.416|11.27|
|100000|164048896|111688.042|0.185|10.415|95.204|102.916|
|1000000|377634816|91384.917|0.213|21.707|73.877|2290.433|
|5000000|1332342784|60868.084|0.265|8.173|157.239|3484.295|
|10000000|2534805504|94715.052|0.195|19.488|360.796|3938.384|
|36500000|8991039488|84835.634|0.162|9.558|413.676|14177.78|
|50000000|12280066048|53329.759|0.157|82.39|220.181|11239.718|

PASS for the final count and foreign-key check in the subset. Generation, benchmark probes and final verification took 895.188 seconds, 485.015 CPU seconds. Grouped SUM and COUNT use the last generated day and its partial Persian month and year. Three samples per group at sizes above 1M, twelve at or below 1M. Cursor sample size is 60. These are SQL probes only. The year scan at 36.5M took up to 14,177.78 ms, a FAIL against both 5 seconds and 100 ms. The grouping query is distinct from the desktop shift-based report. No bulk throughput figure is a safe cashier TPS rating.

## Bounded arrival test

50 logical tasks, one shared desktop factory, a separate first-page reader. The worker timer measures call to completion. Due includes time waiting after the scheduled arrival. TPS uses the greater of offered duration and actual elapsed time. A rate of 500 lasts two seconds. First-page times cover the reader during scheduling, not the final queue drain.

### Baseline · 5 seconds per rate

|Offered/s|Writes|Achieved/s|Mean|P50|P95|P99|Due P95|Read P95|Write errors|
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
|1|5|1.00|104.587|91.956|296.118|296.118|299.161|111.806|0|
|10|50|10.00|10.948|7.117|27.406|111.99|55.118|111.783|0|
|50|250|36.14|49.922|5.952|23.941|1971.49|36.773|7.79|0|
|100|500|81.87|449.452|19.641|4301.171|5206.32|4319.137|11.218|0|
|500|1000|120.37|318.491|5.099|2806.167|6558.764|4362.106|9.08|0|

### Modified ledger · same short schedule

|Offered/s|Writes|Achieved/s|Mean|P50|P95|P99|Due P95|Read P95|Write errors|
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
|1|5|1.00|169.9|13.387|571.522|571.522|793.293|312.268|0|
|10|50|10.00|10.938|9.487|21.915|67.237|55.18|107.602|0|
|50|250|50.00|9.785|8.267|20.96|33.526|43.147|6.609|0|
|100|500|90.21|440.058|286.674|1965.39|1997.336|1975.091|6.754|0|
|500|1000|169.77|281.706|267.916|427.523|452.254|3643.681|6.044|0|

### Modified ledger · 60 seconds per rate with bulk generation sharing the SSD

|Offered/s|Writes|Achieved/s|Mean|P50|P95|P99|Due P95|Read P95|Write errors|
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
|1|60|1.00|29.435|7.312|146.997|652.773|151.471|7.155|0|
|10|600|10.00|81.017|5.912|565.246|1427.882|574.184|4.57|0|
|50|3000|50.00|97.218|5.829|477.84|1763.651|1023.168|5.01|0|
|100|6000|99.99|89.7|7.095|365.626|1800.424|1290.579|4.416|0|
|500|1000|190.64|252.224|222.364|592.893|1013.015|3114.806|3.2|0|

### Modified ledger · 60 seconds per rate after bulk generation

|Offered/s|Writes|Achieved/s|Mean|P50|P95|P99|Due P95|Read P95|Write errors|
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
|1|60|1.00|12.004|7.572|22.814|157.636|30.98|5.994|0|
|10|600|10.00|6.979|6.473|10.437|20.082|22.682|5.58|0|
|50|3000|50.00|5.946|5.237|9.291|16.016|21.138|5.812|0|
|100|6000|100.00|13.992|5.258|13.031|224.127|22.306|3.029|0|
|500|1000|232.74|204.555|212.751|229.977|241.946|2189.565|3.996|0|

PASS for confirmed count, uniqueness and pending outbox in each completed run. The short schedules each wrote 1,805 sales. Each extended schedule wrote 10,660. FAIL for 500 sustained completions per second and a universal 100 ms maximum. The extended run is about four minutes, far too short to claim continuous service or exclude leaks. No forced real-time GC settings or durability reductions were used.

### Mixed service run

PASS for reconciliation over five one-minute rounds. Ten logical writers scheduled eight local retail additions, a fuel purchase and a fuel receipt per second. A reader checked the rolling last 100 sales and transferred pending changes to a second ledger. After 2,400 sales, 300 purchases, 300 receipts and 3,002 replicated changes (including the customer and account), the source and peer each had the expected counts, distinct sale names, 24,300 liters of sales, AFN 11,760,000 of purchases and 37.5 liters received. Both pending counts were zero. A five-minute sample is insufficient to exclude leaks. FAIL for the hard maximum.

|Minute|Write P95|P99|Max|RSS bytes|
|---:|---:|---:|---:|---:|
|1|12.489|32.672|306.872|120578048|
|2|16.074|39.485|121.801|117407744|
|3|46.574|136.612|259.299|118513664|
|4|12.531|21.79|27.849|119697408|
|5|15.358|23.542|55.416|121118720|

## Account, purchase and queue services

|Service and sample|Mean|P50|P95|P99|
|---|---:|---:|---:|---:|
|1,000 purchases|17.214|15.239|19.99|36.344|
|25k accounts, 15 searches|17.407|6.635|163.839|163.839|
|300k accounts, 15 searches|110.668|95.8|349.161|349.161|
|300k accounts, 8 empty posts|64.518|16.377|388.964|388.964|
|50 same-account receipt additions|65.034|7.108|295.704|812.659|
|50 reloads of the target account|3.573|3.216|6.142|7.557|
|1,500 local apply batches before|1154.519|1036.589|1942.038|3060.482|
|1,500 local apply batches after|403.759|358.758|756.025|1010.656|

Local transfer duration from Take through acknowledgment and the final empty batch was 1,732.197 → 606.331 s. The 200-op batch times also include occasional replay. Queue seeding, final join and comparison are separate. No deltas were sent to a real account.

## Separate account service

Isolated loopback HTTP, Node and PostgreSQL 17.12. A separate 100-owner test used waves of 50. All 100 registrations took 6,911 ms, station creation 983 ms, device binding 1,048 ms, single-change pushes 1,221 ms, pulls 919 ms and account reads 611 ms per **entire stage**. No foreign records or wrong account responses were seen. The stage durations divided by 100 are not individual request latencies. Internet latency, packet loss and production server saturation are NOT TESTED.

A second run timed each loopback fetch through response headers, while the large restore and backlog tests were active. The counts include additional isolation assertions. The one non-2xx response was the expected 401 after device removal in pump-scale.test.js. The integrity assertions passed. All five paths FAIL the strict response-time goal in this concurrent test.

|Route|Requests|Non-2xx|Mean|P50|P95|P99|Max|
|---|---:|---:|---:|---:|---:|---:|---:|
|/api/pump|100|0|785.9|703.095|948.31|952.932|953.064|
|/api/pump/device/bind|100|0|606.296|563.169|698.959|703.141|703.357|
|/api/sync/v1/push|101|0|484.297|464.585|674.594|680.348|680.876|
|/api/sync/v1/pull|106|1|354.27|336.315|454.436|455.92|456.184|
|/api/pump/me|100|0|228.918|226.453|274.039|275.714|276.224|

### Simulated 30-day API backlog

PASS for the verified fields, FAIL for the 100 ms push target. A third disposable PostgreSQL cluster started empty. The server test helper created a station and bound a device. A JavaScript generator sent 1,500 batches of 200 RetailRow inserts over loopback HTTP, retrying 15 complete batches. Each retry returned 200 duplicate results and zero new inserts. A second client cursor read back 600 pages of 500. Every expected ID appeared exactly once. The name, date key, fuel, quantity and price matched for all 300,000 rows over 30 generated dates. Total 3,037,500 L and gross 182,250,000. PostgreSQL reported 522,581,683 bytes for this test database including schema and operation log.

|Stage|Total seconds|Mean ms|P50|P95|P99|Max|
|---|---:|---:|---:|---:|---:|---:|
|Push batches|572.986|380.783|363.466|541.227|631.171|2001.686|
|Pull pages|17.075|28.085|26.213|51.538|61.203|73.308|

Stage duration includes retries and client work. Push percentiles exclude replay requests. This test used the HTTP protocol with generated payloads independently from the SQLite outbox drill. An actual desktop-to-remote-server recovery on a failing network remains NOT TESTED.
