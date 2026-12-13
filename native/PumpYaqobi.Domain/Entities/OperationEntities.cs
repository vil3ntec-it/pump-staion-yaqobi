using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Domain;

namespace PumpYaqobi.Domain.Entities;

// ══ پارچه‌ها ══════════════════════════════════════════════════════════════════

/// <summary>روز یا شب.</summary>
public enum ShiftKind { Day = 1, Night = 2 }

/// <summary>
/// یک شیفتِ پارچه — همان <c>shiftData</c>ِ نسخهٔ وب.
/// فروش/پول/فایده در همان‌جا هم ذخیره می‌شدند؛ اینجا هم ذخیره می‌شوند تا
/// گزارش‌های کهنه دقیقاً همان عددی را نشان دهند که آن روز ثبت شد.
/// </summary>
public class ShiftData : EntityBase
{
    public string? Name { get; set; }
    public int PumpNum { get; set; }
    public decimal Start { get; set; }
    public decimal End { get; set; }
    /// <summary>
    /// ══ لیترِ آزمایشی (۱۴۰۵/۰۷/۲۲) ══
    /// تیلی که برای سنجشِ پمپ در پیمانه ریخته و به مخزن برگردانده شد. از فروشِ همین
    /// پایه کم می‌شود (‎فروش = ختم − شروع − آزمایشی‎): نه پول دارد، نه فایده، نه قرض است
    /// نه مصرف — و چون فروش نیست، از موجودیِ مخزن هم کم نمی‌شود. صفر ⇒ همان رفتارِ همیشه.
    /// </summary>
    public decimal TestLiters { get; set; }
    public decimal Price { get; set; }
    public decimal ProfitPer { get; set; }
    public decimal BuyPerLiter { get; set; }
    public decimal Sale { get; set; }
    public decimal Money { get; set; }
    public decimal Debt { get; set; }
    public decimal Available { get; set; }
    public decimal AvailMan { get; set; }
    public decimal Profit { get; set; }
    public string? Note { get; set; }
    public string? SavedAt { get; set; }
}

/// <summary>
/// یک «پارچه» (گزارش) — پطرول: <c>DB.reports</c>، دیزل: <c>DB.shifts</c>.
/// هر دو در یک جدول جمع شده‌اند چون ساختارشان یکی است؛ <see cref="Fuel"/> جدایشان می‌کند.
/// </summary>
public class ParchaReport : EntityBase
{
    public string? LegacyId { get; set; }
    public int ReportNum { get; set; }
    public string? DateShamsi { get; set; }
    public int DateKey { get; set; }
    public string? DateMiladi { get; set; }
    public string? DateQamari { get; set; }
    public FuelType Fuel { get; set; } = FuelType.Petrol;

    public long? DayShiftId { get; set; }
    public ShiftData? DayShift { get; set; }
    public long? NightShiftId { get; set; }
    public ShiftData? NightShift { get; set; }
}

// ══ مخزن و خرید تیل ═══════════════════════════════════════════════════════════

/// <summary>یک خریدِ تیل (DB.fuelEntries) — پایهٔ «مخزن» و «فی لیترِ خرید».</summary>
public class FuelPurchase : EntityBase
{
    public string? LegacyId { get; set; }
    public FuelType Fuel { get; set; } = FuelType.Petrol;
    public string? DateShamsi { get; set; }
    public int DateKey { get; set; }
    public string? Seller { get; set; }
    public decimal Kg { get; set; }
    public decimal Density { get; set; }
    public decimal PriceTon { get; set; }
    public decimal UsdRate { get; set; }
    public decimal Ton { get; set; }
    public decimal Liters { get; set; }
    public decimal TotalUsd { get; set; }
    public decimal TotalAfn { get; set; }
    public decimal PerLiter { get; set; }
    public string? Note { get; set; }
}

/// <summary>
/// ══ یک مخزن با شماره — مثلِ «شمارهٔ پایه» (۱۴۰۵/۰۷/۲۲) ══
/// خواستهٔ صاحب ریپو: «خرید را در مخزن‌های مختلف می‌برم؛ تیل از اولی کم می‌شود و وقتی تمام شد
/// روی مخزنِ دوم می‌رود.» شماره ترتیبِ کشیدن هم هست: کوچک‌ترین شماره‌ای که تیل دارد.
/// ⛔ تا هیچ مخزنی تعریف نشده، مخزن همان یک مخزنِ همیشگیِ هر تیل است — هیچ عددی عوض نمی‌شود.
/// </summary>
public class FuelTank : EntityBase
{
    public FuelType Fuel { get; set; } = FuelType.Petrol;
    public int Num { get; set; }
    public decimal Capacity { get; set; }
    public string? Note { get; set; }
}

/// <summary>
/// سهمِ یک خرید در یک مخزن (لیتر). خریدی که هیچ سهمی ندارد (خریدهای پیش از این نسخه) به
/// کوچک‌ترین مخزن می‌رود. ⛔ جمعِ سهم‌های یک خرید هرگز از لیترِ همان خرید بیشتر نیست.
/// </summary>
public class TankFill : EntityBase
{
    public long PurchaseId { get; set; }
    public FuelPurchase? Purchase { get; set; }
    public long TankId { get; set; }
    public FuelTank? Tank { get; set; }
    public decimal Liters { get; set; }
}

