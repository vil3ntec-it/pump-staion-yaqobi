using System.Text.Json;
using Microsoft.Data.Sqlite;
using PumpYaqobi.Domain.Enums;

namespace PumpYaqobi.Services.Data;

// Disposable, local-only projection. No EF entities, synced records or monetary
// SQL arithmetic. Read source rows and publish replacements in one WAL snapshot.
internal sealed class DailyIndex
{
    internal const string Schema = """
        CREATE TABLE IF NOT EXISTS FbDaily1(
            Kind INTEGER NOT NULL, Day INTEGER NOT NULL, Body TEXT NOT NULL,
            PRIMARY KEY(Kind,Day)) WITHOUT ROWID;
        DELETE FROM FbDaily1 WHERE
          (SELECT count(*) FROM sqlite_master WHERE type='trigger' AND name GLOB 'FbDaily1_*') <> 11;
        -- REPLACE may silently drop the old primary key without firing a
        -- delete trigger. Invalidate the original day before it disappears.
        CREATE TRIGGER IF NOT EXISTS FbDaily1_RB BEFORE INSERT ON Reports BEGIN
          DELETE FROM FbDaily1 WHERE Kind=1 AND Day=(SELECT DateKey FROM Reports WHERE Id=NEW.Id);
        END;
        CREATE TRIGGER IF NOT EXISTS FbDaily1_EB BEFORE INSERT ON Expenses BEGIN
          DELETE FROM FbDaily1 WHERE Kind=2 AND Day=(SELECT DateKey FROM Expenses WHERE Id=NEW.Id);
        END;
        CREATE TRIGGER IF NOT EXISTS FbDaily1_RI AFTER INSERT ON Reports BEGIN
          DELETE FROM FbDaily1 WHERE Kind=1 AND Day=NEW.DateKey;
        END;
        CREATE TRIGGER IF NOT EXISTS FbDaily1_RD AFTER DELETE ON Reports BEGIN
          DELETE FROM FbDaily1 WHERE Kind=1 AND Day=OLD.DateKey;
        END;
        CREATE TRIGGER IF NOT EXISTS FbDaily1_RU AFTER UPDATE ON Reports BEGIN
          DELETE FROM FbDaily1 WHERE Kind=1 AND Day IN (OLD.DateKey,NEW.DateKey);
        END;
        CREATE TRIGGER IF NOT EXISTS FbDaily1_EI AFTER INSERT ON Expenses BEGIN
          DELETE FROM FbDaily1 WHERE Kind=2 AND Day=NEW.DateKey;
        END;
        CREATE TRIGGER IF NOT EXISTS FbDaily1_ED AFTER DELETE ON Expenses BEGIN
          DELETE FROM FbDaily1 WHERE Kind=2 AND Day=OLD.DateKey;
        END;
        CREATE TRIGGER IF NOT EXISTS FbDaily1_EU AFTER UPDATE ON Expenses BEGIN
          DELETE FROM FbDaily1 WHERE Kind=2 AND Day IN (OLD.DateKey,NEW.DateKey);
        END;
        CREATE TRIGGER IF NOT EXISTS FbDaily1_SI AFTER INSERT ON ShiftDataSet BEGIN
          DELETE FROM FbDaily1 WHERE Kind=1 AND Day IN
            (SELECT DateKey FROM Reports WHERE DayShiftId=NEW.Id OR NightShiftId=NEW.Id);
        END;
        CREATE TRIGGER IF NOT EXISTS FbDaily1_SD AFTER DELETE ON ShiftDataSet BEGIN
          DELETE FROM FbDaily1 WHERE Kind=1 AND Day IN
            (SELECT DateKey FROM Reports WHERE DayShiftId=OLD.Id OR NightShiftId=OLD.Id);
        END;
        CREATE TRIGGER IF NOT EXISTS FbDaily1_SU AFTER UPDATE ON ShiftDataSet BEGIN
          DELETE FROM FbDaily1 WHERE Kind=1 AND Day IN
            (SELECT DateKey FROM Reports WHERE DayShiftId IN (OLD.Id,NEW.Id) OR NightShiftId IN (OLD.Id,NEW.Id));
        END;
        """;

    internal sealed class Line
    {
        public string? Date { get; set; }
        public string? Month { get; set; }
        public FuelType Fuel { get; set; }
        public long First { get; set; }
        public decimal Sale { get; set; }
        public decimal Money { get; set; }
        public decimal Profit { get; set; }
        public int Terms { get; set; }
        public List<long>? Visible { get; set; }
    }

    // Seek to the next occupied key. Even a completely soft-deleted day
    // has an empty array, so it never needs scanning on a clean read.
    private const string Keys = """
        WITH RECURSIVE dates(d) AS (
          SELECT min(DateKey) FROM Reports
          UNION ALL
          SELECT (SELECT min(DateKey) FROM Reports WHERE DateKey>dates.d)
            FROM dates WHERE d IS NOT NULL
        )
        SELECT d, Body FROM dates LEFT JOIN FbDaily1 ON Kind=$kind AND Day=d
        WHERE d IS NOT NULL LIMIT 50001
        """;

    private const string Shifts = """
        SELECT r.DateKey,r.Id,r.DateShamsi,r.Fuel,d.Sale,d.Money,d.Profit,n.Sale,n.Money,n.Profit
        FROM Reports r
        LEFT JOIN ShiftDataSet d ON r.DayShiftId=d.Id AND d.DeletedAt IS NULL
        LEFT JOIN ShiftDataSet n ON r.NightShiftId=n.Id AND n.DeletedAt IS NULL
        WHERE r.DeletedAt IS NULL
        """;
    private const string Expenses = """
        SELECT r.DateKey,r.Id,r.DateShamsi,r.MonthKey,r.Amount FROM Expenses r
        WHERE r.DeletedAt IS NULL
        """;

