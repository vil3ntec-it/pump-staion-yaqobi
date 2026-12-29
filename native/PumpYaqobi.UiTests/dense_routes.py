"""Run a single desktop route group against a fresh synthetic SQLite book.

Build PumpYaqobi.UiTests first. No existing database can be passed in.
The caller captures stdout, including seed counts, per-route timings and exit.
"""
import argparse
from contextlib import closing
import os
from pathlib import Path
import re
import shutil
import sqlite3
import subprocess
import tempfile
import time

TABLES = """ParchaReceipts DebtRows DebtQuickReceipts Invoices FuelPurchases
DebtTableArchives CompanyRows AmanatRows Reports WaraqTransactions WaraqPumps
StaffShortages SalaryPayments TankDips TankerUnloads RateHistory RasidEntries
WaraqEntries WaraqShifts Attendance RetailRows SafeEntries Expenses ExchangeRows""".split()
RESERVE = 16 * 1024**3


def populate(db, dst, t, n, empty, proc):
    if t not in TABLES or not 10000 <= n <= 500000000:
        raise ValueError("Unknown table or unsupported test size")
    db.execute("PRAGMA foreign_keys=ON")
    db.execute("PRAGMA cache_size=-128000")
    if db.execute("PRAGMA journal_mode=TRUNCATE").fetchone()[0] != "truncate":
        raise RuntimeError("Fixture in use")
    start = time.monotonic()

    def log(*values):
        print(t, round(time.monotonic() - start, 2), *values, flush=True)

    def columns(table):
        return [r[1] for r in db.execute(f"PRAGMA table_info([{table}])") if r[1] != "Id"]

    cols = columns(t)
    count, anchor, maxid = db.execute(f"SELECT count(*),min(Id),max(Id) FROM [{t}]").fetchone()
    if not count:
        raise RuntimeError(f"Missing seed for {t}")
    per_group = {}
    if t == "Reports":
        shift_max = db.execute("SELECT max(Id) FROM ShiftDataSet").fetchone()[0]
        shift_cols = columns("ShiftDataSet")
        per_group = {"DayShiftId": f"{shift_max}+$start+x", "NightShiftId": "NULL",
                     "ReportNum": f"{maxid}+$start+x"}
    elif t == "ParchaReceipts":
        per_group = {"Account": "'حساب '||printf('%08d',($start+x)/100)",
                     "Posted": "0", "Hawala": "'رسید '||($start+x)"}
        if empty:
            per_group.update({k: "''" for k in ("Account", "Name", "Hawala")})
            per_group.update({k: "'0'" for k in ("Liters", "PricePerLiter", "Rasid")})
    elif t == "Invoices":
        per_group["CustomerName"] = "'مشتری '||printf('%08d',($start+x)/100)"
    elif t == "CompanyRows":
        per_group["CompanyId"] = "(1+(($start+x-1)/700000)%15)"
    elif t == "AmanatRows":
        per_group["AccountId"] = "(1+(($start+x-1)/510000)%20)"
    elif t in ("WaraqTransactions", "WaraqPumps"):
        per_group["ShiftId"] = "(1+(($start+x-1)/3000)%3488)"
    elif t == "DebtRows":
        for c in ("FuelAccountId", "MoneyAccountId"):
            per_group[c] = f"CASE WHEN a.[{c}] IS NOT NULL THEN 1+(($start+x-1)/16000)%640 END"
    elif t in ("RasidEntries", "DebtTableArchives"):
        per_group["AccountId"] = "1+(($start+x-1)/16000)%640"
        if t == "RasidEntries":
            per_group["InvoiceId"] = "NULL"

    values = {"SyncUid": "'q-'||printf('%010d',$start+x)", "LegacyId": "'x-'||printf('%010d',$start+x)",
              "InvoiceNumber": "100000000+($start+x)", "SortIndex": "1000000+($start+x)",
              "RowsJson": "json_array(json_extract(a.RowsJson,'$[0]'))", "RowCount": "1", **per_group}

    def insert(table, keys, overrides):
        names = ",".join(f"[{c}]" for c in keys)
        expr = ",".join(overrides.get(c, f"a.[{c}]") for c in keys)
        return f"""WITH RECURSIVE series(x) AS
            (VALUES(1) UNION ALL SELECT x+1 FROM series WHERE x<$end)
            INSERT INTO [{table}] ({names}) SELECT {expr}
            FROM [{table}] AS a CROSS JOIN series WHERE a.Id=$anchor"""

    sql = insert(t, cols, values)
    if t == "Reports":
        shifts = insert("ShiftDataSet", shift_cols, {"SyncUid": "'sc-'||printf('%010d',$start+x)"})
    log("START", count, maxid, n)
    for chunk in range(0, n, 250000):
        if proc.poll() is not None:
            raise RuntimeError("UI process ended during generation")
        if shutil.disk_usage(dst.parent).free < RESERVE:
            raise RuntimeError("Disk reserve reached")
        with db:
            for offset in range(chunk, min(chunk + 250000, n), 25000):
                amount = min(25000, n - offset)
                if t == "Reports":
                    db.execute(shifts, {"start": offset, "end": amount, "anchor": 1})
                db.execute(sql, {"start": offset, "end": amount, "anchor": anchor})
                if db.execute("SELECT changes()").fetchone()[0] != amount:
                    raise RuntimeError("Short batch")
        if chunk % 1000000 == 0:
            log("INSERT", min(n, chunk + 250000))
    if db.execute("PRAGMA journal_mode=WAL").fetchone()[0] != "wal":
        raise RuntimeError("Could not restore WAL")
    total = db.execute(f"SELECT count(*) FROM [{t}]").fetchone()[0]
    active = db.execute(f"SELECT count(*) FROM [{t}] WHERE Id>? AND DeletedAt IS NULL", (maxid,)).fetchone()[0]
    if total != count + n or active != n:
        raise RuntimeError((total, active))
    if t == "Reports":
        pairs = db.execute("SELECT count(*) FROM ShiftDataSet WHERE Id>? AND DeletedAt IS NULL", (shift_max,)).fetchone()[0]
        if pairs != n:
            raise RuntimeError("Missing shifts")
        log("SHIFT_PAIRS", pairs)
    log("READY", total, dst.stat().st_size, "active_added", active)