/// <summary>میله‌زنیِ مخزن (DB.tankDips) — اندازهٔ واقعی در برابر اندازهٔ دفتری.</summary>
public class TankDip : EntityBase, ILedgerRow
{
    public FuelType Fuel { get; set; } = FuelType.Petrol;
    public string? DateShamsi { get; set; }
    public int DateKey { get; set; }
    public string? MonthKey { get; set; }
    public decimal Measured { get; set; }
    public decimal Expected { get; set; }

    /// <summary>
    /// «دفتر برابرِ عددِ واقعی شود» — همان ‎DB.tankAdjusts‎ی نسخهٔ وب.
    ///
    /// وقتی مدیر در میله‌زنی این را بزند، فرقِ میله‌زنی با دفتر این‌جا ثبت
    /// می‌شود و از آن پس در موجودیِ مخزن، داشبورد و هشدارِ کمبود شمرده
    /// می‌شود. صفر یعنی «فقط ثبت شد، دفتر دست نخورد».
    ///
    /// ⚠️ با برداشتنِ همین میله‌زنی، اصلاح هم برمی‌گردد — چون روی خودِ رکورد
    /// نشسته، نه در فهرستی جدا.
    /// </summary>
    public decimal BookAdjust { get; set; }

    /// <summary>
    /// آبِ تهِ مخزن (لیتر) در همین میله‌زنی — ۳.۱.۲۶۸. صفر یعنی آب نبود یا سنجیده نشد.
    /// ⚠️ فقط ثبت و هشدار: موجودیِ مخزن و هیچ حسابی را عوض نمی‌کند.
    /// </summary>
    public decimal Water { get; set; }

    /// <summary>
    /// دمای تیل هنگامِ میله‌زنی (°C) — ۳.۱.۲۶۸. null یعنی سنجیده نشد. فقط برای نشان دادنِ
    /// «حجم در ۱۵ درجه» (‎TankDipService.At15‎)؛ موجودی و دفتر همان لیترِ میله می‌مانند.
    /// </summary>
    public decimal? Temperature { get; set; }

    public string? Note { get; set; }
}

/// <summary>
/// تخلیهٔ تانکر (DB.tankerLogs).
///
/// دو عددِ جدا، و همین دو عدد کلِ ماجراست: چقدر در بارنامه نوشته شده و چقدر
/// واقعاً در مخزن ریخته شد. کمتر بودنِ دومی از اولی «کم‌آمدِ تحویل» است و در
/// گزارشِ ماهانه هم جمع می‌شود.
///
/// ⚠️ این‌جا هیچ عددی به موجودیِ مخزن نمی‌رود — موجودی از خودِ خریدها می‌آید.
/// دفترِ تخلیه فقط برای پیدا کردنِ کم‌آمدِ راننده است، همان‌طور که در نسخهٔ وب بود.
/// </summary>
public class TankerUnload : EntityBase, ILedgerRow
{
    public FuelType Fuel { get; set; } = FuelType.Petrol;
    public string? DateShamsi { get; set; }
    public int DateKey { get; set; }
    public string? MonthKey { get; set; }
    public string? Driver { get; set; }
    public string? Plate { get; set; }
    /// <summary>شرکتِ فروشندهٔ همین بار — برای جمعِ کم‌آمدِ هر شرکت (۳.۱.۲۶۸). اختیاری.</summary>
    public string? Company { get; set; }
    /// <summary>لیترِ نوشته‌شده در بارنامه.</summary>
    public decimal Manifest { get; set; }
    /// <summary>لیتری که واقعاً تحویل گرفته شد.</summary>
    public decimal Actual { get; set; }
    public string? Note { get; set; }

    /// <summary>
    /// ستونِ تک‌عددیِ نسخه‌های پیش از «بارنامه/تحویل».
    ///
    /// ⚠️ برداشته نمی‌شود: روی دیتابیسِ کاربری که از پیش برنامه را داشته این
    /// ستون <c>NOT NULL</c> ساخته شده، و اگر از موجودیت پاک شود هر
    /// <c>INSERT</c>ِ تازه با «NOT NULL constraint failed» رد می‌شود.
    /// در هیچ محاسبه‌ای نیست.
    /// </summary>
    public decimal Liters { get; set; }
}

/// <summary>
/// سنجشِ درستیِ یک پایه (نازل) با پیمانه — ۳.۱.۲۶۸. مثلاً ۲۰ لیتر در پیمانه، و آن‌چه
/// شمارندهٔ پایه نشان داد. ⚠️ فقط دفترِ سنجش است: لیترِ آزمایشیِ برگشته به مخزن جای
/// خودش را دارد (‎TestLiters‎ی ورق و پارچه) و این‌جا به هیچ موجودی یا فروشی نمی‌رسد.
/// </summary>
public class PumpCalibration : EntityBase
{
    public FuelType Fuel { get; set; } = FuelType.Petrol;
    public string? DateShamsi { get; set; }
    public int DateKey { get; set; }
    /// <summary>شمارهٔ پایه، همان شمارهٔ ورق و پارچه.</summary>
    public int PumpNum { get; set; }
    /// <summary>لیترِ واقعیِ پیمانه.</summary>
    public decimal CanLiters { get; set; }
    /// <summary>لیتری که شمارندهٔ پایه نشان داد.</summary>
    public decimal MeterLiters { get; set; }
    public string? Note { get; set; }
}

