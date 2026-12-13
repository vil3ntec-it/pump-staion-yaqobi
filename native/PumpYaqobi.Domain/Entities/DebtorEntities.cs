using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Domain;

namespace PumpYaqobi.Domain.Entities;

/// <summary>پایهٔ همهٔ رکوردها — بندِ ۵: کلید، زمانِ ساخت/ویرایش و حذفِ نرم.</summary>
public abstract class EntityBase
{
    // Local edit state only. EF and serializers use the public mapped properties.
    internal EntityBase? EditOriginal;
    internal string? EditLedger;
    internal EntityBase CopyForEdit()
    {
        var copy = (EntityBase)MemberwiseClone();
        copy.EditOriginal = null;
        return copy;
    }

    public long Id { get; set; }
    public DateTime CreatedAt { get; set; } = AppClock.UtcNow;
    public DateTime UpdatedAt { get; set; } = AppClock.UtcNow;
    /// <summary>حذفِ نرم — رکوردِ مالی هیچ‌وقت واقعاً پاک نمی‌شود.</summary>
    public DateTime? DeletedAt { get; set; }
    public bool IsDeleted => DeletedAt.HasValue;

    /// <summary>
    /// ══ شناسهٔ این ردیف در همگام‌سازی (بندِ ۲۰٫۱) ═════════════════════════
    ///
    /// یک ULID که <b>کنارِ</b> <see cref="Id"/> می‌نشیند و جایش را
    /// نمی‌گیرد. <see cref="Id"/> شمارهٔ خودافزای همین کامپیوتر است و
    /// روی دو دستگاهِ آفلاین حتماً تصادم می‌کند؛ این یکی نمی‌کند، پس
    /// سرور و دستگاه‌های دیگر ردیف را با همین می‌شناسند.
    ///
    /// ⚠️ <b>چرا کلیدِ اصلی عوض نشد</b> و چرا این انحراف از متنِ بندِ ۲
    /// پرامپت عمدی است: <c>docs/SYNC-fa.md</c>، بخشِ «شناسه‌ها».
    ///
    /// ⚠️ <c>string?</c> است، نه <c>string</c>: ستون روی دیتابیسِ
    /// مشتریِ امروز با <c>ALTER TABLE … ADD COLUMN</c> اضافه می‌شود و
    /// ردیف‌های کهنه تا لحظهٔ پر شدن <c>NULL</c> دارند. با نوعِ
    /// غیرقابل‌تهی، EF همان‌جا سرِ اولین خواندن می‌شکست.
    /// </summary>
    public string? SyncUid { get; set; }
}

/// <summary>
/// قرض‌دار (یا شخصِ بی‌فاکتور). در HTML این‌ها DB.debtPersons و DB.noinvPersons
/// بودند — دو آرایهٔ جدا با ساختارِ یکسان؛ این‌جا یک موجودیت با یک تفکیک‌کننده.
/// </summary>
public class Debtor : EntityBase
{
    /// <summary>شناسهٔ نسخهٔ HTML (مثل «p1758…») — برای مهاجرت و کیو‌آرهای قدیمی.</summary>
    public string LegacyId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Phone { get; set; }
    /// <summary>«فیِ خرید» — فقط یادداشتِ دستی، در هیچ محاسبه‌ای نیست.</summary>
    public string? BuyFeeNote { get; set; }
    public bool IsNoInvoice { get; set; }

    /// <summary>
    /// ⛔ «بی‌هشدار» — حسابِ خودِ صاحبِ پمپ (۱۴۰۵/۰۷/۱۷): «من خودم صاحب پمپم… نمی‌خوام
    /// روی حسابم هشداری بیاد». هیچ هشداری (زنگِ داشبورد، توست، سرور، باتِ تلگرام،
    /// گوشیِ کارمند) از این قرض‌دار ساخته نمی‌شود و کارتش چراغ نمی‌زند.
    /// ⚠️ فقط هشدار — هیچ عدد، حال یا حسابی عوض نمی‌شود.
    /// </summary>
    public bool NoAlerts { get; set; }

    /// <summary>حسابِ اصلی — در HTML خودِ شیءِ شخص، حسابِ اصلی هم بود.</summary>
    public DebtAccount MainAccount { get; set; } = new();
    /// <summary>حساب‌های فرعی (person.subs). هر کدام دفترِ کاملاً مستقل.</summary>
    public List<DebtAccount> SubAccounts { get; set; } = new();

