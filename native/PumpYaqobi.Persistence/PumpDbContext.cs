using System.Threading;
using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Domain;
using PumpYaqobi.Domain.Entities;

namespace PumpYaqobi.Persistence;

/// <summary>
/// ══ دیتابیسِ برنامه ═══════════════════════════════════════════════════════
/// بندِ ۵: localStorage/IndexedDB نسخهٔ HTML جای خود را به SQLiteِ واقعی می‌دهد.
///
/// قاعده‌هایی که این‌جا اعمال می‌شوند و در همه‌جا یکسان‌اند:
///   • هر رکورد کلید، CreatedAt، UpdatedAt و DeletedAt (حذفِ نرم) دارد.
///   • هیچ رکوردِ مالی واقعاً پاک نمی‌شود — فقط DeletedAt می‌گیرد و از همهٔ
///     Queryها با فیلترِ سراسری بیرون می‌ماند.
///   • ایندکس روی همان چیزهایی که بندِ ۵ خواسته: تاریخ، نام، شمارهٔ حساب،
///     شمارهٔ فاکتور، نوع سوخت، وضعیتِ بدهی و کلیدِ ماه (برای فیلترِ ماهانه).
///   • تاریخِ شمسی هم به‌صورت رشته (همان‌طور که کاربر می‌نویسد) و هم به‌صورت
///     DateKey عددی نگه داشته می‌شود؛ مرتب‌سازی و ایندکس روی عدد است، چون
///     مقایسهٔ رشته‌ای روزهای تک‌رقمی را غلط می‌چیند (باگی که در HTML بود).
/// </summary>
public sealed partial class PumpDbContext : DbContext
{
    public PumpDbContext(DbContextOptions<PumpDbContext> options) : base(options) { }

    public DbSet<Debtor> Debtors => Set<Debtor>();
    public DbSet<DebtAccount> DebtAccounts => Set<DebtAccount>();
    public DbSet<DebtRow> DebtRows => Set<DebtRow>();
    public DbSet<RasidEntry> RasidEntries => Set<RasidEntry>();
    public DbSet<DebtTableArchive> DebtTableArchives => Set<DebtTableArchive>();
    public DbSet<HawalaQuota> HawalaQuotas => Set<HawalaQuota>();
    public DbSet<SafeEntry> SafeEntries => Set<SafeEntry>();
    public DbSet<ExchangeRow> ExchangeRows => Set<ExchangeRow>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<RetailRow> RetailRows => Set<RetailRow>();
    public DbSet<ShiftData> ShiftDataSet => Set<ShiftData>();
    public DbSet<ParchaReport> Reports => Set<ParchaReport>();
    public DbSet<FuelPurchase> FuelPurchases => Set<FuelPurchase>();
    public DbSet<TankDip> TankDips => Set<TankDip>();
    public DbSet<TankerUnload> TankerUnloads => Set<TankerUnload>();
    public DbSet<TilCompany> TilCompanies => Set<TilCompany>();
    public DbSet<CompanyRow> CompanyRows => Set<CompanyRow>();
    public DbSet<CompanyTableArchive> CompanyTableArchives => Set<CompanyTableArchive>();
    public DbSet<AmanatAccount> AmanatAccounts => Set<AmanatAccount>();
    public DbSet<AmanatRow> AmanatRows => Set<AmanatRow>();
    public DbSet<WaraqEntry> WaraqEntries => Set<WaraqEntry>();
    /// <summary>صفِ «رسید پارچه‌ها» — ردیف‌هایی که هنوز واردِ حسابِ کسی نشده‌اند.</summary>
    public DbSet<ParchaReceipt> ParchaReceipts => Set<ParchaReceipt>();
    /// <summary>«رسید قرض‌داران» — پرداختِ نقدیِ مستقیم به حساب.</summary>
    public DbSet<DebtQuickReceipt> DebtQuickReceipts => Set<DebtQuickReceipt>();
    public DbSet<WaraqShift> WaraqShifts => Set<WaraqShift>();
    public DbSet<WaraqPump> WaraqPumps => Set<WaraqPump>();
    public DbSet<WaraqTransaction> WaraqTransactions => Set<WaraqTransaction>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<StaffMember> StaffMembers => Set<StaffMember>();
    public DbSet<AttendanceRow> Attendance => Set<AttendanceRow>();
    public DbSet<SalaryPayment> SalaryPayments => Set<SalaryPayment>();
    public DbSet<StaffShortage> StaffShortages => Set<StaffShortage>();
    public DbSet<StaffShortSettle> StaffShortSettles => Set<StaffShortSettle>();
    public DbSet<VoiceTemplate> VoiceTemplates => Set<VoiceTemplate>();
    public DbSet<Camera> Cameras => Set<Camera>();
    public DbSet<ExtraIncome> ExtraIncomes => Set<ExtraIncome>();
    public DbSet<RateHistoryEntry> RateHistory => Set<RateHistoryEntry>();
    public DbSet<FuelConversion> FuelConversions => Set<FuelConversion>();
    public DbSet<FuelTank> FuelTanks => Set<FuelTank>();
    public DbSet<PumpCalibration> PumpCalibrations => Set<PumpCalibration>();
    public DbSet<TankFill> TankFills => Set<TankFill>();
    public DbSet<TrashItem> Trash => Set<TrashItem>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<AuditEntry> Audit => Set<AuditEntry>();
    /// <summary>یادداشت‌های هر بخش — همتای «صندوق نوت‌ها»ی نسخهٔ وب.</summary>
    public DbSet<SectionNote> SectionNotes => Set<SectionNote>();
    public DbSet<SectionNoteDraft> SectionNoteDrafts => Set<SectionNoteDraft>();