// ══ شرکت‌های تیل ══════════════════════════════════════════════════════════════

/// <summary>حسابِ یک شرکتِ تیل (DB.tilCompanies) — دو دفترِ جدا: پطرول و دیزل.</summary>
public class TilCompany : EntityBase
{
    public string? LegacyId { get; set; }
    public string? Name { get; set; }
    public string? Note { get; set; }
    /// <summary>نرخِ تبدیلِ دستیِ همین شرکت. صفر یعنی «از میانگینِ خریدها بگیر».</summary>
    public decimal? UsdRate { get; set; }
    public List<CompanyRow> Rows { get; set; } = new();

    /// <summary>
    /// ‎company.purchaseCheckpoint‎ی سایت: شمارهٔ آخرین خریدِ مخزن که پیش از
    /// «جدول جدید» شمرده شد. کادرِ «خریدهای پطرول/دیزل» فقط خریدهای بعد از
    /// این را می‌شمارد تا مثل خودِ جدول از صفر شروع کند؛ خریدهای قدیم در
    /// آرشیو می‌مانند و خودِ خریدِ مخزن هیچ‌وقت پاک نمی‌شود.
    /// </summary>
    [SyncParent(typeof(FuelPurchase))]
    public long PurchaseCheckpointPetrol { get; set; }
    [SyncParent(typeof(FuelPurchase))]
    public long PurchaseCheckpointDiesel { get; set; }

    /// <summary>رمزِ کیو‌آرِ زنده — همان قاعدهٔ ‎DebtAccount.QrKey‎.</summary>
    public string? QrKey { get; set; }
}

/// <summary>
/// یک جدولِ آرشیوشدهٔ شرکت — ‎company.tableHistory[i]‎ی سایت. با «جدول جدید»
/// ردیف‌های همان تیل عکس گرفته می‌شوند و جدول خالی می‌شود؛ پطرول و دیزل دو
/// دفترِ جدا هستند و نو کردنِ یکی آنِ دیگری را آرشیو نمی‌کند.
/// </summary>
public class CompanyTableArchive : EntityBase
{
    [SyncParent(typeof(TilCompany))]
    public long CompanyId { get; set; }
    public FuelType Fuel { get; set; } = FuelType.Petrol;
    public string? CreatedShamsi { get; set; }
    public string RowsJson { get; set; } = "[]";
    public int RowCount { get; set; }
    /// <summary>بازهٔ خریدهای مخزنِ همین جدول: ‎purchasesAfter < Id ≤ purchasesBefore‎.</summary>
    [SyncParent(typeof(FuelPurchase))]
    public long PurchasesAfter { get; set; }
    [SyncParent(typeof(FuelPurchase))]
    public long PurchasesBefore { get; set; }
}

/// <summary>یک ردیفِ حسابِ شرکت. «تن/دالر/فی» خرید است و «پول» پرداخت.</summary>
public class CompanyRow : EntityBase
{
    public long CompanyId { get; set; }
    public TilCompany? Company { get; set; }
    public FuelType Fuel { get; set; } = FuelType.Petrol;
    public int SortIndex { get; set; }
    public string? DateShamsi { get; set; }
    public int DateKey { get; set; }
    public string? Name { get; set; }
    public decimal Kg { get; set; }
    public decimal Ton { get; set; }
    /// <summary>قیمتِ هر تن به دالر.</summary>
    public decimal Usd { get; set; }
    /// <summary>نرخِ دالر.</summary>
    public decimal Rate { get; set; }
    /// <summary>پرداختی.</summary>
    public decimal Poul { get; set; }
    public Currency PoulCurrency { get; set; } = Currency.Afn;
    /// <summary>نرخِ پولِ ردیف — فقط برای دادهٔ کهنه؛ ستونش برداشته شده.</summary>
    public decimal? PayRate { get; set; }
    /// <summary>ردیفی که خودکار از «خریدِ مخزن» ساخته شده.</summary>
    public string? SourcePurchaseId { get; set; }
    /// <summary>ردیفی که خودکار از رسیدِ صرافی یا گاوصندوق ساخته شده.</summary>
    public string? SourceReceiptId { get; set; }

    /// <summary>
    /// ‎srcSarrafiId‎ — ردیفی که خودکار از یک سطرِ صرافی ساخته شده.
    /// با ویرایش یا حذفِ همان سطر، همین ردیف هم به‌روز یا برداشته می‌شود.
    /// </summary>
    public string? SourceExchangeId { get; set; }
    public string? Note { get; set; }

    /// <summary>ردیفِ واقعاً خالی — ‎_isEmptyCompanyRow‎.</summary>
    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Name) && Ton == 0m && Kg == 0m && Usd == 0m
        && Rate == 0m && Poul == 0m
        && SourcePurchaseId is null && SourceReceiptId is null
        && SourceExchangeId is null;
}

