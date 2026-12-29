using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Persistence;

namespace PumpYaqobi.Services.Data;

internal static class ReportDates
{
    // DISTINCT DateKey / 100 computes a value for every report and builds
    // a temporary tree. Seek past each occupied month using the date index.
    internal static async Task<List<string>> MonthsAsync(PumpDbContext db, FuelType? fuel,
        CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        using var snapshot = connection.BeginTransaction(deferred: true);
        using var enlist = db.Database.UseTransaction(snapshot);
        var reports = db.Reports.AsNoTracking();
        if (fuel is { } selected) reports = reports.Where(r => r.Fuel == selected);
        var months = new List<string>();
        int floor = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var day = await reports.Where(r => r.DateKey > floor).OrderBy(r => r.DateKey)
                .Select(r => r.DateKey).FirstOrDefaultAsync(ct);
            if (day <= 0) break;
            months.Add($"{day / 10000:0000}/{day / 100 % 100:00}");
            if (day / 100 == int.MaxValue / 100) break;
            floor = day / 100 * 100 + 99;
        }
        return months;
    }
}