    /// <summary>حسابِ اصلی + همهٔ فرعی‌ها — ترتیب مثل HTML: اول اصلی.</summary>
    public IEnumerable<DebtAccount> AllAccounts()
    {
        yield return MainAccount;
        foreach (var s in SubAccounts) if (s is not null) yield return s;
    }
}

/// <summary>
/// یک «حساب» — اصلی یا فرعی. هر حساب واحدِ خودش (Mode)، فیصدیِ خودش و دو دفترِ
/// جدا دارد: ردیف‌های تیل و ردیف‌های پول.
/// </summary>
public class DebtAccount : EntityBase
{
    /// <summary>
    /// ⚠️ دو کلیدِ جدا، هر دو اختیاری — عمدی است:
    /// حسابِ اصلی با ‎MainOfDebtorId‎ به شخص وصل می‌شود و حساب‌های فرعی با
    /// ‎DebtorId‎. اگر هر دو یک کلید می‌بودند، ذخیرهٔ حسابِ اصلی کلیدِ خالی
    /// می‌داد و SQLite با «FOREIGN KEY constraint failed» رد می‌کرد.
    /// </summary>
    public long? DebtorId { get; set; }
    public long? MainOfDebtorId { get; set; }
    /// <summary>شناسهٔ فرعیِ نسخهٔ HTML («s1758…»). برای حسابِ اصلی خالی است.</summary>
    public string? LegacySubId { get; set; }
    public bool IsMain => string.IsNullOrEmpty(LegacySubId);
    public string? Name { get; set; }
    public string? Note { get; set; }

    /// <summary>
    /// شمارهٔ تماسِ همین حسابِ <b>فرعی</b> — و «فیِ خرید»ِ همان.
    ///
    /// ⛔ گزارشِ صاحب ریپو (۱۴۰۵/۰۷/۱۷): «حسابِ فرعی و اصلی هر دو یک شماره
    /// تماس دارند… نباید هیچ چیزی بینشان مشترک باشد.» پیش از این هر دو
    /// کادر روی خودِ شخص (<see cref="Debtor.Phone"/>) می‌نشستند.
    /// ⚠️ حسابِ <b>اصلی</b> همچنان از <see cref="Debtor.Phone"/> و
    /// <see cref="Debtor.BuyFeeNote"/> می‌خواند و این دو را خالی نگه
    /// می‌دارد — کارت، جست‌وجو و «قرض‌های کهنه» از آن‌جا می‌خوانند.
    /// </summary>
    public string? Phone { get; set; }
    public string? BuyFeeNote { get; set; }

    /// <summary>واحدِ همین حساب — مالِ حساب است نه مالِ شخص.</summary>
    public LedgerMode Mode { get; set; } = LedgerMode.Fuel;

    /// <summary>
    /// فیصدیِ پطرول و دیزل — کاملاً جدا از هم (قاعدهٔ صریحِ پروژه).
    /// null یعنی «برای این تیل فیصدی نیست».
    /// </summary>
    public decimal? PercentPetrol { get; set; }
    public decimal? PercentDiesel { get; set; }
    /// <summary>فیصدیِ مشترکِ نسخه‌های قدیمی — فقط برای سازگاریِ داده.</summary>
    public decimal? PercentLegacy { get; set; }

    /// <summary>
    /// رمزِ کیو‌آرِ زندهٔ همین حساب — اولین بار که کیو‌آرش ساخته می‌شود پر
    /// می‌شود و دیگر عوض نمی‌شود، چون روی کاغذِ چاپ‌شده‌ی مشتری است.
    /// خالی یعنی «کیو‌آری برای این حساب ساخته نشده» و منتشر هم نمی‌شود.
    /// (<see cref="AcctLive"/> در برنامه.)
    /// </summary>
    public string? QrKey { get; set; }

    /// <summary>
    /// «سپردهٔ پول» همین حساب — ‎acct.moneyDeposit‎ در نسخهٔ وب.
    ///
    /// ⚠️ عمداً در هیچ محاسبه‌ای نیست؛ در نسخهٔ وب هم نبود (فقط نوشته و
    /// نشان داده می‌شد). ولی مالِ **همین حساب** است، نه مالِ شخص — پس
    /// عوض کردنش روی حساب‌های دیگرِ همان شخص اثر ندارد.
    /// </summary>
    public decimal? MoneyDeposit { get; set; }