// ══ تیل امانت ═════════════════════════════════════════════════════════════════

public enum AmanatRowState { Open = 1, Closed = 2 }

/// <summary>کادرِ حسابِ امانت (DB.amanatAccounts).</summary>
public class AmanatAccount : EntityBase
{
    public string? LegacyId { get; set; }
    public string? Name { get; set; }
    public FuelType Fuel { get; set; } = FuelType.Petrol;
    /// <summary>فیصدیِ خودِ پمپ.</summary>
    public decimal? MyPct { get; set; }
    public decimal? Rate { get; set; }
    public string? Note { get; set; }
    public List<AmanatRow> Rows { get; set; } = new();
}

/// <summary>یک محمولهٔ امانت.</summary>
public class AmanatRow : EntityBase
{
    public long AccountId { get; set; }
    public AmanatAccount? Account { get; set; }
    public int SortIndex { get; set; }
    public string? DateShamsi { get; set; }
    public int DateKey { get; set; }
    public string? Name { get; set; }
    public string? ToAccount { get; set; }
    public decimal? Liters { get; set; }
    public decimal? Taken { get; set; }
    public decimal? Days { get; set; }
    public decimal? Temp { get; set; }
    /// <summary>‎row.myPct‎ی سایت — فیصدیِ هدفِ همین ردیف. ‎null‎ ⇐ از ‎AmanatAccount.MyPct‎ (با «↑»).</summary>
    public decimal? MyPct { get; set; }
    public AmanatRowState State { get; set; } = AmanatRowState.Open;
    public string? CloseDate { get; set; }
    /// <summary>«سرپوش» — باز یا بسته بودنِ درِ تانکر.</summary>
    public string? Lid { get; set; }
    public decimal? BasePct { get; set; }
    public decimal? Actual { get; set; }
    public string? Note { get; set; }
}

// ══ ورقِ روزانه ═══════════════════════════════════════════════════════════════

/// <summary>ورقِ یک روز (DB.waraqEntries) — دو شیفتِ جدا.</summary>
public class WaraqEntry : EntityBase
{
    public string? LegacyId { get; set; }
    public string? DateShamsi { get; set; }
    public int DateKey { get; set; }
    public string? Station { get; set; }
    public ShiftKind ActiveShift { get; set; } = ShiftKind.Day;
    public List<WaraqShift> Shifts { get; set; } = new();
}

/// <summary>یک شیفت داخلِ ورق.</summary>
public class WaraqShift : EntityBase
{
    public long WaraqId { get; set; }
    public WaraqEntry? Waraq { get; set; }
    public ShiftKind Kind { get; set; } = ShiftKind.Day;
    public string? WorkerName { get; set; }
    public decimal FabricDebt { get; set; }
    public decimal FabricAvailable { get; set; }
    public decimal AvailableFromShift { get; set; }
    /// <summary>فیِ کهنهٔ پطرولِ همین شیفت — فقط برای شناختنِ مبلغِ خودکارِ قدیمی.</summary>
    public decimal PricePerLiter { get; set; }
    /// <summary>فیِ کهنهٔ دیزلِ همین شیفت — همان کاربرد.</summary>
    public decimal PricePerLiterDiesel { get; set; }

    /// <summary>
    /// شمارشِ نوت هنگامِ تحویلِ شیفت (۳.۱.۲۶۸) — «نوت:تعداد» با ویرگول («1000:3,500:2»).
    /// ⚠️ فقط ثبت و مقایسه با «جمله فروش»؛ در هیچ حسابی نیست. خالی یعنی شمرده نشده.
    /// </summary>
    public string? CashCount { get; set; }
    public List<WaraqPump> Pumps { get; set; } = new();
    public List<WaraqTransaction> Transactions { get; set; } = new();
}

/// <summary>یک «پایه» (نازل) در ورق.</summary>
public class WaraqPump : EntityBase
{
    public long ShiftId { get; set; }
    public WaraqShift? Shift { get; set; }
    public int SortIndex { get; set; }
    public int Num { get; set; }
    public FuelType Fuel { get; set; } = FuelType.Petrol;
    /// <summary>نامِ کارمندِ همین پایه — ستونِ «نام» در جدولِ پایه‌های ورق.</summary>
    public string? Worker { get; set; }
    /// <summary>تاریخِ همین پایه؛ خالی یعنی همان تاریخِ ورق.</summary>
    public string? DateShamsi { get; set; }
    public string? Note { get; set; }
    public decimal Start { get; set; }
    public decimal End { get; set; }
    /// <summary>
    /// ══ لیترِ آزمایشی (۱۴۰۵/۰۷/۲۲) ══
    /// تیلی که برای سنجشِ پمپ در پیمانه ریخته و به مخزن برگردانده شد. از فروشِ همین
    /// پایه کم می‌شود (‎فروش = ختم − شروع − آزمایشی‎): نه پول دارد، نه فایده، نه قرض است
    /// نه مصرف — و چون فروش نیست، از موجودیِ مخزن هم کم نمی‌شود. صفر ⇒ همان رفتارِ همیشه.
    /// </summary>
    public decimal TestLiters { get; set; }
    public decimal PricePerLiter { get; set; }
    public decimal Debt { get; set; }

