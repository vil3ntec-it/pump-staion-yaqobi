# Desktop and sync follow-up · 24 December 2026

**Release decision — HOLD.** These are synthetic checks, not a guarantee that every interaction stays below 100 ms. No customer database or production API was exercised. See [original audit](../../PERFORMANCE_AUDIT.md), [commands](README.md) and [machine profile](../../HARDWARE_REQUIREMENTS.md).

## Scope and versions

- [#917](https://github.com/vil3ntec-it/pump-staion-yaqobi/pull/917) requires a matching release signing key and a verified ECDSA signature for the update checksum manifest. The signing test exercised missing, mismatched and valid keys, and a modified manifest. [Main build](https://github.com/vil3ntec-it/pump-staion-yaqobi/actions/runs/51603517022) passed 2,753 tests and stopped before publication because the required signing configuration was absent. Restoring the original matching private key through GitHub Actions secrets and verifying a signed upgrade remain release gates. No private keys were added to the repository. This covers update manifest signing only. Windows Authenticode and retroactive protection of old installations are not established by this test.
- [#918](https://github.com/vil3ntec-it/pump-staion-yaqobi/pull/918) changes desktop reads, display formatting, history filters and live snapshot construction. Same permissions, formulas and ledger schema. Shared query results live only inside one snapshot. UTF-8 size, hash compatibility and trimming are covered by regression tests.
- [#919](https://github.com/vil3ntec-it/pump-staion-yaqobi/pull/919) optimizes local outbox reads, successful acknowledgements, retry counters, conflict candidate selection and incoming insert mapping. Existing SQLite indexes are reused. Only returned operation IDs are acknowledged. Mixed rejection reasons still use the individual record path. The network protocol and account server are unchanged.

## Desktop before and after

[Five-year CI comparison](https://github.com/vil3ntec-it/pump-staion-yaqobi/actions/runs/51604248914), headless Linux, best of three alternating runs per revision in ms. Values below are minima, not percentiles. Baseline 18afa07 and head 021a24e. The workflow regression threshold is less strict than the requested 100 ms. Excluding three repeated summary labels, 63 of 129 metrics exceeded 100 ms before and 60 afterward.

|Operation|Before|After|100 ms|
|---|---:|---:|---|
|Retail history data|151|55|PASS for this minimum|
|Retail history including UI|248|148|FAIL|
|Debt history data|382|348|FAIL|
|Debt history including UI|455|432|FAIL|
|Sheet cell edit|446|397|FAIL|
|Station snapshot|2094|1851|FAIL|
|Cold window|5176|5124|FAIL|
|Dashboard|721|744|FAIL|
|Debt summary|478|601|FAIL|
|Sheet history|740|839|FAIL|

Individual results vary. One Windows headless baseline and intermediate build measured 7441 and 8606 ms for the cold window. The intermediate debt data read was slower as well. The final PR comparison above includes the later debtor label change. Avoid inferring an overall speedup from a faster data query. Full histories, cold startup, layout and aggregate reports remain material costs.

## Local storage and sync

Windows, .NET 8.0.428, Release builds, new SQLite ledgers, simulated offline rows and restart of the store. The 300,000-row baseline used #918 alone. The smaller baseline and drained-queue probe used the service at 18afa07. The optimized sync runs used #919 alone. These are separate branch measurements. Times exclude seeding except where stated. No internet was involved. Wall times can reflect unrelated machine load.

|Queue or read measurement|Before|After|
|---|---:|---:|
|10,000 rows, batch P95|76.413 ms|51.542 ms|
|300,000 rows, batch P95|216.247 ms|46.205 ms|
|300,000 rows, batch P99|266.006 ms|64.610 ms|
|300,000 rows, local transfer|200.440 s|46.355 s|
|Take on drained 300,000-row queue, P95, 30 warm calls|277.640 ms|1.274 ms|
|Pending on the same queue, P95|40.003 ms|1.237 ms|

SQLite EXPLAIN on the synthetic queue showed a scan for NOT Synced. A captured equality parameter now produces an indexed search on IX_SyncOps_Synced_Id. The drained queue measurements used the real store against a backup of the synthetic SQLite fixture. An intermediate change to acknowledgements alone still showed 260.728 ms P95 in the queue read during a busy run. Final 1,500 batches measured 6.264 ms P95 for the local read, 30.986 ms for receiver application and 10.052 ms for source acknowledgement. Percentiles are not additive.

**PASS for this fixture.** With 3,000 deliberate retries, each queue test at 300,000 rows verified 300,000 unique rows, 3,037,500 liters, 182,250,000 gross, zero remaining operations and matching per-row fields. The edit test sent only Rasid and Name and rejected a different ledger. The two-minute mixed test reconciled 960 sales, 120 purchases and 120 receipts. Real 30-day elapsed operation, sudden power loss and every possible conflict were NOT TESTED in this follow-up.

## HTTP service

Fresh loopback PostgreSQL 17.12 clusters, account service 60f7504, 126 tests passed. Separate runs used 100 synthetic stations with one or fifty requests per wave. The timing hook measures fetch until response headers. Each run includes one expected rejection of an unlinked device.

|HTTP request|One at a time P95|50 at once P95|
|---|---:|---:|
|Push|31.664 ms|404.881 ms|
|Pull|37.833 ms|259.657 ms|
|Account summary|16.810 ms|170.387 ms|

A separate HTTP backlog test checked 300,000 unique rows, 3,000 duplicate retries and all returned amounts, names, dates and fuel types. Push took 429.76 s including retries with P95 339.095 ms per 200 rows. Pull took 15.26 s with P95 44.598 ms per 500 rows. This test uses the server API directly. It does not prove a single end-to-end desktop-to-public-server session. The account service serializes pushes per account to preserve cursor ordering. Its v1 PostgreSQL pump path processes operations individually inside a transaction. The shop-specific bulk path does not handle pump records. The exact fraction of latency in each SQL operation was not measured. Production internet, installed client update delivery and WAN latency are NOT TESTED.

## Local sale stress

[Harness](Program.cs) with 50 scheduled writer tasks and a concurrent 50-row history reader, 60 seconds per step except a two-second burst at 500/s. Timings in ms on the sync branch, isolated from the earlier local builds. This is one local ledger. It does not represent 50 independent computers connected to a production server.

|Offered/s|Completed/s|Write P95|Write P99|From scheduled time P95|History query P95|
|---:|---:|---:|---:|---:|---:|
|1|1|38.006|174.601|43.717|4.369|
|10|10|10.413|21.729|22.836|5.716|
|50|50|8.63|14.513|20.543|5.367|
|100|99.99|13.052|205.692|22.351|3.411|
|500|218.22|242.325|248.716|2437.229|1.781|

10,660 confirmed, zero recorded errors. **FAIL** for a hard 100 ms ceiling. At 500/s the burst queued. In another 100/s run overlapping build activity, P95 writes reached 261.904 ms. Reported local throughput is workload-specific and cannot establish an unlimited daily capacity.

## Combined Windows desktop verification

The two PR trees were merged locally for an integration run against 18afa07. The tested Git tree 71bbd09240cdb97486ddc556920b17c57708ef25 matched main at da24695 after merging both PRs. All 88 selected regression tests passed, along with the four signing scenarios. For UI timing, each branch ran three times in alternating order with PUMP_YEARS_SETTLED=1 and the Release build of PumpYaqobi.UiTests under .NET 8.0.428. The last combined run had several long delays. It is included. Every run failed the startup gate. The number of distinct timings with a median above 100 ms was 69 of 129 both before and after. This counts data, layout and interaction timings, not 129 distinct pages.

The debt data-only step regressed in this Windows sequence even though the full debt view median improved. To check this discrepancy, a separate Windows probe used YearsAudit.Seed and the real History.FeedAsync service on freshly seeded databases. Runs were ordered new / old / old / new with one warmup and ten reads for each history. SHA-256 over the serialized results matched in all four runs for both 64,400 debt and 10,434 retail rows. Debt medians were 455.5 and 458.2 ms before, 346.8 and 355.8 ms after. Allocated bytes per call fell from about 80.3 to 65.5 million. Retail medians were 214.4 and 181.8 ms before, 80.1 and 69.7 ms after. These warm reads do not replace UI timings. Full history materialization still limits scale.

<details>
<summary>All paired timings in ms. Status refers to the new median only.</summary>

|Measurement|Before runs|After runs|Before median|After median|100 ms|
|---|---:|---:|---:|---:|---|
|خواندنِ فهرستِ قرض‌داران (بی صفحه)|38 / 45 / 39|37 / 37 / 37|39|37|PASS|
|جمع‌های همهٔ حساب‌ها (بی صفحه)|202 / 220 / 216|194 / 200 / 208|216|200|FAIL|
|عکسِ زندهٔ ایستگاه (StationSnapshot)|2811 / 2841 / 2945|2491 / 2641 / 2625|2841|2625|FAIL|
|سنجهٔ برابری (همهٔ حساب‌ها، فقط خواندن)|1149 / 1102 / 1135|1143 / 1111 / 1128|1135|1128|FAIL|
|قرض‌های کهنه (همهٔ ردیف‌ها)|473 / 385 / 437|386 / 282 / 291|437|291|FAIL|
|باز شدنِ پنجره|8385 / 6695 / 6642|6752 / 6658 / 6454|6695|6658|FAIL|
|ورود و لودینگ|1625 / 1671 / 1718|1628 / 1583 / 2221|1671|1628|FAIL|
|بخشِ dashboard — رفتن (داده + اولین چیدمان)|893 / 1124 / 909|896 / 950 / 3064|909|950|FAIL|
|dashboard: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|بخشِ shifts — رفتن (داده + اولین چیدمان)|612 / 598 / 541|597 / 578 / 1813|598|597|FAIL|
|shifts: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|بخشِ waraq — رفتن (داده + اولین چیدمان)|100 / 103 / 95|108 / 99 / 713|100|108|FAIL|
|waraq: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|waraq: خواندنِ ماهِ 1402/03 (فقط داده)|166 / 164 / 165|143 / 166 / 1510|165|166|FAIL|
|waraq: چیدمانِ همان ماه|0 / 0 / 0|0 / 1 / 25|0|1|PASS|
|waraq: برگشت به ماهِ جاری|74 / 80 / 90|77 / 81 / 437|80|81|PASS|
|بخشِ debt — رفتن (داده + اولین چیدمان)|393 / 406 / 415|412 / 445 / 2204|406|445|FAIL|
|debt: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|زیربخشِ oldloans|698 / 678 / 681|636 / 676 / 3995|681|676|FAIL|
|زیربخشِ membership|504 / 640 / 523|516 / 521 / 3364|523|521|FAIL|
|زیربخشِ priceloss|37 / 35 / 37|35 / 37 / 300|37|37|PASS|
|بخشِ invoices — رفتن (داده + اولین چیدمان)|77 / 78 / 77|78 / 73 / 299|77|78|PASS|
|invoices: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|زیربخشِ invrate|937 / 885 / 831|728 / 717 / 3926|885|728|FAIL|
|بخشِ debtrasid — رفتن (داده + اولین چیدمان)|206 / 215 / 210|282 / 337 / 499|210|337|FAIL|
|debtrasid: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|زیربخشِ chakana|322 / 327 / 333|329 / 355 / 1067|327|355|FAIL|
|زیربخشِ debtsum|764 / 785 / 770|738 / 776 / 1903|770|776|FAIL|
|زیربخشِ debtsummoney|726 / 727 / 755|722 / 756 / 1498|727|756|FAIL|
|debtrasid: خواندنِ ماهِ 1402/03 (فقط داده)|443 / 453 / 505|453 / 429 / 979|453|453|FAIL|
|debtrasid: چیدمانِ همان ماه|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|debtrasid: برگشت به ماهِ جاری|59 / 74 / 57|57 / 69 / 98|59|69|PASS|
|بخشِ sarrafi — رفتن (داده + اولین چیدمان)|211 / 223 / 238|239 / 216 / 1086|223|239|FAIL|
|sarrafi: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|sarrafi: خواندنِ ماهِ 1402/03 (فقط داده)|530 / 592 / 561|621 / 565 / 2133|561|621|FAIL|
|sarrafi: چیدمانِ همان ماه|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|sarrafi: برگشت به ماهِ جاری|111 / 88 / 117|73 / 113 / 114|111|113|FAIL|
|بخشِ expenses — رفتن (داده + اولین چیدمان)|185 / 184 / 171|180 / 166 / 525|184|180|FAIL|
|expenses: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|expenses: خواندنِ ماهِ 1402/03 (فقط داده)|284 / 297 / 360|366 / 302 / 697|297|366|FAIL|
|expenses: چیدمانِ همان ماه|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|expenses: برگشت به ماهِ جاری|74 / 73 / 73|104 / 73 / 95|73|95|PASS|
|بخشِ rasid — رفتن (داده + اولین چیدمان)|988 / 985 / 1056|997 / 1146 / 1938|988|1146|FAIL|
|rasid: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|بخشِ safe — رفتن (داده + اولین چیدمان)|407 / 398 / 414|398 / 414 / 1217|407|414|FAIL|
|safe: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|safe: خواندنِ ماهِ 1402/03 (فقط داده)|326 / 233 / 257|278 / 293 / 396|257|293|FAIL|
|safe: چیدمانِ همان ماه|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|safe: برگشت به ماهِ جاری|96 / 85 / 83|96 / 89 / 89|85|89|PASS|
|بخشِ amanat — رفتن (داده + اولین چیدمان)|376 / 315 / 339|318 / 325 / 354|339|325|FAIL|
|amanat: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|بخشِ noinv — رفتن (داده + اولین چیدمان)|362 / 394 / 378|354 / 371 / 397|378|371|FAIL|
|noinv: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|بخشِ storage — رفتن (داده + اولین چیدمان)|251 / 255 / 277|261 / 257 / 506|255|261|FAIL|
|storage: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|زیربخشِ tanker|547 / 561 / 598|552 / 582 / 891|561|582|FAIL|
|بخشِ cameras — رفتن (داده + اولین چیدمان)|74 / 92 / 79|76 / 61 / 95|79|76|PASS|
|cameras: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|بخشِ attendance — رفتن (داده + اولین چیدمان)|426 / 436 / 461|460 / 469 / 754|436|469|FAIL|
|attendance: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|زیربخشِ staffshort|824 / 1172 / 864|817 / 826 / 941|864|826|FAIL|
|attendance: خواندنِ ماهِ 1402/03 (فقط داده)|193 / 177 / 183|194 / 222 / 193|183|194|FAIL|
|attendance: چیدمانِ همان ماه|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|attendance: برگشت به ماهِ جاری|165 / 169 / 294|168 / 149 / 180|169|168|FAIL|
|بخشِ profit — رفتن (داده + اولین چیدمان)|526 / 536 / 588|537 / 499 / 532|536|532|FAIL|
|profit: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|زیربخشِ monthreport|418 / 393 / 391|394 / 417 / 408|393|408|FAIL|
|زیربخشِ ratehist|287 / 213 / 216|264 / 279 / 288|216|279|FAIL|
|بخشِ settings — رفتن (داده + اولین چیدمان)|87 / 118 / 129|227 / 87 / 138|118|138|FAIL|
|settings: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|زیربخشِ keys|37 / 36 / 4|17 / 34 / 5|36|17|PASS|
|زیربخشِ backups|114 / 101 / 109|73 / 100 / 109|109|100|PASS|
|زیربخشِ trash|25 / 26 / 28|8 / 24 / 35|26|24|PASS|
|زیربخشِ apps|26 / 26 / 25|8 / 25 / 25|26|25|PASS|
|زیربخشِ sync|4 / 31 / 34|5 / 4 / 26|31|5|PASS|
|بخشِ history — رفتن (داده + اولین چیدمان)|1005 / 950 / 984|1014 / 943 / 1050|984|1014|FAIL|
|history: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|history: خواندنِ ماهِ 1402/03 (فقط داده)|68 / 32 / 63|61 / 38 / 66|63|61|PASS|
|history: چیدمانِ همان ماه|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|history: برگشت به ماهِ جاری|87 / 90 / 53|54 / 75 / 75|87|75|PASS|
|بخشِ chat — رفتن (داده + اولین چیدمان)|79 / 69 / 81|82 / 71 / 59|79|71|PASS|
|chat: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|بخشِ account — رفتن (داده + اولین چیدمان)|369 / 386 / 356|358 / 423 / 401|369|401|FAIL|
|account: ته‌نشین شدنِ چیدمان|0 / 0 / 0|0 / 0 / 0|0|0|PASS|
|زیربخشِ vip|41 / 50 / 46|44 / 41 / 41|46|41|PASS|
|بازگشت به صفحهٔ اصلی (بارِ 1)|524 / 553 / 506|593 / 524 / 659|524|593|FAIL|
|بازگشت به صفحهٔ اصلی (بارِ 2)|13 / 9 / 43|9 / 35 / 44|13|35|PASS|
|بازگشت به صفحهٔ اصلی (بارِ 3)|9 / 12 / 9|10 / 9 / 54|9|10|PASS|
|جست‌وجوی نام در فهرستِ کارت‌ها|35 / 35 / 28|37 / 35 / 45|35|37|PASS|
|باز کردنِ حسابی با 500 ردیفِ 5ساله|781 / 765 / 812|773 / 818 / 1022|781|818|FAIL|
|بستنِ حساب|27 / 29 / 26|28 / 16 / 59|27|28|PASS|
|باز کردنِ حسابِ معمولی (شمارهٔ ۳۰۰)|1022 / 789 / 807|747 / 781 / 1543|807|781|FAIL|
|ورق: فهرستِ ورق‌ها|117 / 73 / 83|83 / 78 / 165|83|83|PASS|
|ورق: باز کردنِ ورقِ امروز|443 / 441 / 430|434 / 440 / 495|441|440|FAIL|
|ورق: ویرایشِ یک خانه (ثبت در حساب‌ها)|686 / 750 / 909|632 / 773 / 1575|750|773|FAIL|
|ورق: باز کردنِ ورقِ پنج سال پیش|408 / 420 / 423|407 / 410 / 439|420|410|FAIL|
|امانت: باز کردنِ حسابی با 300 ردیف|1104 / 1060 / 1209|1179 / 1073 / 3476|1104|1179|FAIL|
|تاریخچه (فقط داده): 🏦 گاوصندوق|102 / 100 / 105|95 / 104 / 244|102|104|FAIL|
|تاریخچه: 🏦 گاوصندوق|618 / 921 / 647|600 / 616 / 2554|647|616|FAIL|
|تاریخچه (فقط داده): 🛢️ تیل امانت|189 / 202 / 198|201 / 196 / 735|198|201|FAIL|
|تاریخچه: 🛢️ تیل امانت|341 / 356 / 350|333 / 376 / 1678|350|376|FAIL|
|تاریخچه (فقط داده): 💱 صرافی|35 / 36 / 45|42 / 36 / 97|36|42|PASS|
|تاریخچه: 💱 صرافی|594 / 621 / 850|587 / 572 / 2690|621|587|FAIL|
|تاریخچه (فقط داده): 🛢️ مخزن|4 / 4 / 3|3 / 4 / 144|4|4|PASS|
|تاریخچه: 🛢️ مخزن|405 / 406 / 446|419 / 424 / 1653|406|424|FAIL|
|تاریخچه (فقط داده): 👥 قرض‌داران|442 / 398 / 444|744 / 620 / 1314|442|744|FAIL|
|تاریخچه: 👥 قرض‌داران|693 / 730 / 742|596 / 592 / 2684|730|596|FAIL|
|تاریخچه (فقط داده): 🧾 رسیدهای قرض‌داران|13 / 21 / 17|25 / 23 / 21|17|23|PASS|
|تاریخچه: 🧾 رسیدهای قرض‌داران|118 / 115 / 136|143 / 123 / 502|118|143|FAIL|
|تاریخچه (فقط داده): 🧾 چکنه|493 / 190 / 331|104 / 96 / 369|331|104|FAIL|
|تاریخچه: 🧾 چکنه|297 / 332 / 503|176 / 161 / 876|332|176|FAIL|
|تاریخچه (فقط داده): 🏭 شرکت‌های تیل|80 / 78 / 108|79 / 78 / 386|80|79|PASS|
|تاریخچه: 🏭 شرکت‌های تیل|734 / 757 / 790|762 / 750 / 2827|757|762|FAIL|
|تاریخچه (فقط داده): 💸 مصارف|72 / 80 / 69|67 / 68 / 384|72|68|PASS|
|تاریخچه: 💸 مصارف|434 / 484 / 422|549 / 440 / 2232|434|549|FAIL|
|تاریخچه (فقط داده): 📝 ورق‌ها|409 / 426 / 386|424 / 399 / 1920|409|424|FAIL|
|تاریخچه: 📝 ورق‌ها|1082 / 1088 / 1074|1034 / 1087 / 4269|1082|1087|FAIL|
|تاریخچه (فقط داده): 🧾 فاکتورها|42 / 49 / 45|30 / 20 / 91|45|30|PASS|
|تاریخچه: 🧾 فاکتورها|410 / 510 / 619|445 / 417 / 1450|510|445|FAIL|
|تاریخچه (فقط داده): 📋 پارچه‌ها|58 / 83 / 102|52 / 45 / 166|83|52|PASS|
|تاریخچه: 📋 پارچه‌ها|874 / 1157 / 902|836 / 1022 / 3238|902|1022|FAIL|
|تاریخچه (فقط داده): 🕒 حاضری|111 / 132 / 131|120 / 109 / 361|131|120|FAIL|
|تاریخچه: 🕒 حاضری|838 / 768 / 504|491 / 514 / 1900|768|514|FAIL|
|تم ⇒ طلایی (فقط Apply)|65 / 62 / 74|73 / 87 / 379|65|87|PASS|
|تم ⇒ طلایی (چیدمان)|83 / 87 / 30|30 / 23 / 67|83|30|PASS|
|تم ⇒ آبی (فقط Apply)|57 / 56 / 69|71 / 66 / 135|57|71|PASS|
|تم ⇒ آبی (چیدمان)|18 / 18 / 34|35 / 34 / 49|18|35|PASS|
|تعویضِ تم (آبی ⇄ طلایی)|224 / 224 / 209|210 / 212 / 632|224|212|FAIL|
|تعویضِ تم روی داشبورد (آبی ⇄ طلایی)|770 / 777 / 1370|1036 / 978 / 2071|777|1036|FAIL|

</details>