    /// <summary>
    /// «سقفِ قرض» همین حساب، به واحدِ همین حساب (لیتر یا افغانی) — null یعنی بی‌سقف.
    /// ⚠️ فقط هشدار است (۳.۱.۲۶۸): هیچ ردیفی رد نمی‌شود و هیچ عددی عوض نمی‌شود؛
    /// وقتی «الباقی» از آن گذشت، صفحه سرخ می‌گوید.
    /// </summary>
    public decimal? CreditLimit { get; set; }

    /// <summary>
    /// رسیدِ تیل و رسیدِ پول، هر کدام برای هر نوع سوخت جدا.
    ///
    /// ⚠️ این چهار عدد دیگر «منبع» نیستند — از امروز فقط **جمعِ دفترِ رسید**
    /// (<see cref="RasidLog"/>) در آن‌ها نگه داشته می‌شود، تا PDF، آرشیو،
    /// نمای انباشته و هشدارها که همه از این‌ها می‌خوانند، دست‌نخورده بمانند.
    /// هرگز مستقیم در آن‌ها ننویسید؛ <c>DebtCalculationService.PushRasid</c>
    /// و <c>RasidLogSync</c> تنها راهِ عوض کردنشان‌اند.
    /// </summary>
    public decimal RasidFuelPetrol { get; set; }
    public decimal RasidFuelDiesel { get; set; }
    public decimal RasidMoneyPetrol { get; set; }
    public decimal RasidMoneyDiesel { get; set; }

    /// <summary>
    /// ══ دفترِ رسیدهای سربرگ — تنها منبعِ داده ═══════════════════════════════
    ///
    /// خواستهٔ صریحِ صاحب ریپو: «سربرگ، جدول و جمع باید از یک Data Source
    /// بخوانند. وقتی در سربرگ رسیدی وارد می‌شود باید همان لحظه ردیفِ خودش را
    /// در جدول داشته باشد و برعکس.»
    ///
    /// سایت هم دقیقاً همین را دارد (<c>acct.rasidLog</c>، خطِ ۳۴۶۲۰ی
    /// <c>index.html</c>): هر چیزی که در سربرگ نوشته شود یک «رسیدِ تازه» است
    /// و در دفتر ثبت می‌شود؛ کادرِ سربرگ جمعِ همهٔ آن‌ها را نشان می‌دهد و هر
    /// رسید ردیفِ خودش را در جدول نگه می‌دارد. پیش از این یک عددِ تکی بود و
    /// رسیدِ تازه، قبلی را پاک می‌کرد.
    /// </summary>
    public List<RasidEntry> RasidLog { get; set; } = new();

    /// <summary>
    /// رسیدهای قدیمیِ این حساب یک‌بار به ردیفِ واقعی تبدیل شده‌اند؟
    ///
    /// ⚠️ این پرچم لازم است، نه یک تجمل: مهاجرت از روی «تفاوتِ عددِ حساب با
    /// جمعِ ردیف‌ها» کار می‌کند، و اگر بی‌پرچم هر بار اجرا شود، هر جایی که آن
    /// عدد به دلیلِ دیگری از ردیف‌ها جلو بیفتد (مثلاً برگرداندنِ تاییدِ یک
    /// فاکتورِ قدیمی) یک ردیفِ ساختگی می‌سازد. با پرچم، مهاجرت دقیقاً یک‌بار
    /// اتفاق می‌افتد و از آن پس چهار عددِ حساب فقط «کش» هستند.
    /// </summary>
    public bool ReceiptsMigrated { get; set; }

    /// <summary>دفترِ «واحد تیل».</summary>
    public List<DebtRow> FuelRows { get; set; } = new();
    /// <summary>دفترِ «واحد پول» — کاملاً جدا از بالایی.</summary>
    public List<DebtRow> MoneyRows { get; set; } = new();

    /// <summary>دفترِ فعال بر اساس واحدِ همین حساب (‎_acctRows‎ در HTML).</summary>
    public List<DebtRow> ActiveRows() => Mode.IsMoney() ? MoneyRows : FuelRows;
}

