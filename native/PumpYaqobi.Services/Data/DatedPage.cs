using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Persistence;

namespace PumpYaqobi.Services.Data;

internal static class DatedPage
{
    // SQLite can bound only DateKey in a (DateKey,Id) tuple comparison
    // against a date index with implicit rowid. Seek the anchor day by ID
    // first, then fill the rest from strictly adjacent dates in one snapshot.
    internal static (List<T> Rows, bool More) Read<T>(PumpDbContext db, IQueryable<T> source,
        (int Date, long Id)? anchor, int size, bool descending, bool previous, CancellationToken ct,
        (int Low, int High)? range = null)
        where T : EntityBase
    {
        ct.ThrowIfCancellationRequested();
        db.Database.OpenConnection();
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        using var snapshot = connection.BeginTransaction(deferred: true);
        using var interrupt = ct.Register(() => SQLitePCL.raw.sqlite3_interrupt(connection.Handle));
        using var enlist = db.Database.UseTransaction(snapshot);
        var q = source.AsNoTracking();
        var rows = new List<T>(size + 1);
        if (anchor is { } key && (range == null || key.Date >= range.Value.Low && key.Date <= range.Value.High))
        {
            var sameDay = q.Where(r => EF.Property<int>(r, "DateKey") == key.Date);
            var adjacent = descending
                ? sameDay.Where(r => r.Id < key.Id).OrderByDescending(r => r.Id)
                : sameDay.Where(r => r.Id > key.Id).OrderBy(r => r.Id);
            rows.AddRange(adjacent.Take(size + 1));
        }
        // SQLite can pick the wider of two competing bounds, then scan
        // every row on the cursor day to reject it. Intersect them first.
        long lo = range?.Low ?? int.MinValue, hi = range?.High ?? int.MaxValue;
        if (anchor is { } cursor)
        {
            if (descending) hi = Math.Min(hi, (long)cursor.Date - 1);
            else lo = Math.Max(lo, (long)cursor.Date + 1);
        }
        if (rows.Count <= size && lo <= hi)
        {
            ct.ThrowIfCancellationRequested();
            if (lo > int.MinValue)
            {
                var floor = (int)lo;
                q = q.Where(r => EF.Property<int>(r, "DateKey") >= floor);
            }
            if (hi < int.MaxValue)
            {
                var ceiling = (int)hi;
                q = q.Where(r => EF.Property<int>(r, "DateKey") <= ceiling);
            }
            var other = descending
                ? q.OrderByDescending(r => EF.Property<int>(r, "DateKey")).ThenByDescending(r => r.Id)
                : q.OrderBy(r => EF.Property<int>(r, "DateKey")).ThenBy(r => r.Id);
            rows.AddRange(other.Take(size + 1 - rows.Count));
        }
        var more = rows.Count > size;
        if (more) rows.RemoveAt(size);
        if (previous) rows.Reverse();
        return (rows, more);
    }
}
