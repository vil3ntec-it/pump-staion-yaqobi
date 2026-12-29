using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;

namespace PumpYaqobi.Services.Data;

public sealed record UnloadSlice(List<TankerUnload> Rows, bool Previous, bool Next);
public sealed record UnloadGroup(string Name, int Count, decimal Short);
public sealed record UnloadSummary(int Count, decimal Manifest, decimal Actual, decimal Short,
    List<UnloadGroup> Drivers, List<UnloadGroup> Companies);

public sealed partial class ToolsDataService
{
    public const int UnloadsPerPage = 128;

    public async Task<UnloadSlice> UnloadPageAsync(LedgerCursor? anchor = null, bool reverse = false,
        CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        // A row-value seek also bounds deep pages with thousands of ties on one day.
        IQueryable<TankerUnload> source = db.TankerUnloads;
        if (anchor is { } key)
            source = reverse
                ? db.TankerUnloads.FromSqlInterpolated($"SELECT * FROM TankerUnloads WHERE (DateKey,Id)>({key.DateKey},{key.Id})")
                : db.TankerUnloads.FromSqlInterpolated($"SELECT * FROM TankerUnloads WHERE (DateKey,Id)<({key.DateKey},{key.Id})");
        var ordered = reverse
            ? source.OrderBy(x => x.DateKey).ThenBy(x => x.Id)
            : source.OrderByDescending(x => x.DateKey).ThenByDescending(x => x.Id);
        var page = await ordered.AsNoTracking().Take(UnloadsPerPage + 1).ToListAsync(ct);
        bool more = page.Count > UnloadsPerPage;
        if (more) page.RemoveAt(UnloadsPerPage);
        if (reverse) page.Reverse();
        return new(page, reverse ? more : anchor.HasValue, reverse ? anchor.HasValue : more);
    }

    // One accumulator per distinct label. Never substitute a page subtotal for
    // the full book and keep ties in first-seen order, as in the old GroupBy.
    public async Task<UnloadSummary> UnloadSummaryAsync(CancellationToken ct)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        var drivers = new Dictionary<string, (int Count, decimal Short)>();
        var companies = new Dictionary<string, (int Count, decimal Short)>();
        int count = 0;
        decimal manifest = 0, actual = 0, missing = 0;
        static void Accumulate(Dictionary<string, (int Count, decimal Short)> groups, string? raw, decimal loss)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            var key = raw.Trim();
            var group = groups.GetValueOrDefault(key);
            groups[key] = (group.Count + 1, group.Short + loss);
        }
        var source = db.TankerUnloads.AsNoTracking()
            .OrderByDescending(x => x.DateKey).ThenByDescending(x => x.Id)
            .Select(x => new { x.Manifest, x.Actual, x.Driver, x.Company });
        var item = new TankerUnload();
        await foreach (var r in source.AsAsyncEnumerable().WithCancellation(ct))
        {
            ct.ThrowIfCancellationRequested();
            count++;
            manifest += r.Manifest;
            actual += r.Actual;
            item.Manifest = r.Manifest;
            item.Actual = r.Actual;
            var loss = Math.Max(0m, -TankDipService.UnloadDifference(item));
            missing += loss;
            Accumulate(drivers, r.Driver, loss);
            Accumulate(companies, r.Company, loss);
        }
        static List<UnloadGroup> Finish(Dictionary<string, (int Count, decimal Short)> groups) =>
            groups.Where(g => g.Value.Short > 0m)
                .Select(g => new UnloadGroup(g.Key, g.Value.Count, g.Value.Short))
                .OrderByDescending(g => g.Short).ToList();
        return new(count, manifest, actual, missing, Finish(drivers), Finish(companies));
    }
}