    private readonly List<(int Kind, int Day, string Body)> _pending = new();

    internal List<Line>? Read(SqliteTransaction snapshot, bool sales, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var cmd = snapshot.Connection!.CreateCommand();
        cmd.Transaction = snapshot;
        cmd.CommandText = """
            SELECT count(*) FROM sqlite_master WHERE (type='trigger' AND name GLOB 'FbDaily1_*')
             OR (type='table' AND name='FbDaily1')
            """;
        if ((long)cmd.ExecuteScalar()! != 12) return null;
        int kind = sales ? 1 : 2;
        cmd.CommandText = sales ? Keys : Keys.Replace("Reports", "Expenses");
        cmd.Parameters.AddWithValue("$kind", kind);
        var missing = new Dictionary<int,List<Line>>();
        var result = new List<Line>();
        using (var reader = cmd.ExecuteReader())
        {
            int days = 0;
            while (reader.Read())
            {
                ct.ThrowIfCancellationRequested();
                if (++days > 50000) return null;
                if (reader.IsDBNull(1)) missing.Add(reader.GetInt32(0), new());
                else
                {
                    try
                    {
                        var lines = JsonSerializer.Deserialize<Line[]>(reader.GetString(1));
                        if (lines == null || lines.Any(x => x == null)) return null;
                        result.AddRange(lines);
                    }
                    catch (JsonException) { return null; }
                }
            }
        }
        if (missing.Count != 0)
        {
            cmd.Parameters.Clear();
            bool seek = missing.Count <= 32;
            cmd.CommandText = (sales ? Shifts : Expenses)
                + (seek ? " AND r.DateKey=$day" : "") + " ORDER BY r.Id";
            var day = seek ? cmd.Parameters.Add("$day", SqliteType.Integer) : null;
            foreach (var key in missing.Keys)
            {
                if (day != null) day.Value = key;
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    ct.ThrowIfCancellationRequested();
                    if (!missing.TryGetValue(reader.GetInt32(0), out var bucket)) continue;
                    var date = reader.IsDBNull(2) ? null : reader.GetString(2);
                    var fuel = sales ? (FuelType)reader.GetInt32(3) : default;
                    var month = sales || reader.IsDBNull(3) ? null : reader.GetString(3);
                    Line? line = null;
                    foreach (var item in bucket)
                        if (item.Fuel == fuel && item.Month == month && item.Date == date) { line = item; break; }
                    if (line == null)
                    {
                        if (bucket.Count >= 8) return null;
                        bucket.Add(line = new() { First = reader.GetInt64(1), Date = date, Fuel = fuel, Month = month });
                    }
                    if (sales)
                    {
                        bool visible = false;
                        for (int i = 4; i <= 7; i += 3)
                        {
                            if (reader.IsDBNull(i)) continue;
                            var sale = reader.GetDecimal(i);
                            var money = reader.IsDBNull(i+1) ? 0m : reader.GetDecimal(i+1);
                            var profit = reader.IsDBNull(i+2) ? 0m : reader.GetDecimal(i+2);
                            if (!Exact(sale) || !Exact(money) || !Exact(profit)) return null;
                            line.Sale += sale;
                            line.Money += money;
                            line.Profit += profit;
                            visible |= sale != 0m || money != 0m;
                            if (++line.Terms > 1_000_000_000) return null;
                        }
                        if (visible && (line.Visible ??= new(6)).Count < 6) line.Visible.Add(reader.GetInt64(1));
                    }
                    else
                    {
                        var amount = reader.GetDecimal(4);
                        if (!Exact(amount)) return null;
                        line.Money += amount;
                        if (++line.Terms > 1_000_000_000) return null;
                    }
                }
                if (!seek) break;
            }
            foreach (var pair in missing)
            {
                result.AddRange(pair.Value);
                _pending.Add((kind, pair.Key, JsonSerializer.Serialize(pair.Value)));
            }
        }
        if (result.Sum(x => (long)x.Terms) > 1_000_000_000) return null;
        result.Sort((x,y) => x.First.CompareTo(y.First));
        return result;

        // Bound every possible intermediate sum below decimal's 96-bit mantissa.
        // Unusual imports use the original streaming path unchanged.
        static bool Exact(decimal x) => x is >= -10_000_000_000m and <= 10_000_000_000m && x.Scale <= 9;
    }

    // Only called at the end of a dedicated read transaction. Never retry
    // a stale WAL snapshot against a newer database.
    internal void Publish(SqliteTransaction snapshot, CancellationToken ct)
    {
        if (_pending.Count == 0) return;
        using var cmd = snapshot.Connection!.CreateCommand();
        cmd.Transaction = snapshot;
        cmd.CommandTimeout = 1;
        cmd.CommandText = "INSERT OR REPLACE INTO FbDaily1(Kind,Day,Body) VALUES($kind,$day,$body)";
        var k = cmd.Parameters.Add("$kind", SqliteType.Integer);
        var d = cmd.Parameters.Add("$day", SqliteType.Integer);
        var b = cmd.Parameters.Add("$body", SqliteType.Text);
        try
        {
            foreach (var row in _pending)
            {
                ct.ThrowIfCancellationRequested();
                k.Value = row.Kind;
                d.Value = row.Day;
                b.Value = row.Body;
                cmd.ExecuteNonQuery();
            }
            snapshot.Commit();
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode is 5 or 6 or 8 or 13)
        {
            // A concurrent writer, read-only or full disk can skip caching.
            // The owner disposes and rolls back any uncommitted changes.
        }
    }
}
