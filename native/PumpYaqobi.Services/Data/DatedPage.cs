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
        (int Date, long Id)? anchor, int size, bool descending, bool previous, CancellationToken ct)
        where T : EntityBase
    {
        ct.ThrowIfCancellationRequested();
        db.Database.OpenConnection();
        using var snapshot = ((SqliteConnection)db.Database.GetDbConnection()).BeginTransaction(deferred: true);
        using var enlist = db.Database.UseTransaction(snapshot);
        var q = source.AsNoTracking();
        var rows = new List<T>(size + 1);
        if (anchor is { } key)
        {
            var sameDay = q.Where(r => EF.Property<int>(r, "DateKey") == key.Date);
            var adjacent = descending
                ? sameDay.Where(r => r.Id < key.Id).OrderByDescending(r => r.Id)
                : sameDay.Where(r => r.Id > key.Id).OrderBy(r => r.Id);
            rows.AddRange(adjacent.Take(size + 1));
            q = descending
                ? q.Where(r => EF.Property<int>(r, "DateKey") < key.Date)
                : q.Where(r => EF.Property<int>(r, "DateKey") > key.Date);
        }
        if (rows.Count <= size)
        {
            ct.ThrowIfCancellationRequested();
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
