using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using PumpYaqobi.Domain.Entities;

namespace PumpYaqobi.Persistence;

public sealed partial class PumpDbContext
{
    private readonly List<EntityBase> _savedRows = new();
    private readonly Dictionary<EntityBase, EntityBase> _editOwners = new();
    private string? _editLedger;
    private string EditLedger => _editLedger ??= Database.GetDbConnection().DataSource;

    // Only models passed back from detached editors need a read-time comparison.
    private static bool Editable(EntityBase row) => row is ILedgerRow or Debtor or DebtAccount
        or DebtRow or DebtTableArchive or AmanatAccount or AmanatRow or Camera or StaffMember
        or StaffShortage or AttendanceRow or TilCompany or CompanyRow or Invoice or FuelPurchase
        or FuelTank or WaraqPump or WaraqTransaction or ShiftData or ParchaReceipt;

    private sealed class EditReader : IMaterializationInterceptor
    {
        internal static readonly EditReader Instance = new();
        public object InitializedInstance(MaterializationInterceptionData data, object entity)
        {
            if (entity is EntityBase row && Editable(row))
            {
                row.EditLedger = ((PumpDbContext)data.Context).EditLedger;
                row.EditOriginal = row.CopyForEdit();
            }
            return entity;
        }
    }

    protected override void OnConfiguring(DbContextOptionsBuilder options)
        => options.AddInterceptors(EditReader.Instance);

    // Compare against what the editor actually read. Another device may have
    // changed a different column since then. Neither SQL nor the sync log
    // should write that column back from the stale editor.
    public void TrackEdit<T>(T row) where T : EntityBase
    {
        if (row.EditLedger is not null && !string.Equals(row.EditLedger, EditLedger,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidOperationException("این ردیف متعلق به دفتر دیگری است.");

        var source = Entry(row);
        var write = (T)source.CurrentValues.ToObject();
        var entry = Entry(write);
        var original = row.EditOriginal;
        if (original is null)
        {
            // Older callers can supply a reconstructed row without a read snapshot.
            var stored = source.GetDatabaseValues() ?? throw new DbUpdateConcurrencyException();
            original = (EntityBase)stored.ToObject();
            if (row.SyncUid is not null && row.SyncUid != original.SyncUid)
                throw new DbUpdateConcurrencyException();
            write.SyncUid = original.SyncUid;
        }
        entry.State = EntityState.Unchanged;
        foreach (var prop in entry.Properties)
        {
            var meta = prop.Metadata;
            if (meta.IsPrimaryKey() || meta.Name is nameof(EntityBase.CreatedAt)
                or nameof(EntityBase.UpdatedAt) or nameof(EntityBase.SyncUid)) continue;
            var old = meta.PropertyInfo!.GetValue(original);
            if (Equals(prop.CurrentValue, old)) continue;
            prop.OriginalValue = old;
            prop.IsModified = true;
        }
        if (entry.State == EntityState.Modified) _editOwners[write] = row;
    }

    private void AcceptEdits()
    {
        foreach (var saved in _savedRows)
        {
            var owner = _editOwners.GetValueOrDefault(saved) ?? saved;
            owner.EditOriginal = saved.CopyForEdit();
            owner.EditLedger = EditLedger;
            owner.SyncUid = saved.SyncUid;
            owner.UpdatedAt = saved.UpdatedAt;
        }
        _savedRows.Clear();
        _editOwners.Clear();
    }
}