/// <summary>
/// ══ یک رسیدِ سربرگ ══════════════════════════════════════════════════════════
/// یک عددِ رسید که کاربر در سربرگِ حساب نوشته است. هر کدام مستقل‌اند: رسیدِ
/// تازه جای قبلی را نمی‌گیرد، ردیفِ خودش را در جدول دارد و با 🗑️ِ همان ردیف
/// پاک می‌شود.
///
/// <para>⚠️ در هیچ جمعی از ردیف‌های جدول شمرده نمی‌شود — دفترِ جداست. اثرش از
/// راهِ همان چهار عددِ <c>Rasid…</c>ی حساب دیده می‌شود که جمعِ همین دفترند.</para>
/// </summary>
public class RasidEntry : EntityBase
{
    public long AccountId { get; set; }

    /// <summary>در کدام دفتر نوشته شده: واحدِ تیل یا واحدِ پول.</summary>
    public LedgerMode Unit { get; set; } = LedgerMode.Fuel;

    /// <summary>مالِ کدام تیل است.</summary>
    public FuelType Fuel { get; set; } = FuelType.Petrol;

    public decimal Value { get; set; }

    /// <summary>تاریخِ شمسیِ روزی که نوشته شد.</summary>
    public string? DateShamsi { get; set; }

    /// <summary>
    /// اگر این رسید از تاییدِ یک فاکتور آمده باشد، شمارهٔ همان فاکتور.
    /// برگرداندنِ تایید دقیقاً همین رکورد را برمی‌دارد — نه کم کردنِ یک عدد
    /// از جمع، که با رسیدهای دستیِ کاربر قاطی می‌شد.
    /// </summary>
    [SyncParent(typeof(Invoice))]
    public long? InvoiceId { get; set; }

    public int SortIndex { get; set; }
}

/// <summary>
/// ══ ⛽ تیل چکنهٔ حواله — سهمیهٔ یک حواله در حسابِ یک قرض‌دار (۱۴۰۵/۰۷/۲۵) ══════
/// خواستهٔ صاحب ریپو: «یک بخشِ دولتی ۱۵۰ لیتر تیل گرفته و با حواله به یارو مثلاً
/// ۵۰ لیتر می‌دهد؛ یارو هر روز ۵ لیتر می‌برد تا تمام شود… می‌خواهم ببینم از هر
/// حواله چند برداشته شده و چقدر مانده.»
/// فقط <b>سقف</b> این‌جا نوشته می‌شود؛ برداشت‌ها از ردیف‌های همان حساب با همان شمارهٔ
/// حواله شمرده می‌شوند (ورق هم حواله را در ستونِ «حواله»ِ همان ردیف می‌نشاند)، پس
/// هیچ عددی دو جا نوشته نمی‌شود. هر حواله مالِ یک حساب است؛ حواله‌های هم‌شمارهٔ
/// حساب‌های دیگر به هم کاری ندارند.
/// </summary>
public class HawalaQuota : EntityBase
{
    public long AccountId { get; set; }

    /// <summary>شمارهٔ حواله — همان چیزی که در ستونِ «حواله»ِ ردیف‌ها نوشته می‌شود.</summary>
    public string Number { get; set; } = string.Empty;

    /// <summary>کلِ تیلِ این حواله (لیتر).</summary>
    public decimal Liters { get; set; }

    public string? Note { get; set; }

    /// <summary>تاریخِ شمسیِ ثبت.</summary>
    public string? DateShamsi { get; set; }

    public int SortIndex { get; set; }
}