    /// <summary>
    /// شناسهٔ پارچه‌ای که این ردیف را ساخته — همان <c>srcKey</c>ِ نسخهٔ وب:
    /// «p-&lt;گزارش&gt;-day|night» برای پطرول و «d-&lt;پارچه&gt;-day|night» برای دیزل،
    /// و «p-live-day» و مانندِ آن برای ردیفِ موقتِ پیش از ذخیره.
    ///
    /// ⚠️ بدونِ این، ذخیرهٔ پارچهٔ دومِ همان شیفت، ردیفِ پارچهٔ اول را در ورق
    /// بازنویسی می‌کرد. نسخهٔ وب دقیقاً به همین دلیل این کلید را دارد.
    /// </summary>
    public string? SrcKey { get; set; }

    /// <summary>
    /// ══ «این شروعِ پایه از پایهٔ قبلی کمتر است» ═══════════════════════════════
    ///
    /// خواستهٔ صریحِ صاحب ریپو (۱۴۰۵/۰۷/۰۶): «اگر پارچهٔ اول ۲۲۳۰۰۰ بود و
    /// چندین پارچه با عددهای بالاتر دادم و بعد یکی پیدا شد که ۲۲۲۰۰۰ باشد…
    /// یک پیام بیاید بغلِ همان کادرِ شروع پایه و بگوید این کمتر است — و مانعی
    /// نباشد؛ و اگر ثبت را زد، توی ورق آن عدد سرخ باشد… و با یک دکمه بشود
    /// عادی‌اش کرد.»
    ///
    /// ⚠️ **مانع نیست** — فقط نشان است. شمارندهٔ پایه واقعاً می‌تواند عوض شود
    /// (تعویضِ پایه، صفر شدنِ شمارنده)، پس جلویش را گرفتن یعنی قفل کردنِ
    /// کاربر روی دادهٔ درست.
    ///
    /// ⚠️ و هیچ محاسبه‌ای از این نمی‌گذرد: نه فروش، نه لیتر، نه جمع. فقط رنگ.
    /// </summary>
    public bool LowBase { get; set; }
}

public enum WaraqTxnType { Debt = 1, Expense = 2 }

/// <summary>یک ردیفِ «قرض/مصرف» در ورق.</summary>
public class WaraqTransaction : EntityBase
{
    public WaraqTransaction DetachedForSave()
    {
        // Keep the editor's read snapshot and ledger identity when dispatching
        // a write to a worker thread. Only the navigation belongs to the UI.
        var copy = (WaraqTransaction)MemberwiseClone();
        copy.Shift = null;
        return copy;
    }

    public void AcceptBackgroundSave(WaraqTransaction saved)
    {
        if (Id == 0) Id = saved.Id;
        SyncUid ??= saved.SyncUid;
        CreatedAt = saved.CreatedAt;
        UpdatedAt = saved.UpdatedAt;
        // Typing may have continued during the write. Advance the baseline
        // to the acknowledged copy while keeping the live editor's values.
        EditOriginal = saved.EditOriginal;
        EditLedger = saved.EditLedger;
    }

    public long ShiftId { get; set; }
    public WaraqShift? Shift { get; set; }
    public int SortIndex { get; set; }
    public string? Name { get; set; }
    public decimal Liters { get; set; }
    public decimal Amount { get; set; }
    public WaraqTxnType Type { get; set; } = WaraqTxnType.Debt;
    public FuelType Fuel { get; set; } = FuelType.Petrol;

    /// <summary>
    /// null = «هنوز تصمیم نگرفته‌ایم» (دادهٔ کهنه)، true = مبلغ خودکار است،
    /// false = کاربر خودش نوشته و هیچ‌وقت بازحساب نمی‌شود.
    /// همان ‎t.amountAuto‎ی نسخهٔ وب — سه‌حالته، نه دوحالته.
    /// </summary>
    public bool? AmountAuto { get; set; }

    /// <summary>
    /// ══ ستونِ «واحد» ═══════════════════════════════════════════════════════
    /// ‎t.unit‎ی نسخهٔ وب: این ردیفِ قرض به کدام دفترِ حسابِ قرض‌دار برود —
    /// دفترِ «واحد تیل» یا دفترِ «واحد پول». پیش‌فرض تیل است، مثلِ سایت
    /// (‎t.unit === 'money' ? 'money' : 'fuel'‎).
    ///
    /// ⚠️ این دو دفتر کاملاً جدا هستند؛ همان قاعدهٔ همیشگیِ پروژه.
    /// </summary>
    public LedgerMode Unit { get; set; } = LedgerMode.Fuel;
}

// ══ فاکتورها ══════════════════════════════════════════════════════════════════

public enum InvoiceStatus { Pending = 1, Approved = 2 }