def run(options, root):
    import threading
    env = {k: v for k, v in os.environ.items() if not k.startswith(("PUMP_", "FUEL_"))}
    env.update(TEMP=str(root), TMP=str(root), TMPDIR=str(root), PUMP_YEARS="5",
               PUMP_UI_INVENTORY="1", PUMP_VERIFY_CLOUD="0", PUMP_DENSE_FIXTURE="1",
               PUMP_ROUTE_PASSES="2", PUMP_SCALE_ROWS="100000", PUMP_ROUTE_SCROLL="1",
               PUMP_START_DELAY="1", PUMP_ANIM="1", DOTNET_GCHeapHardLimit="32000000",
               PUMP_DENSE_TABLE=options.table, PUMP_ROUTE_AUDIT=options.routes)
    if options.worker_pressure:
        env.update(PUMP_QUERY_AUDIT="1", PUMP_DIP_PRESSURE="1")
    command = [str(options.exe.resolve()), "years"]
    with subprocess.Popen(command, env=env, cwd=root, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace",
                          creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0)) as proc:
        ready = False
        routes = 0
        watchdog = threading.Timer(options.timeout, proc.kill)
        watchdog.start()
        try:
            for line in proc.stdout:
                print(line, end="", flush=True)
                if line.startswith("DENSE-SEED "):
                    name = line.strip().split(" ", 1)[1]
                    if ready or not re.fullmatch(r"pump-years-[a-f0-9]{32}", name):
                        raise RuntimeError("Unexpected handshake")
                    file = root / name / "pump.db"
                    if file.resolve() != file or not file.is_file():
                        raise RuntimeError("Refusing a redirected or absent fixture")
                    with closing(sqlite3.connect(file.as_uri() + "?mode=rw", uri=True)) as db:
                        populate(db, file, options.table, options.rows, options.empty, proc)
                    (file.parent / "settings.json").write_text('{"LastSection":"settings"}', encoding="utf-8")
                    ready = True
                    proc.stdin.write("READY\n")
                    proc.stdin.flush()
                if line.startswith("ROUTE ") or (options.worker_pressure and line.startswith("PRESSURE ")):
                    routes += 1
            result = proc.wait()
            print("PROCESS", result, "observations", routes)
            return result if ready and routes else 2
        finally:
            watchdog.cancel()
            if proc.poll() is None:
                proc.kill()
                proc.wait()


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("exe", type=Path, help="Built PumpYaqobi.UiTests executable")
    p.add_argument("table", choices=TABLES)
    p.add_argument("rows", type=int)
    p.add_argument("routes", help="Comma-separated PUMP_ROUTE_AUDIT paths")
    p.add_argument("--empty", action="store_true", help="Empty ParchaReceipts")
    p.add_argument("--timeout", type=int, default=7200, help="Seconds including generation")
    p.add_argument("--worker-pressure", action="store_true", help="Exercise the dip pager with a saturated thread pool, without UI layout")
    args = p.parse_args()
    if args.worker_pressure and args.table != "TankDips":
        p.error("--worker-pressure requires TankDips")
    if args.empty and args.table != "ParchaReceipts":
        p.error("--empty only supports ParchaReceipts")
    if not args.exe.is_file() or args.exe.stem != "PumpYaqobi.UiTests":
        p.error("Build PumpYaqobi.UiTests first")
    if not 10000 <= args.rows <= 500000000:
        p.error("Choose 10,000 through 500,000,000 rows")
    with tempfile.TemporaryDirectory(prefix="fuel-dense-") as path:
        root = Path(path).resolve()
        need = RESERVE + args.rows * (500 if args.table == "Reports" else 420)
        if shutil.disk_usage(root).free < need:
            p.error(f"NOT TESTED. Need {need} free bytes on the temporary volume")
        return run(args, root)


if __name__ == "__main__":
    raise SystemExit(main())