/// <summary>یک ردیفِ جدولِ حساب.</summary>
public class DebtRow : EntityBase
{
    /// <summary>
    /// همان دلیلِ بالا: دفترِ تیل و دفترِ پول دو مجموعهٔ جدا هستند، پس هر کدام
    /// کلیدِ خودش را دارد. یکی از این دو پر است، نه هر دو.
    /// </summary>
    public long? FuelAccountId { get; set; }
    public long? MoneyAccountId { get; set; }
    public int SortIndex { get; set; }
    /// <summary>تاریخِ شمسی همان‌طور که کاربر نوشته (مثل «1405/6/14»).</summary>
    public string? DateShamsi { get; set; }
    /// <summary>کلیدِ عددیِ تاریخ برای مرتب‌سازی و ایندکس — سال×۱۰۰۰۰+ماه×۱۰۰+روز.</summary>
    public int DateKey { get; set; }
    public string? Name { get; set; }
    /// <summary>«حواله» — متن یا عدد، آزاد.</summary>
    public string? Hawala { get; set; }
    /// <summary>پلاکِ موتری که تیل برد — برای مشتریانِ شرکتی (۳.۱.۲۶۸). اختیاری، در هیچ حسابی نیست.</summary>
    public string? Plate { get; set; }
    public FuelType Fuel { get; set; } = FuelType.Petrol;
    /// <summary>لیترِ برده‌شده.</summary>
    public decimal Liters { get; set; }
    /// <summary>فیِ دستیِ همین ردیف. خالی یعنی بردگیِ پولی صفر است.</summary>
    public decimal? PricePerLiter { get; set; }
    /// <summary>بردگیِ پولی. در دفترِ پول دستی است؛ در دفترِ تیل از لیتر×فی می‌آید.</summary>
    public decimal Bardagi { get; set; }
    /// <summary>رسیدِ نقدی همین ردیف.</summary>
    public decimal Rasid { get; set; }
    /// <summary>رسیدِ تیلیِ همین ردیف.</summary>
    public decimal RasidFuel { get; set; }
    public decimal Albaqi { get; set; }
    /// <summary>این ردیف در دفترِ پول ثبت شده (r.byMoney در HTML).</summary>
    public bool ByMoney { get; set; }

    /// <summary>
    /// از کجا آمده: خالی یعنی دستیِ خودِ کاربر، «waraq» یعنی از ورقِ روزانه،
    /// «parcha» یعنی از «رسید پارچه‌ها»، «debtQuick» یعنی ورودِ سریعِ رسید.
    /// </summary>
    public string? Src { get; set; }

    /// <summary>
    /// کلیدِ یکتای همان منبع («parcha|pr123»). هر بار که همان منبع دوباره ثبت
    /// شود، ردیفِ قبلی به‌روز می‌شود — ردیفِ دوم ساخته نمی‌شود.
    /// </summary>
    public string? SrcKey { get; set; }

    /// <summary>
    /// ⛔ (۱۴۰۵/۰۷/۲۲) ‎SyncUid‎ِ همان تراکنشِ ورق که این ردیف را ساخت. ‎SrcKey‎ فقط
    /// <b>جای</b> ردیف در ورق است و با حذفِ ردیفی بالاتر به ردیفِ دیگری می‌رسد؛ این
    /// شناسه خودِ همان ثبت است، پس «این ردیف همانی است که به آرشیو رفت؟» از روی آن
    /// پرسیده می‌شود (‎WaraqPostingService.SameAsArchived‎). خالی ⇒ ردیفِ کهنه یا دستی.
    /// </summary>
    public string? SrcTxn { get; set; }

    /// <summary>
    /// اگر این ردیف را یک فاکتور ساخته باشد، شناسهٔ همان فاکتور.
    /// با برگشت یا حذفِ فاکتور، دقیقاً همین ردیف برداشته می‌شود — نه ردیفِ دیگری.
    /// </summary>
    [SyncParent(typeof(Invoice))]
    public long? InvoiceId { get; set; }
}

/// <summary>
/// ══ رسیدِ نقدیِ قرض‌دار ═══════════════════════════════════════════════════════
/// ‎DB.debtQuickReceipts‎ — پرداختِ نقدیِ مستقیم به حسابِ یک قرض‌دار، بی هیچ تیل.
///
/// این فقط «دفترچهٔ رسیدها»ست: خودِ اثرِ مالی همان لحظه به‌صورت یک ردیف در
/// حسابِ قرض‌دار می‌نشیند (با ‎SrcKey = "debtQuick|&lt;id&gt;"‎). پس این جدول
/// هیچ‌وقت در محاسبهٔ الباقی شمرده نمی‌شود — وگرنه هر رسید دو بار حساب می‌شد.
/// </summary>
public class DebtQuickReceipt : EntityBase
{
    /// <summary>شناسه‌ای که در ‎SrcKey‎ِ ردیفِ حساب می‌نشیند.</summary>
    public string LegacyId { get; set; } = string.Empty;
    public string? DateShamsi { get; set; }
    public int DateKey { get; set; }
    /// <summary>«1405/06» — برای منویِ ماه.</summary>
    public string? MonthKey { get; set; }
    /// <summary>نامِ قرض‌داری که رسید در حسابش نشست (نه متنی که کاربر تایپ کرد).</summary>
    public string? Account { get; set; }
    public string? Note { get; set; }