/// <summary>فاکتورِ فروش (DB.invoices).</summary>
public class Invoice : EntityBase
{
    public string? LegacyId { get; set; }
    public int InvoiceNumber { get; set; }
    public InvoiceStatus Status { get; set; } = InvoiceStatus.Pending;
    public FuelType Fuel { get; set; } = FuelType.Petrol;
    public string? DateShamsi { get; set; }
    public int DateKey { get; set; }
    public string? CustomerName { get; set; }
    public string? DebtAlias { get; set; }
    public string? VehicleType { get; set; }
    public string? Phone { get; set; }
    public decimal PricePerLiter { get; set; }
    public decimal Liters { get; set; }
    public decimal Amount { get; set; }
    public bool ByMoney { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAtUtc { get; set; } = AppClock.UtcNow;
    public DateTime? ApprovedAtUtc { get; set; }

    /// <summary>نرخِ روزِ ثبت — هرگز جایگزین نمی‌شود.</summary>
    public decimal? RateOnCreate { get; set; }
    /// <summary>نرخِ روزِ تایید — اختلافش با بالایی «زیانِ افزایشِ قیمت» است.</summary>
    public decimal? RateOnApprove { get; set; }
    /// <summary>
    /// «ضررِ نرخ دریافت شد» (۱۴۰۵/۰۷/۲۰) — فرقِ نرخِ روزِ گرفتن با نرخِ امروز از
    /// خودِ مشتری گرفته شده، پس در مفاد و ضرر ضرر شمرده نمی‌شود.
    /// </summary>
    public bool RateDiffReceived { get; set; }

    /// <summary>حسابِ قرض‌داری که فاکتور رویش نشسته.</summary>
    [SyncParent(typeof(DebtAccount))]
    public long? DebtAccountId { get; set; }
    /// <summary>
    /// لیترِ «رسیدِ تیل»ی که با تاییدِ این فاکتور به حساب اضافه شد.
    /// با برگشت یا حذفِ فاکتور دقیقاً همین مقدار پس گرفته می‌شود
    /// (‎posted_fuel_rasid‎ در نسخهٔ وب).
    /// </summary>
    public decimal? PostedFuelLiters { get; set; }
}

// ══ کارمندان ══════════════════════════════════════════════════════════════════

public class StaffMember : EntityBase
{
    public string? LegacyId { get; set; }
    public string? Name { get; set; }
    public string? ShiftIn { get; set; }
    public string? ShiftOut { get; set; }
    public decimal Salary { get; set; }
    public int PayDay { get; set; } = 1;
    public string? Note { get; set; }
}

public class AttendanceRow : EntityBase
{
    public long StaffId { get; set; }
    public StaffMember? Staff { get; set; }
    public string? DateShamsi { get; set; }
    public int DateKey { get; set; }
    /// <summary>«HH:mm» — آمدن.</summary>
    public string? In { get; set; }
    /// <summary>«HH:mm» — رفتن.</summary>
    public string? Out { get; set; }
    public string? Note { get; set; }
}

public class SalaryPayment : EntityBase
{
    public long StaffId { get; set; }
    public StaffMember? Staff { get; set; }
    /// <summary>«1405/06».</summary>
    public string? MonthKey { get; set; }
    public string? DateShamsi { get; set; }
    public decimal Amount { get; set; }
    public string? Note { get; set; }
}

/// <summary>کمبودیِ کارمند — کسریِ پولِ شیفت.</summary>
public class StaffShortage : EntityBase
{
    [SyncParent(typeof(StaffMember))]
    public long? StaffId { get; set; }
    public string? Name { get; set; }
    public string? DateShamsi { get; set; }
    public int DateKey { get; set; }
    public decimal Amount { get; set; }
    public decimal Paid { get; set; }
    public string? Note { get; set; }
}

/// <summary>
/// یک «رسیدِ کمبودی» یا «پرداختِ اضافی» به کارمند — ‎DB.staffShortSettles‎.
///
/// خودِ کمبودی/اضافی هیچ‌جا ذخیره نمی‌شود: از ورق‌های روزانه حساب می‌شود
/// (‎computeWaraqShortage‎). این جدول فقط دفترِ تسویه است و از ورق‌ها هیچ چیزی
/// کم نمی‌کند — همان جداییِ نسخهٔ وب.
///
///   🔴 کمبودی (‎Short‎) = کارمند به پمپ بدهکار است → رسید از او می‌گیریم.
///   🟢 اضافی  (‎Excess‎) = پمپ به کارمند بدهکار است → به او پرداخت می‌کنیم.
///
/// ⚠️ ثبت‌های قدیمیِ بی‌نوع «رسیدِ کمبودی» شمرده می‌شوند — دقیقاً همان
/// ‎(s.type || 'short')‎ی نسخهٔ وب.
/// </summary>
public class StaffShortSettle : EntityBase, ILedgerRow
{
    public string? LegacyId { get; set; }
    /// <summary>کلیدِ گروه‌بندی: نامِ نرمال‌شده (‎normFa‎) — نه شناسهٔ کارمند.</summary>
    public string? NameKey { get; set; }
    /// <summary>نامِ کارمند همان‌طور که در ورق نوشته شده.</summary>
    public string? Name { get; set; }
    public StaffSettleKind Kind { get; set; } = StaffSettleKind.Short;
    public decimal Amount { get; set; }
    public string? DateShamsi { get; set; }
    public int DateKey { get; set; }
    public string? MonthKey { get; set; }
    /// <summary>
    /// ماهی که این رسید کمبودیِ **آن** را تسویه می‌کند («1405/07») — خالی یعنی «همهٔ ماه‌ها»
    /// (رسیدهای کهنه و رسیدی که روی «همهٔ ماه‌ها» گرفته شد). (۱۴۰۵/۰۷/۱۸)
    /// </summary>
    public string? ForMonth { get; set; }
    /// <summary>ماندهٔ همان دوره پیش از این رسید — برای خودِ رسیدِ چاپی.</summary>
    public decimal RemainBefore { get; set; }
}

public enum StaffSettleKind { Short = 1, Excess = 2 }

/// <summary>
/// یک «صدای ثبت‌شده» برای جستجوی صوتیِ آفلاین — همان ‎DB.pumpVoiceTpl‎ی
/// نسخهٔ وب که در ‎localStorage‎ می‌نشست.
///
/// خودِ صدا ذخیره نمی‌شود؛ فقط ویژگی‌های فشرده‌اش (‎MFCC + دلتا‎، هر مقدار یک
/// بایت). پس نه حریمِ کسی می‌رود، نه دیسک پر می‌شود.
///
/// ⚠️ این‌ها با نسخهٔ موتور بی‌معنی می‌شوند: اگر روزی عددهای ‎VoiceEngine‎
/// عوض شوند، ویژگی‌های کهنه با تازه هم‌جنس نیستند و باید دور ریخته شوند.
/// برای همین <see cref="EngineVersion"/> کنارشان می‌نشیند.
/// </summary>
public class VoiceTemplate : EntityBase
{
    /// <summary>کلیدِ حساب («p12|s3») — همان کلیدی که ‎_vxLiveKey‎ می‌خواند.</summary>
    public string? AccountKey { get; set; }
    /// <summary>نامِ نمایشی، فقط برای پیامِ «🎤 فلانی».</summary>
    public string? Name { get; set; }
    public int Frames { get; set; }
    public int Dim { get; set; }
    /// <summary>‎Frames × Dim‎ بایتِ علامت‌دار.</summary>
    public byte[] Data { get; set; } = Array.Empty<byte>();
    public int EngineVersion { get; set; } = 1;
}

// ══ دیگر ══════════════════════════════════════════════════════════════════════

public class Camera : EntityBase
{
    public string? LegacyId { get; set; }
    public string? Name { get; set; }
    public string? Url { get; set; }
    public string? Note { get; set; }
    public int SortIndex { get; set; }
}

/// <summary>درآمدِ اضافی (DB.extraIncomes).</summary>
public class ExtraIncome : EntityBase, ILedgerRow
{
    public string? DateShamsi { get; set; }
    public int DateKey { get; set; }
    public string? MonthKey { get; set; }
    public decimal Qty { get; set; }
    public decimal Buy { get; set; }
    public decimal Market { get; set; }
    public string? Seller { get; set; }
    public decimal Amount { get; set; }
    public string? Note { get; set; }
}

/// <summary>
/// ══ تبدیلِ تیل — پطرول ⇄ دیزل (۱۴۰۵/۰۷/۱۸) ══════════════════════════════════
/// هر تبدیل یک ردیفِ دائمی: ارزشِ تیلِ مبدأ با قیمتِ خریدِ واقعیِ مخزن ⇐ تقسیم بر قیمتِ
/// خریدِ هر لیترِ تیلِ مقصد ⇐ لیترِ مجاز. همهٔ عددها همان لحظهٔ ثبت نوشته می‌شوند، پس
/// عوض شدنِ بعدیِ قیمت‌ها گذشته را عوض نمی‌کند. محاسبه: ‎FuelConversionService‎.
/// </summary>
public class FuelConversion : EntityBase, ILedgerRow
{
    public string? DateShamsi { get; set; }
    public int DateKey { get; set; }
    public string? MonthKey { get; set; }
    /// <summary>ساعتِ ثبت («14:05»).</summary>
    public string? TimeText { get; set; }
    public FuelType FromFuel { get; set; } = FuelType.Petrol;
    public FuelType ToFuel { get; set; } = FuelType.Diesel;
    /// <summary>لیترِ تیلِ مبدأ.</summary>
    public decimal Qty { get; set; }
    /// <summary>قیمتِ خریدِ هر لیترِ مبدأ.</summary>
    public decimal FromPrice { get; set; }
    public string? FromPriceSource { get; set; }
    /// <summary>ارزشِ کلِ مبدأ = لیتر × قیمتِ خرید.</summary>
    public decimal FromValue { get; set; }
    /// <summary>قیمتِ خریدِ هر لیترِ مقصد.</summary>
    public decimal ToPrice { get; set; }
    public string? ToPriceSource { get; set; }
    /// <summary>لیترِ مقصدِ قابلِ دریافت = ارزش ÷ قیمتِ مقصد.</summary>
    public decimal AllowedLiters { get; set; }
    /// <summary>لیترِ واقعاً تحویل‌شده.</summary>
    public decimal DeliveredLiters { get; set; }
    /// <summary>تحویل − مجاز (مثبت یعنی اضافه داده شد).</summary>
    public decimal DiffLiters { get; set; }
    /// <summary>سود (+) یا ضرر (−) = (مجاز − تحویل) × قیمتِ مقصد.</summary>
    public decimal ProfitLoss { get; set; }
    public string? Status { get; set; }
    public string? Note { get; set; }
}

/// <summary>تاریخچهٔ نرخِ اتحادیه (DB.rateHistory).</summary>
public class RateHistoryEntry : EntityBase, ILedgerRow
{
    public FuelType Fuel { get; set; } = FuelType.Petrol;
    public string? DateShamsi { get; set; }
    public int DateKey { get; set; }
    public string? MonthKey { get; set; }
    public decimal Rate { get; set; }
    public string? Note { get; set; }
}

/// <summary>
/// سطلِ زباله (DB.trash) — هر حذفی اول اینجا می‌آید و قابلِ برگرداندن است.
/// نوعِ رکورد و خودِ رکورد به‌صورت JSON نگه داشته می‌شوند تا هر جدولی را بپذیرد.
/// </summary>
public class TrashItem : EntityBase
{
    public string? Kind { get; set; }
    public string? Label { get; set; }
    public string? PayloadJson { get; set; }
    public DateTime DeletedAtUtc { get; set; } = AppClock.UtcNow;
    public string? DeletedBy { get; set; }
}

/// <summary>تنظیماتِ کلید-مقدارِ خودِ برنامه (نامِ پمپ، نرخ‌ها، آستانه‌ها…).</summary>
public class Setting : EntityBase
{
    public string Key { get; set; } = "";
    public string? Value { get; set; }
}

/// <summary>کاربرِ برنامه — رمزها هرگز به‌صورت متنِ خام ذخیره نمی‌شوند.</summary>
public class AppUser : EntityBase
{
    public string? UserName { get; set; }
    public string? DisplayName { get; set; }
    public UserRole Role { get; set; } = UserRole.Viewer;
    /// <summary>PBKDF2-SHA256 · نمکِ ۱۶ بایتی · ۲۱۰٬۰۰۰ دور.</summary>
    public string? PasswordHash { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? LastLoginUtc { get; set; }
}

/// <summary>ردِ کارهای مهم — «تاریخچه‌ها».</summary>
public class AuditEntry : EntityBase
{
    public DateTime AtUtc { get; set; } = AppClock.UtcNow;
    public string? DateShamsi { get; set; }
    public string? Actor { get; set; }
    public string? Action { get; set; }
    public string? Target { get; set; }
    public string? Detail { get; set; }
}

/// <summary>
/// یک ردیفِ «رسید پارچه‌ها» (‎DB.parchaReceipts‎).
///
/// این‌ها هنوز واردِ حسابِ کسی نشده‌اند — یک صفِ انتظارند. با «📥» یا «ثبت همه»
/// به حسابِ صاحبشان می‌روند و از این صف برداشته می‌شوند.
/// </summary>
public class ParchaReceipt : EntityBase
{
    public string? LegacyId { get; set; }
    public string? DateShamsi { get; set; }
    public int DateKey { get; set; }
    /// <summary>«به حساب» — نامی که ردیف باید به حسابِ او برود.</summary>
    public string? Account { get; set; }
    /// <summary>توضیحِ ردیف؛ نامِ حسابِ فرعی هم می‌تواند داخلش باشد.</summary>
    public string? Name { get; set; }
    public string? Hawala { get; set; }
    public decimal Liters { get; set; }
    public decimal PricePerLiter { get; set; }
    public decimal Rasid { get; set; }

