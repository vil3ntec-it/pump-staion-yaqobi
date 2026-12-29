using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Persistence;

namespace PumpYaqobi.Services.Data;

public sealed partial class DebtorService
{
    private const int MigrationChunk = 512;

    // Called only by the account opener, before the editor owns these objects.
    // Printing, reports, exports and read-only sessions never start a conversion.
    public async Task<Debtor?> LoadForOpenAsync(long id, bool noInvoice, DebtCalculationService calc,
        CancellationToken ct)
    {
        var person = await LoadFullAsync(id, ct);
        static bool Large(DebtAccount a) =>
            a.Id != 0 && !a.ReceiptsMigrated && a.RasidLog.Count > MigrationChunk;
        if (person == null || person.IsNoInvoice != noInvoice || !person.AllAccounts().Any(Large)
            || !_perm.Can(Permission.EditData)) return person;

        // Re-read under SQLite's writer lock. A competing opener may already
        // have finished. Never replay stale rows fetched before this lock.
        person = null;
        await using var db = _dbf.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        _perm.Require(Permission.ViewData);
        person = await ReadPersonAsync(db, id, ct);
        if (person == null || person.IsNoInvoice != noInvoice) return person;
        var changed = false;
        using (PumpDbContext.QuietSaves())
        {
            foreach (var account in person.AllAccounts().Where(Large))
            {
                _perm.Require(Permission.EditData);
                ct.ThrowIfCancellationRequested();
                var made = calc.MigrateReceiptsToRows(account, Shamsi.Today());
                // Use the ordinary edit, sync and soft-delete paths. All
                // SaveChanges calls share one outer transaction and the editor
                // only receives the account after the commit succeeds.
                MarkOnly(db, account);
                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
                foreach (var batch in made.Chunk(MigrationChunk))
                {
                    ct.ThrowIfCancellationRequested();
                    foreach (var row in batch)
                    {
                        row.DateKey = Shamsi.Key(row.DateShamsi);
                        db.DebtRows.Add(row);
                    }
                    await db.SaveChangesAsync(ct);
                    db.ChangeTracker.Clear();
                }
                long? after = null;
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    var q = db.RasidEntries.Where(e => e.AccountId == account.Id);
                    if (after is { } cursor) q = q.Where(e => e.Id > cursor);
                    var old = await q.OrderBy(e => e.Id).Take(MigrationChunk).ToListAsync(ct);
                    if (old.Count == 0) break;
                    after = old[^1].Id;
                    db.RasidEntries.RemoveRange(old);
                    await db.SaveChangesAsync(ct);
                    db.ChangeTracker.Clear();
                }
                changed = true;
            }
            if (!changed) return person;
            _perm.Require(Permission.EditData);
            ct.ThrowIfCancellationRequested();
            await transaction.CommitAsync(ct);
        }
        PumpDbContext.Bump();
        return person;
    }
}