    /// <summary>
    /// ══ واحدِ رسید: پول یا تیل ═══════════════════════════════════════════════
    ///
    /// گزارشِ صاحب ریپو (۱۴۰۵/۰۷/۰۶): «مشکلِ اصلی این است که واحد ندارد — که
    /// رسید پول است یا تیلِ دیزل است یا پطرول.»
    ///
    /// حق داشت: تا امروز هر رسید بی‌چون‌وچرا «پول» شمرده می‌شد و کسی که تیل
    /// پس داده بود، مبلغش در ستونِ پول می‌نشست.
    ///
    /// ⚠️ ‎Money‎ پیش‌فرض است و عمدی — ردیف‌های کهنه همه پول بودند و باید
    /// همان بمانند. ستونِ تازهٔ دیتابیس هم با همین مقدار پر می‌شود.
    /// </summary>
    public LedgerMode Unit { get; set; } = LedgerMode.Money;

    /// <summary>با واحدِ «تیل»، مالِ کدام تیل است. با «پول» بی‌معنا و دست‌نخورده.</summary>
    public FuelType Fuel { get; set; } = FuelType.Petrol;

    /// <summary>با واحدِ «پول» مبلغِ افغانی است و با «تیل» مقدارِ لیتر.</summary>
    public decimal Amount { get; set; }

    /// <summary>کلیدِ ردیفی که این رسید در حسابِ قرض‌دار ساخته.</summary>
    public string SrcKey => "debtQuick|" + LegacyId;
}

/// <summary>
/// ══ یک جدولِ آرشیوشدهٔ حساب — ‎acct.tableHistory[]‎ی سایت ═══════════════════
///
/// دکمهٔ «جدول جدید» (‎newPersonTable()‎) جدولِ فعلی را عکس می‌گیرد، همین‌جا
/// می‌گذارد و جدولِ زنده را خالی می‌کند. پس این‌ها **عکسِ گذشته** هستند:
///
///   ⚠️ هرگز در هیچ جمعِ زنده‌ای شمرده نمی‌شوند. الباقی و سربرگِ حساب فقط از
///     ردیف‌های زندهٔ همان حساب می‌آید — درست مثل سایت، که در آن هم
///     ‎tableHistory‎ فقط برای دیدن است.
///
/// ردیف‌ها به‌صورت JSON نگه داشته می‌شوند، نه رکوردِ جدا: عکسِ گذشته نباید
/// با ویرایشِ حسابِ زنده تکان بخورد، و کلیدِ خارجی به ردیف‌های زنده دقیقاً
/// همان تکان را می‌داد. سایت هم ‎JSON.parse(JSON.stringify(rows))‎ می‌کند.
/// </summary>
public class DebtTableArchive : EntityBase
{
    /// <summary>حسابی که این جدول از آن آرشیو شده.</summary>
    [SyncParent(typeof(DebtAccount))]
    public long AccountId { get; set; }

    /// <summary>تاریخِ شمسیِ آرشیو شدن (‎h.createdAt‎).</summary>
    public string? CreatedShamsi { get; set; }

    /// <summary>واحدِ همان لحظه — ‎h.unitMode‎. عکس با واحدِ خودش می‌ماند.</summary>
    public bool IsMoney { get; set; }

    public decimal? PercentPetrol { get; set; }
    public decimal? PercentDiesel { get; set; }
    public decimal RasidFuelPetrol { get; set; }
    public decimal RasidFuelDiesel { get; set; }
    public decimal RasidMoneyPetrol { get; set; }
    public decimal RasidMoneyDiesel { get; set; }

    /// <summary>توضیحاتِ حساب در همان لحظه (‎h.note‎).</summary>
    public string? Note { get; set; }

    /// <summary>عکسِ ردیف‌ها — آرایهٔ JSONِ ‎DebtRow‎.</summary>
    public string RowsJson { get; set; } = "[]";

    /// <summary>شمارِ ردیف‌ها، تا فهرست بی باز کردنِ JSON هم عدد داشته باشد.</summary>
    public int RowCount { get; set; }
}