    /// <summary>
    /// ══ نوعِ تیلِ همین رسید ═══════════════════════════════════════════════════
    ///
    /// گزارشِ صاحب ریپو (۱۴۰۵/۰۷/۰۶): «واحد ندارد که… تیلِ دیزل است یا پطرول.»
    ///
    /// ⚠️ ‎null‎ یعنی «خودکار» و پیش‌فرضِ همیشگی است: نوع از خودِ متنِ ردیف
    /// خوانده می‌شود (‎PostingService.DetectFuelType‎) — دقیقاً همان کاری که
    /// تا امروز می‌شد. پس هیچ ردیفِ کهنه‌ای جابه‌جا نمی‌شود و کسی که «دیزل» را
    /// داخلِ نام می‌نویسد همان نتیجهٔ قبلی را می‌گیرد.
    ///
    /// ⛔ پس ستونِ دیتابیس هم ‎NULL‎پذیر است، نه ‎DEFAULT 1‎: با پیش‌فرضِ
    /// «پطرول»، هر رسیدِ دیزلِ ثبت‌شده یک‌شبه پطرول می‌شد.
    /// </summary>
    public FuelType? Fuel { get; set; }

    /// <summary>پس از ثبتِ موفق، ردیف از صف برداشته می‌شود؛ این فقط نشانِ دیداری است.</summary>
    public bool Posted { get; set; }
}