    /// <summary>دفترِ تغییرات — بندِ ۲۰٫۱. شرحش در <see cref="OpLog"/>.</summary>
    public DbSet<SyncOp> SyncOps => Set<SyncOp>();
    public DbSet<SyncConflict> SyncConflicts => Set<SyncConflict>();

    /// <summary>حالِ همگام‌سازی — همیشه یک ردیف.</summary>
    public DbSet<SyncStateRow> SyncState => Set<SyncStateRow>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Debtor>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).IsRequired();
            e.HasIndex(x => x.Name);                 // جست‌وجو بر اساس نام
            e.HasIndex(x => x.LegacyId).IsUnique();  // برای مهاجرت و کیو‌آرهای قدیمی
            e.HasIndex(x => x.IsNoInvoice);
            e.HasOne(x => x.MainAccount).WithOne().HasForeignKey<DebtAccount>(x => x.MainOfDebtorId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.SubAccounts).WithOne().HasForeignKey(x => x.DebtorId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<DebtAccount>(e =>
        {
            e.HasKey(x => x.Id);
            e.Ignore(x => x.IsMain);
            e.HasIndex(x => x.DebtorId);
            e.HasIndex(x => x.LegacySubId);
            e.Property(x => x.Mode).HasConversion<int>();
            // مبالغ: دقتِ ثابت، نه شناور — پول هرگز با double نگه داشته نمی‌شود
            foreach (var p in new[] { nameof(DebtAccount.PercentPetrol), nameof(DebtAccount.PercentDiesel),
                                      nameof(DebtAccount.PercentLegacy), nameof(DebtAccount.RasidFuelPetrol),
                                      nameof(DebtAccount.RasidFuelDiesel), nameof(DebtAccount.RasidMoneyPetrol),
                                      nameof(DebtAccount.RasidMoneyDiesel) })
                e.Property(p).HasColumnType("TEXT");
            e.HasMany(x => x.FuelRows).WithOne().HasForeignKey(x => x.FuelAccountId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.MoneyRows).WithOne().HasForeignKey(x => x.MoneyAccountId).OnDelete(DeleteBehavior.Cascade);
            // دفترِ رسیدهای سربرگ — تنها منبعِ آن چهار عددِ بالا
            e.HasMany(x => x.RasidLog).WithOne().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<RasidEntry>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.AccountId);
            e.HasIndex(x => new { x.AccountId, x.SortIndex });
            e.HasIndex(x => x.InvoiceId);
            e.Property(x => x.Unit).HasConversion<int>();
            e.Property(x => x.Fuel).HasConversion<int>();
            e.Property(x => x.Value).HasColumnType("TEXT");
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        //  ⛽ تیل چکنهٔ حواله — سقفِ هر حواله در حسابِ خودش (شرح بالای ‎HawalaQuota‎)
        b.Entity<HawalaQuota>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.AccountId);
            e.Property(x => x.Liters).HasColumnType("TEXT");
            e.HasOne<DebtAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<ParchaReceipt>(e =>
        {
            e.HasIndex(x => x.DateKey);
            e.HasIndex(x => x.Account);
            // بدونِ این، رسیدِ ثبت‌شده (که فقط حذفِ نرم شده) در صف می‌ماند
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<DebtRow>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.FuelAccountId);
            e.HasIndex(x => x.MoneyAccountId);
            e.HasIndex(x => x.DateKey);                            // فیلتر و مرتب‌سازیِ تاریخ
            e.HasIndex(x => new { x.FuelAccountId, x.SortIndex }); // ترتیبِ ردیف‌های یک حساب
            e.HasIndex(x => x.Fuel);                            // تفکیکِ پطرول/دیزل
            e.HasIndex(x => x.Name);
            e.HasIndex(x => x.InvoiceId);
            e.HasIndex(x => x.SrcKey);      // یافتنِ ردیفِ هم‌منبع هنگامِ ثبتِ دوباره
            e.Property(x => x.Fuel).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        // جدول‌های آرشیوِ حساب — عکسِ گذشته، بی هیچ کلیدِ خارجی به ردیف‌های زنده
        b.Entity<DebtTableArchive>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.AccountId);
            foreach (var p in new[] { nameof(DebtTableArchive.PercentPetrol), nameof(DebtTableArchive.PercentDiesel),
                                      nameof(DebtTableArchive.RasidFuelPetrol), nameof(DebtTableArchive.RasidFuelDiesel),
                                      nameof(DebtTableArchive.RasidMoneyPetrol), nameof(DebtTableArchive.RasidMoneyDiesel) })
                e.Property(p).HasColumnType("TEXT");
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<DebtQuickReceipt>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.DateKey);
            e.HasIndex(x => x.MonthKey);      // منویِ ماه
            e.HasIndex(x => x.LegacyId).IsUnique();
            e.Ignore(x => x.SrcKey);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<SafeEntry>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.DateKey);
            e.HasIndex(x => x.MonthKey);      // صفحه ماه‌به‌ماه فیلتر می‌شود
            e.HasIndex(x => x.Kind);
            e.HasIndex(x => x.SrcKey);        // ردیفِ خودکارِ «فروشِ ورق»
            e.Property(x => x.Kind).HasConversion<int>();
            e.Property(x => x.Currency).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<ExchangeRow>(e =>
        {
            e.HasIndex(x => x.LegacyId);       // پیوند با ردیفِ حسابِ شرکت
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.DateKey);
            e.HasIndex(x => x.MonthKey);
            e.Property(x => x.Currency).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<Expense>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.DateKey);
            e.HasIndex(x => x.MonthKey);
            e.HasIndex(x => x.Title);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<RetailRow>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.DateKey);
            e.HasIndex(x => x.MonthKey);
            e.HasIndex(x => x.Fuel);
            e.Property(x => x.Fuel).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        // ── پارچه‌ها ──────────────────────────────────────────────────────
        b.Entity<ShiftData>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Name);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<ParchaReport>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.DateKey);
            e.HasIndex(x => x.Fuel);
            e.HasIndex(x => new { x.Fuel, x.DateKey });
            e.HasIndex(x => x.LegacyId);
            e.Property(x => x.Fuel).HasConversion<int>();
            e.HasOne(x => x.DayShift).WithMany().HasForeignKey(x => x.DayShiftId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.NightShift).WithMany().HasForeignKey(x => x.NightShiftId).OnDelete(DeleteBehavior.SetNull);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        // ── مخزن ──────────────────────────────────────────────────────────
        b.Entity<FuelPurchase>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.DateKey);
            e.HasIndex(x => x.Fuel);
            e.HasIndex(x => x.Seller);
            e.HasIndex(x => x.LegacyId);
            e.Property(x => x.Fuel).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<TankDip>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.Fuel, x.DateKey });
            e.HasIndex(x => x.MonthKey);
            e.Property(x => x.Fuel).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<TankerUnload>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.Fuel, x.DateKey });
            e.HasIndex(x => x.MonthKey);
            e.Property(x => x.Fuel).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        // ── شرکت‌های تیل ──────────────────────────────────────────────────
        b.Entity<TilCompany>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Name);
            e.HasIndex(x => x.LegacyId);
            e.HasMany(x => x.Rows).WithOne(x => x.Company!).HasForeignKey(x => x.CompanyId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<CompanyTableArchive>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.CompanyId);
            e.Property(x => x.Fuel).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<CompanyRow>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.CompanyId, x.Fuel, x.SortIndex });
            e.HasIndex(x => x.DateKey);
            e.HasIndex(x => x.SourceExchangeId);   // ردیفِ خودکارِ یک سطرِ صرافی
            e.Property(x => x.Fuel).HasConversion<int>();
            e.Property(x => x.PoulCurrency).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null && x.Company!.DeletedAt == null);
        });

        // ── تیل امانت ─────────────────────────────────────────────────────
        b.Entity<AmanatAccount>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Name);
            e.HasIndex(x => x.Fuel);
            e.HasIndex(x => x.LegacyId);
            e.Property(x => x.Fuel).HasConversion<int>();
            e.HasMany(x => x.Rows).WithOne(x => x.Account!).HasForeignKey(x => x.AccountId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<AmanatRow>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.AccountId, x.SortIndex });
            e.HasIndex(x => x.DateKey);
            e.HasIndex(x => x.State);
            e.Property(x => x.State).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null && x.Account!.DeletedAt == null);
        });

        // ── ورقِ روزانه ───────────────────────────────────────────────────
        b.Entity<WaraqEntry>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.DateKey);
            e.HasIndex(x => x.LegacyId);
            e.Property(x => x.ActiveShift).HasConversion<int>();
            e.HasMany(x => x.Shifts).WithOne(x => x.Waraq!).HasForeignKey(x => x.WaraqId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<WaraqShift>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.WaraqId, x.Kind });
            e.Property(x => x.Kind).HasConversion<int>();
            e.HasMany(x => x.Pumps).WithOne(x => x.Shift!).HasForeignKey(x => x.ShiftId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Transactions).WithOne(x => x.Shift!).HasForeignKey(x => x.ShiftId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.DeletedAt == null && x.Waraq!.DeletedAt == null);
        });

        b.Entity<WaraqPump>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ShiftId, x.SortIndex });
            e.HasIndex(x => new { x.ShiftId, x.SrcKey });   // یافتنِ ردیفِ همان پارچه
            e.Property(x => x.Fuel).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null && x.Shift!.DeletedAt == null);
        });

        b.Entity<WaraqTransaction>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ShiftId, x.SortIndex });
            e.Property(x => x.Fuel).HasConversion<int>();
            e.Property(x => x.Type).HasConversion<int>();
            e.Property(x => x.Unit).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null && x.Shift!.DeletedAt == null);
        });

        // ── فاکتورها ──────────────────────────────────────────────────────
        b.Entity<Invoice>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.InvoiceNumber);
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.DateKey);
            e.HasIndex(x => x.CustomerName);
            e.HasIndex(x => x.Fuel);
            e.HasIndex(x => x.LegacyId);
            e.Property(x => x.Status).HasConversion<int>();
            e.Property(x => x.Fuel).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        // ── کارمندان ──────────────────────────────────────────────────────
        b.Entity<StaffMember>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Name);
            e.HasIndex(x => x.LegacyId);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<AttendanceRow>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.StaffId, x.DateKey });
            e.HasIndex(x => x.DateKey);
            e.HasOne(x => x.Staff).WithMany().HasForeignKey(x => x.StaffId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<SalaryPayment>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.StaffId, x.MonthKey });
            e.HasOne(x => x.Staff).WithMany().HasForeignKey(x => x.StaffId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<StaffShortage>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.DateKey);
            e.HasIndex(x => x.StaffId);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<StaffShortSettle>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.NameKey);
            e.HasIndex(x => x.DateKey);
            e.Property(x => x.Kind).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<VoiceTemplate>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.AccountKey);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        // ── دیگر ──────────────────────────────────────────────────────────
        b.Entity<Camera>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.SortIndex);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<ExtraIncome>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.DateKey);
            e.HasIndex(x => x.MonthKey);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<PumpCalibration>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.Fuel, x.DateKey });
            e.Property(x => x.Fuel).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<FuelTank>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.Fuel, x.Num });
            e.Property(x => x.Fuel).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<TankFill>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.PurchaseId);
            e.HasOne(x => x.Purchase).WithMany().HasForeignKey(x => x.PurchaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Tank).WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<FuelConversion>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.DateKey);
            e.HasIndex(x => x.MonthKey);
            e.Property(x => x.FromFuel).HasConversion<int>();
            e.Property(x => x.ToFuel).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<RateHistoryEntry>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.Fuel, x.DateKey });
            e.HasIndex(x => x.MonthKey);
            e.Property(x => x.Fuel).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<TrashItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Kind);
            e.HasIndex(x => x.DeletedAtUtc);
            // سطلِ زباله عمداً فیلترِ حذفِ نرم ندارد — خودش همان سطل است.
        });

        b.Entity<Setting>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Key).IsUnique();
            e.Property(x => x.Key).IsRequired();
        });

        b.Entity<AppUser>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.UserName).IsUnique();
            e.Property(x => x.Role).HasConversion<int>();
            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        b.Entity<AuditEntry>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.AtUtc);
            e.HasIndex(x => x.Action);
        });

        b.Entity<SectionNote>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.SectionKey).IsRequired();
            e.HasIndex(x => x.SectionKey);          // «نوت‌های همین بخش»
        });

        b.Entity<SectionNoteDraft>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.SectionKey).IsRequired();
            // هر بخش فقط یک پیش‌نویس دارد — همان ‎_noteDrafts()[key]‎ی نسخهٔ وب
            e.HasIndex(x => x.SectionKey).IsUnique();
        });

        b.Entity<SyncConflict>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.State);
        });

        b.Entity<SyncOp>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.OpId).IsRequired();
            //  ⚠️ یکتا: دو بار فرستادنِ یک دسته نباید دو ردیف بسازد، و
            //  خودِ سرور هم با همین «تکراری» را می‌شناسد.
            e.HasIndex(x => x.OpId).IsUnique();
            //  «چه چیزی هنوز نرفته» — پرس‌وجوی همیشگیِ فرستنده
            e.HasIndex(x => new { x.Synced, x.Id });
            //  «این ردیف از پیش opی دارد؟» — پرس‌وجوی پاسِ «بارِ اول»
            e.HasIndex(x => new { x.TableName, x.RowUid });
            //  ⛔ حذفِ نرم ندارد: دفترِ کار است، نه دادهٔ کاربر.
        });

        b.Entity<SyncStateRow>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
        });

        base.OnModelCreating(b);
    }

    /// <summary>
    /// مهرِ زمان خودکار. هیچ سرویسی نباید یادش برود — پس این‌جا، در یک جا،
    /// برای همهٔ موجودیت‌ها انجام می‌شود.
    /// </summary>
    /// <summary>
    /// ══ شمارهٔ نسخهٔ داده ═══════════════════════════════════════════════════
    /// با هر ذخیره یکی بالا می‌رود. هر کاری که «اگر چیزی عوض نشده، دوباره
    /// حساب نکن» می‌خواهد (نوارِ بالا، داشبورد، عکسِ زندهٔ سرور) همین را
    /// نگاه می‌کند — نه این‌که هر بار همهٔ دفترها را از نو بخواند.
    /// ⚠️ فقط نوشتن‌های EF را می‌بیند؛ نوشتنِ خام (‎ExecuteSql‎) باید خودش
    /// <see cref="Bump"/> بزند. پشتیبان‌گیری (‎VACUUM INTO‎) چیزی را عوض نمی‌کند.
    /// </summary>
    public static long Version => Interlocked.Read(ref _version);
    private static long _version = 1;
    public static long FinancialSummaryVersion => Interlocked.Read(ref _financialSummaryVersion);
    private static long _financialSummaryVersion = 1;
    private bool _refreshFinancialSummary;
    private bool _purchaseChanged;
    private static long _purchaseRevision;
    public static long PurchaseRevision => Interlocked.Read(ref _purchaseRevision);

    /// <summary>
    /// هر ذخیره — موتورِ همگام‌سازی از همین‌جا بیدار می‌شود (مکثِ ۵۰۰ms
    /// آن‌طرف اعمال می‌شود، پس صد ذخیرهٔ پشتِ سرِ هم یک <c>push</c> است).
    ///
    /// ⚠️ هیچ کارِ سنگینی به این نچسبانید: روی همان نخی صدا می‌خورد که
    /// نوشته است.
    /// </summary>
    public static event Action? Saved;

    /// <summary>
    /// ══ «کارِ بلندِ پس‌زمینه: یک خبر در پایان، نه یکی برای هر تکه» (۱۴۰۵/۰۷/۲۲) ══
    /// گزارشِ صاحب ریپو: «رفتن توی بعضی بخش‌ها کمی طول می‌کشد.» سنجهٔ ‎years‎ و دوپاره‌جویی
    /// (‎bisect‎) نشان داد: کارِ یک‌بارهٔ «فروشِ ورق‌های قدیم» (‎FixOldSales‎) با هر تکهٔ صدتایی
    /// ‎Version‎ را بالا می‌برد، پس هر بخشی که همان لحظه باز می‌شد «داده عوض شد» می‌دید و از نو
    /// می‌خواند و می‌ساخت — زیربخش‌ها ۲ ثانیه به‌جای ۰٫۵. در این دامنه ذخیره‌ها ‎Bump‎ نمی‌زنند
    /// و خودِ کار یک بار در پایان می‌زند. ⛔ فقط برای کارِ پس‌زمینه‌ای که خودش در پایان ‎Bump‎ می‌زند.
    /// </summary>
    public static IDisposable QuietSaves()
    {
        _quiet.Value = true;
        return new Quiet();
    }
    private static readonly AsyncLocal<bool> _quiet = new();
    private sealed class Quiet : IDisposable { public void Dispose() => _quiet.Value = false; }

    /// <summary>‎Bump‎ِ پس از ذخیره — جز در دامنهٔ <see cref="QuietSaves"/>.</summary>
    private void BumpAfterSave()
    {
        if (_purchaseChanged) Interlocked.Increment(ref _purchaseRevision);
        if (!_quiet.Value) Bump(_refreshFinancialSummary);
    }

    public static void Bump()
    {
        Interlocked.Increment(ref _purchaseRevision);
        Bump(true);
    }

    private static void Bump(bool refreshFinancialSummary)
    {
        if (refreshFinancialSummary) Interlocked.Increment(ref _financialSummaryVersion);
        Interlocked.Increment(ref _version);
        try { Saved?.Invoke(); } catch { /* شنونده نباید ذخیره را بشکند */ }
    }

    public override int SaveChanges()
    {
        var book = OnlyBookkeeping(); Stamp(); var t = NewTrash();
        var n = base.SaveChanges(); AcceptEdits(); if (n > 0 && !book) BumpAfterSave(); RaiseTrash(t); return n;
    }

    public override async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        var book = OnlyBookkeeping(); Stamp(); var t = NewTrash();
        var n = await base.SaveChangesAsync(ct); AcceptEdits(); if (n > 0 && !book) BumpAfterSave(); RaiseTrash(t); return n;
    }

    /// <summary>
    /// ⛔ ذخیره‌ای که فقط حالِ همگام‌سازی را می‌نویسد (‎SyncState‎ و ‎SyncOps‎)
    /// شمارهٔ نسخهٔ داده را بالا نمی‌برد (۱۴۰۵/۰۷/۱۶). آن دو دادهٔ کاربر نیستند،
    /// ولی هر دورِ سی‌ثانیه‌ایِ همگام‌سازی ‎Version‎ را جلو می‌برد و هر ترمزِ
    /// «داده عوض نشده؟» (بازگشت به بخش، نوار، داشبورد، هشدارها) را می‌شکست —
    /// پس با هر بار رفتن به «صرافی» کلِ جدول از نو خوانده و ساخته می‌شد.
    /// سنجه‌ها همگام‌سازی را خاموش دارند و هیچ‌وقت این را نمی‌دیدند.
    /// </summary>
    private bool OnlyBookkeeping()
    {
        if (!SuppressOps) return false;
        var any = false;
        foreach (var e in ChangeTracker.Entries())
        {
            if (e.State is EntityState.Unchanged or EntityState.Detached) continue;
            if (e.Entity is not (SyncStateRow or SyncOp)) return false;
            any = true;
        }
        return any;
    }

    /// <summary>
    /// ══ «همین حالا چیزی به سطل رفت» — برای ‎Ctrl+Z‎ی حذف ═══════════════════════
    ///
    /// هر حذفی در این برنامه یک قلمِ سطل در <b>همان</b> ذخیره می‌گذارد
    /// (‎TrashService.RememberAsync‎)، پس «چه چیزی همین حالا حذف شد» را این‌جا
    /// بی دست زدن به سی‌وچند سرویسِ حذف می‌شود فهمید — همان «یک نقطه»ای که
    /// دفترِ همگام‌سازی هم دارد. شنونده (‎UndoHub‎ی برنامه) از روی همین
    /// می‌داند ‎Ctrl+Z‎ چه چیزی را برگرداند.
    ///
    /// ⚠️ شناسه‌ها پس از ذخیره معلوم‌اند، پس رویداد <b>پس از</b> ذخیره می‌رود؛
    /// و شنونده هرگز نباید ذخیره را بشکند.
    /// </summary>
    public static event Action<IReadOnlyList<(long Id, string? Kind)>>? TrashAdded;

    private List<TrashItem>? NewTrash()
    {
        if (TrashAdded is null) return null;
        var l = ChangeTracker.Entries<TrashItem>()
                             .Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToList();
        return l.Count == 0 ? null : l;
    }

    private static void RaiseTrash(List<TrashItem>? l)
    {
        if (l is null) return;
        try { TrashAdded?.Invoke(l.Select(t => (t.Id, t.Kind)).ToList()); } catch { }
    }

    /// <summary>
    /// همین یک ذخیره op نسازد (حالِ همگام‌سازی، مهاجرت).
    ///
    /// ⛔ **مالِ همین نمونه است، نه سراسری.** پیش از این `OpLog.Enabled`ِ
    /// ایستا دور و برِ هر ذخیرهٔ حالِ همگام‌سازی (روی نخِ دیگر، صدها بار سرِ
    /// «بارِ اول») خاموش می‌شد؛ ذخیرهٔ کاربر که همان لحظه می‌رسید هیچ opی
    /// نمی‌گرفت و به سرور و کامپیوترِ دیگر هرگز نمی‌رسید.
    /// </summary>
    public bool SuppressOps { get; set; }

    private void Stamp()
    {
        var now = AppClock.UtcNow;
        var nowMs = new DateTimeOffset(now, TimeSpan.Zero).ToUnixTimeMilliseconds();

        // ⚠️ **فهرست، نه شمارنده**: پایین‌تر ردیف‌های `SyncOp` به همین
        // ChangeTracker اضافه می‌شوند و شمارشِ زنده همان‌جا می‌شکست.
        var entries = ChangeTracker.Entries<EntityBase>().ToList();
        _savedRows.Clear();
        _refreshFinancialSummary = false;
        _purchaseChanged = false;
        var ops = OpLog.Enabled && !SuppressOps ? new List<SyncOp>() : null;

        foreach (var entry in entries)
        {
            // حالِ **پیش از** حذفِ نرم — وگرنه حذف در دفتر «ویرایش» دیده می‌شد
            var was = entry.State;

            if (was == EntityState.Added) { entry.Entity.CreatedAt = now; entry.Entity.UpdatedAt = now; }
            else if (was == EntityState.Modified) entry.Property(e => e.UpdatedAt).CurrentValue = now;
            else if (was == EntityState.Deleted)
            {
                // سطلِ زباله و تاریخچه خودشان «بایگانی»اند؛ حذف از آن‌ها باید
                // واقعاً حذف باشد، وگرنه «خالی کردنِ سطل» هیچ‌وقت خالی نمی‌کند.
                if (entry.Entity is TrashItem or AuditEntry) continue;

                // بقیه: حذفِ نرم — رکوردِ مالی هیچ‌وقت واقعاً پاک نمی‌شود
                entry.State = EntityState.Modified;
                entry.Entity.DeletedAt = now;
                entry.Entity.UpdatedAt = now;
            }
            else continue;

            //  ⛔ شورا ج۶: کلیدهای تاریخ از متنِ همان ردیف — پیش از دفترِ تغییرات،
            //  تا op هم همان کلیدِ درست را ببرد. حذفِ نرم دست نمی‌زند.
            if (entry.Entity is FuelPurchase) _purchaseChanged = true;
            if (was != EntityState.Deleted) DeriveDateKeys(entry);

            // ══ دفترِ تغییرات ═══════════════════════════════════════════════
            // همین‌جا و نه جای دیگر: هر سرویسی که چیزی می‌نویسد سرِ آخر به
            // همین `SaveChanges` می‌رسد، پس «یک نقطه»ی بندِ ۲۰٫۱ همین است.
            // Typing in section notes cannot change any of the four financial totals.
            if (entry.Entity is not (SectionNoteDraft or SectionNote))
                _refreshFinancialSummary = true;
            if (Editable(entry.Entity)) _savedRows.Add(entry.Entity);
            if (!OpLog.Tracked(entry)) continue;
            //  ⚠️ شناسهٔ سراسری حتی وقتی op ساخته نمی‌شود: ردیفِ بی‌SyncUid را
            //  «بارِ اول» هرگز نمی‌فرستد (`SeedTable`).
            if (string.IsNullOrEmpty(entry.Entity.SyncUid)) entry.Property(e => e.SyncUid).CurrentValue = Ulid.New(nowMs);
            if (ops is null) continue;
            //  ⛔ حذفِ نرم با نوشتنِ خودِ ستون (‎x.DeletedAt = now‎، نه ‎Remove‎) هم «حذف» است،
            //  نه «ویرایش» — وگرنه کامپیوترِ دیگر با قاعدهٔ «ویرایش زنده می‌کند» نگهش می‌داشت (۱۴۰۵/۰۷/۲۸).
            var opState = was == EntityState.Modified && entry.Entity.DeletedAt is not null
                          && entry.Property(nameof(EntityBase.DeletedAt)) is { IsModified: true, OriginalValue: null }
                ? EntityState.Deleted : was;
            if (OpLog.Build(entry, opState, nowMs) is { } op) ops.Add(op);
        }

        // در **همان** تراکنش می‌نشینند: یا داده و دفتر هر دو، یا هیچ‌کدام
        //  ⚠️ پدر پیش از فرزند (`OpLog.Rank`) — ترتیبِ ChangeTracker فرزندی را
        //  که با پدرش در یک ذخیره ساخته شده گاهی زودتر می‌آورد
        if (ops is { Count: > 1 })
        {
            var rank = OpLog.Rank(Model);
            ops = ops.OrderBy(o => rank.GetValueOrDefault(o.TableName)).ToList();
        }
        if (ops is { Count: > 0 }) SyncOps.AddRange(ops);
    }

    /// <summary>
    /// ══ شورا، ج۶ — کلیدهای تاریخ یک جا ساخته می‌شوند ══════════════════════════
    ///
    /// هر جدولی که <c>DateShamsi</c> (متن) و <c>DateKey</c> (عدد) دارد، با هر
    /// ذخیره کلیدش را از <b>متنِ همان ردیف</b> می‌گیرد (<see cref="DateKeys"/>)؛ و اگر
    /// <c>MonthKey</c> هم دارد، ماه از همان کلید. پس هیچ راهی که کلید را فراموش کند
    /// ردیفِ بی‌ماه یا ماهِ غلط نمی‌گذارد.
    ///
    /// ⚠️ متنِ ناخوانا یا خالی <b>هیچ</b> چیزی را عوض نمی‌کند: کلیدِ موجود همان
    /// می‌ماند (ردیف‌هایی که فقط کلید دارند). و متنِ کاربر هرگز نوشته نمی‌شود.
    /// ⛔ جدولی که <c>MonthKey</c>ش معنای دیگری دارد (مثلِ ماهِ معاش) نباید
    /// <c>DateKey</c> داشته باشد — <c>DateKeyCanonTests</c> فهرستِ این جدول‌ها را قفل کرده.
    /// </summary>
    internal static void DeriveDateKeys(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry)
    {
        var t = entry.Metadata;
        var dk = t.FindProperty("DateKey");
        if (dk is null || dk.ClrType != typeof(int) || t.FindProperty("DateShamsi") is null) return;
        var k = DateKeys.Key(entry.Property("DateShamsi").CurrentValue as string);
        if (k == 0) return;
        var pk = entry.Property("DateKey");
        if (!Equals(pk.CurrentValue, k)) pk.CurrentValue = k;
        if (t.FindProperty("MonthKey") is null) return;
        var m = DateKeys.Month(k);
        var pm = entry.Property("MonthKey");
        if (!string.Equals(pm.CurrentValue as string, m, StringComparison.Ordinal)) pm.CurrentValue = m;
    }
}
