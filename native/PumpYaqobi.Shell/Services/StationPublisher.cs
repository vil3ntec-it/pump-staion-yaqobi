using System.Security.Cryptography;
using System.Text.Json;
using PumpYaqobi.Domain;

namespace PumpYaqobi.App.Services;

/// <summary>یک پیامی که از گوشیِ کارمند/مشتری بالا آمده.</summary>
/// <param name="Id">شناسهٔ همان پیام روی سرور — برای پاک کردنش.</param>
/// <param name="Text">خودِ متن.</param>
/// <param name="From">نامِ فرستنده، اگر گفته باشد.</param>
/// <param name="Kind">نوعِ پیام — پیش‌فرض ‎note‎.</param>
/// <param name="At">زمانِ سرور (میلی‌ثانیهٔ یونیکس).</param>
public sealed record StationNote(string Id, string Text, string From, string Kind, long At);

/// <summary>
/// ══ انتشارِ زندهٔ برنامه روی سرورِ خانگی ═════════════════════════════════════
///
///     نیتیو ──set live──▶ پوشهٔ همین پمپ ──sub live──▶ اپِ کارمندان (گوشی)
///           ◀─sub inbox──                ◀─post inbox─ اندروید · آیفون
///
/// ══ چرا پوشهٔ اختصاصی و نه یک شاخهٔ مشترک ═══════════════════════════════════
///
/// تا امروز همه‌چیز روی ‎stations/&lt;کد&gt;-live‎ی دفترِ همه‌کارهٔ سرور می‌نشست، با
/// یک رمزِ مشترک. یعنی روزی که پمپِ دوم اضافه می‌شد، همان یک رمز دفترِ پمپِ
/// اول را هم باز می‌کرد. حالا سرور برای هر پمپ پوشه و رمزِ جدا می‌دهد و
/// مسیرها داخلِ همان پوشه‌اند: <see cref="LivePath"/> و <see cref="InboxPath"/>.
///
/// ⚠️ راهِ قدیمی برداشته نشده: سرورِ خانگی‌ای که هنوز به‌روز نشده فقط همان را
/// بلد است. <see cref="HomeSync"/> خودش اول درِ تازه را می‌زند و اگر نبود
/// درِ قدیمی را، و این‌جا فقط مسیر را با همان انتخاب هماهنگ می‌کنیم.
///
/// ══ «هر تغییری که در اپ می‌شود در ربات هم باشد» ═══════════════════════════
///
/// بی این‌که حتی یک خط به مسیرهای ذخیرهٔ برنامه اضافه شود: هر
/// <see cref="Interval"/> یک عکسِ تازه ساخته می‌شود و <b>فقط اگر با عکسِ قبلی
/// فرق داشته باشد</b> فرستاده می‌شود.
///
/// ⚠️ هیچ خطایی بیرون نمی‌دهد. سرورِ خانگی ممکن است خاموش باشد، اینترنت
/// نباشد، یا کاربر هنوز وارد نشده باشد — هیچ‌کدام نباید برنامه را بلرزاند.
/// </summary>
public sealed class StationPublisher : IAsyncDisposable
{
    /// <summary>
    /// کوتاه‌ترین فاصلهٔ دو انتشار. ⛔ از ۱۴۰۵/۰۷/۲۲ سه ثانیه، نه بیست — و حلقه با هر ذخیره
    /// بیدار می‌شود (‎SaveDebounce‎)، پس گوشیِ کارمند و صفحهٔ کیو‌آر تغییر را چند ثانیه‌ای
    /// می‌بینند. ⚠️ هزینه بالا نرفت: ترمزِ ‎Version‎ (دادهٔ عوض‌نشده ⇒ صفر کار) و سقفِ
    /// ۵٪ِ CPU (‎_nextBuildAt‎) هر دو سرِ جایشان‌اند.
    /// </summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2); // ⛔ ۳.۱.۲۶۶: «همه سریع‌تر» — بود ۳

    /// <summary>پس از ذخیره این‌قدر صبر — رگبارِ تایپ یک انتشار است، نه ده‌تا.</summary>
    public static readonly TimeSpan SaveDebounce = TimeSpan.FromMilliseconds(600); // بود ۱۵۰۰

    private readonly SemaphoreSlim _saved = new(0, 1);

    private void OnSaved()
    {
        try { if (_saved.CurrentCount == 0) _saved.Release(); }
        catch (SemaphoreFullException) { /* از پیش بیدار است */ }
        catch (ObjectDisposedException) { }
    }

    /// <summary>
    /// هر چند وقت یک‌بار **خودِ اتصال** سنجیده شود — جدا از انتشار.
    ///
    /// گزارشِ صاحب ریپو (۱۴۰۵/۰۶/۲۹): «سرور روشن است اما برنامه می‌گوید
    /// خاموش است.» چراغِ سربرگ از همین اتصال حرف می‌زند، پس اتصال باید
    /// زنده و **زودتر از بیست ثانیه** سنجیده شود.
    /// </summary>
    public static readonly TimeSpan LinkTick = TimeSpan.FromSeconds(5);

    /// <summary>
    /// هر چند وقت یک‌بار خودِ برنامه سراغِ <b>ابر</b> برود — جدا از سرورِ
    /// خانگی و جدا از انتشار.
    ///
    /// <para>
    /// ⛔ <b>باگی که «چرا وصل نمی‌شود» را می‌ساخت</b> (۱۴۰۵/۰۷/۰۱): تا امروز
    /// هیچ‌جای برنامه خودش به ابر وصل نمی‌شد. هر تماسِ ابری پشتِ
    /// <c>CloudDeviceToken</c> بود و آن توکن فقط وقتی می‌آمد که کاربر
    /// <b>صفحهٔ پروفایل را باز کند</b>. یعنی نصبی که حساب داشت ولی پروفایل
    /// را باز نکرده بود، تا ابد بند نمی‌شد: نه اشتراکش می‌آمد، نه مجوزش، و
    /// نه هیچ خبری از ابر می‌گرفت — و برنامه هم هیچ نمی‌گفت.
    /// </para>
    ///
    /// <para>
    /// ⚠️ شصت ثانیه، نه پنج: برخلافِ تیکِ سرورِ خانگی، این یکی واقعاً
    /// اینترنت می‌زند و <c>/api/pump/me</c> را می‌خواند.
    /// </para>
    /// </summary>
    public static readonly TimeSpan CloudTick = TimeSpan.FromSeconds(60);

    /// <summary>عکسِ زنده، داخلِ پوشهٔ اختصاصیِ همین پمپ.</summary>
    public const string LivePath = "live";

    /// <summary>راهِ برگشت: چیزی که گوشی‌ها بالا می‌فرستند.</summary>
    public const string InboxPath = "inbox";

    /// <summary>
    /// وقتی سرور پیدا نشد، هر بیست ثانیه دوباره نگردیم — هر تلاش یک پخشِ
    /// UDP و یک درخواستِ HTTP است و روی شبکهٔ خاموش فقط نویز می‌سازد.
    /// </summary>
    private static readonly TimeSpan EnrollRetry = TimeSpan.FromMinutes(5);

    /// <summary>
    /// ⚠️ ولی وقتی **وصل بودیم و قطع شد**، پنج دقیقه صبر کردن غلط است: آی‌پیِ
    /// خانگی با هر بار روشن شدنِ مودم عوض می‌شود و کاربر همان لحظه می‌بیند
    /// که «سرور روشن است و برنامه می‌گوید خاموش». پس در آن حال هر
    /// <see cref="EnrollRetryLost"/> دوباره دنبالِ سرور می‌گردیم.
    /// </summary>
    private static readonly TimeSpan EnrollRetryLost = TimeSpan.FromSeconds(30);

    /// <summary>یک بار وصل شده‌ایم؟ (برای تشخیصِ «قطع شد» از «هیچ‌وقت نبود»)</summary>
    private bool _everLinked;

    /// <summary>آخرین لحظه‌ای که واقعاً وصل بودیم — برای چراغ و راهنمایش.</summary>
    public DateTime? LastLinkedAt { get; private set; }

    private readonly AppHost _host;
    private readonly HomeSync _sync;
    private readonly Func<string> _stationCode;
    private CancellationTokenSource? _loop;
    private string _lastHash = "";
    private long _lastVersion = -1;

    /// <summary>
    /// ⛔ <b>ساختنِ عکس دست‌بالا پنج درصدِ یک هسته</b>: پس از هر ساختن، دستِ‌کم
    /// بیست برابرِ همان زمان صبر. سنجهٔ ده‌ساله (۱۴۰۵/۰۷/۱۴): ساختنِ عکس ۳٫۴
    /// ثانیه بود و با هر ذخیره‌ای هر بیست ثانیه یک بار — هفده درصدِ یک هسته تا
    /// وقتی کاربر کار می‌کند («کامپیوتر داغ»). دفترِ کوچک همان بیست ثانیه
    /// می‌ماند؛ دفترِ ده‌ساله هر یک دقیقه و خرده‌ای. ⚠️ هشدارها از این راه
    /// نمی‌روند (‎AlertTickAsync‎، هر پنج ثانیه)، پس خبرِ «تمام شد» دیر نمی‌رسد.
    /// </summary>
    private DateTime _nextBuildAt = DateTime.MinValue;
    private DateTime _lastEnrollTry = DateTime.MinValue;
    private DateTime _lastRepairTry = DateTime.MinValue;
    private bool _inboxWatched;

    /// <summary>پیام‌هایی که از سرور دیده‌ایم — تا یک پیام دو بار خبر ندهد.</summary>
    private readonly HashSet<string> _seenNotes = new(StringComparer.Ordinal);

    public StationPublisher(AppHost host, HomeSync sync, Func<string> stationCode)
    {
        _host = host; _sync = sync; _stationCode = stationCode;
        CloudLink.LicenseChanged += OnLicenseChanged;
    }

    /// <summary>
    /// اشتراکِ این پمپ عوض شد (مثلاً کدِ بی‌اینترنت همین حالا روی سرورِ حساب نشست) ⇒
    /// حساب‌های کیو‌آردار که سرور ردشان کرده بود، همان دورِ بعد بروند — نه پس از ویرایشِ بعدی.
    /// ⚡ فقط وقتی ردی در کار بوده؛ وگرنه هیچ کاری.
    /// </summary>
    private void OnLicenseChanged()
    {
        if (_accts.CloudRefused == 0 && !_cloudLiveRefused) return;
        _accts.ForgetCloud();
        _cloudLiveRefused = false;
        _cloudLiveHash = "";
        _lastAcctHash = "";
        _lastVersion = -1;
    }

    private bool _cloudLiveRefused;

    /// <summary>پیامی از گوشی رسید.</summary>
    public event Action<StationNote>? NoteArrived;

    /// <summary>از کدام در وصل‌ایم — برای صفحهٔ تنظیمات.</summary>
    public HomeSyncMode Mode => _sync.Mode;

    /// <summary>سروری تنظیم شده است؟ — چراغِ سربرگ از این می‌پرسد.</summary>
    public bool Configured => _sync.Configured;

    /// <summary>همین حالا وصل‌ایم؟ — چراغِ سربرگ از این می‌پرسد.</summary>
    public bool Connected => _sync.Connected;

    /// <summary>‎stations/&lt;کد&gt;-live‎ — مسیرِ سرورهای به‌روزنشده.</summary>
    public static string PathOf(string? stationCode)
    {
        //  ⛔ کدِ خالی مسیری نمی‌سازد — نه ‎pump1‎ی مشترکِ دیروز. ‎HomeLink‎
        //  خالی نمی‌دهد، پس این فقط جلوی نوشتن روی پوشهٔ دیگری را می‌گیرد.
        var code = (stationCode ?? "").Trim();
        return code.Length == 0 ? "" : "stations/" + code + "-live";
    }

    /// <summary>عکسِ همین لحظه، بی فرستادن — برای آزمون و برای دکمهٔ دستی.</summary>
    public Task<Dictionary<string, object?>> SnapshotAsync(CancellationToken ct = default)
        => StationSnapshot.BuildAsync(_host, ct);

    /// <summary>
    /// یک‌بار منتشر کن. ‎force‎ی خالی یعنی «فقط اگر چیزی عوض شده».
    /// خروجی: آیا واقعاً چیزی رفت.
    /// </summary>
    public async Task<bool> PublishOnceAsync(bool force = false, CancellationToken ct = default)
    {
        //  ⛔ بی خدماتِ سرور هیچ عکسی (مخزن، قرض‌دار) از این کامپیوتر بیرون نمی‌رود
        if (Entitlements.PlanDenies(Entitlements.Online)) return false;
        try
        {
            // ══ قفلِ اشتراک ═══════════════════════════════════════════════
            //  عکسِ زندهٔ پمپ فقط یک مشتری دارد: اپِ کارمندان و ربات. پس بی
            //  اشتراک ساخته و فرستاده نمی‌شود — و کیو‌آرِ حساب‌ها هم قفلِ
            //  خودش را دارد. بی این دو، هیچ‌کدام واقعاً قفل نبودند.
            //
            //  ⚠️ «باز» بودن با ارفاق سنجیده می‌شود (‎Entitlements‎)، پس یک
            //  روزِ بی‌اینترنت گوشیِ کارمندِ مشتریِ پول‌داده را خاموش نمی‌کند.
            var karOk = Entitlements.Allows(Entitlements.Kar);
            var qrOk = Entitlements.Allows(Entitlements.QrLive);

            //  ⚠️ خبرها (هشدارِ قرض‌دار و مخزن) دیگر از این عکس نمی‌روند و پشتِ
            //  اشتراک هم نیستند: حلقه هر پنج ثانیه با `AlertTickAsync` می‌فرستدشان
            //  — ارزان‌تر (بی ساختنِ عکسِ کامل) و زودتر (نه هر بیست ثانیه).
            if (!karOk && !qrOk) return false;

            var ready = karOk && await ReadyAsync(force, ct);

            // ⚠️ بی سرورِ خانگی و بی ابر، عکس گرفتن فقط CPU می‌سوزاند.
            var cloudOn = CloudActivated;
            if (!ready && !cloudOn) return false;

            // ⚠️ و بی تغییر هم: با پنج سال داده، ساختنِ عکس یک ثانیه است و هر
            // بیست ثانیه یک‌بار یعنی پنج درصدِ CPU برای همیشه («کامپیوتر داغ»).
            // شمارهٔ نسخهٔ داده می‌گوید از دورِ قبل چیزی ذخیره شده یا نه.
            var version = PumpYaqobi.Persistence.PumpDbContext.Version;
            if (!force && version == _lastVersion && _accts.Pending == 0 && !_cloudLivePending && !(qrOk && AcctLive.HasFresh)) return false;
            if (!force && AppClock.Mono < _nextBuildAt) return false;

            var built = System.Diagnostics.Stopwatch.StartNew();
            var dataChanged = version != _lastVersion;
            var snap = ready ? await StationSnapshot.BuildAsync(_host, ct)
                             : await StationSnapshot.BuildCloudAsync(_host, ct);
            _nextBuildAt = AppClock.Mono + built.Elapsed * 19;
            _lastVersion = version;

            // ⚠️ ‎seq‎ هر بار عوض می‌شود، پس در محکِ «چیزی عوض شده؟» نمی‌آید —
            // وگرنه هر بیست ثانیه یک‌بار کلِ داده بیخود فرستاده می‌شد.
            var hash = HashOf(snap);
            var went = false;

            if (ready && (force || hash != _lastHash))
            {
                var path = _sync.Mode == HomeSyncMode.Station ? LivePath : PathOf(_stationCode());
                if (path.Length > 0 && await _sync.SetAsync(path, OwnerSeal.ForPhones(snap, _host.Auth.AdminPasswordHash()), ct))
                {
                    _lastHash = hash;
                    went = true;

                    //  ⚠️ نشانیِ سرورِ خانگی را هم به ابر بسپار — همان چیزی که
                    //  اپِ کارمند را از پرسیدنِ آدرس بی‌نیاز می‌کند. آی‌پیِ خانگی
                    //  با هر بار روشن شدنِ مودم عوض می‌شود، پس باید تکرار شود؛
                    //  ولی نه هر بیست ثانیه، که بی‌جهت به سرور فشار بیاورد.
                    _ = PublishHomeToCloudAsync(ct);
                }
            }

            //  ⛔ عکسِ زنده روی سرورِ حساب هم (۱۴۰۵/۰۷/۱۴) — گوشیِ کارمند با کدِ
            //  هشت‌رقمی **بیرون از شبکهٔ پمپ** هم برنامه را می‌بیند. تا امروز
            //  این فایل هیچ‌وقت نوشته نمی‌شد (سنجهٔ `check-kar-live` روی پشتهٔ
            //  واقعی گرفتش): `/api/pump/public/live` همیشه «هنوز چیزی نفرستاده»
            //  می‌گفت و گوشیِ بیرون از پمپ هیچ نمی‌دید.
            //  ⚠️ فقط وقتی عکس عوض شده، و دست‌بالا هر `CloudLiveGap` یک بار؛
            //  نرسید ⇒ دورِ بعد دوباره (ترمزِ `Version` جلویش را نمی‌گیرد).
            if (karOk && cloudOn && (force || hash != _cloudLiveHash)
                && AppClock.Mono - _cloudLiveAt >= CloudLiveGap)
            {
                _cloudLiveAt = AppClock.Mono;
                var file = AppSettings.Load();
                var link = new CloudLink(file, () => { file.Save(); return Task.CompletedTask; });
                //  ⛔ نسخهٔ سرورِ حساب زیرِ سقفِ خودِ سرور بریده می‌شود — شرحش بالای
                //  ‎StationSnapshot.ForCloud‎. عکسِ سرورِ خانگی کامل می‌ماند.
                //  ⛔ بخشِ مالی فقط رمزشده (‎OwnerSeal‎) — همان قاعدهٔ سرورِ خانگی.
                var put = await link.PutFileAsync(CloudLiveFile,
                    OwnerSeal.ForPhones(StationSnapshot.ForCloud(snap), _host.Auth.AdminPasswordHash()), ct);
                if (put.Ok) { _cloudLiveHash = hash; _cloudLivePending = false; _cloudLiveRefused = false; }
                if (put.Code is "subscription_required" or "plan_no_services") _cloudLiveRefused = true;
                //  اشتراک تمام شده یا فایل بیش از حد بزرگ است ⇒ تا عکس عوض نشده دوباره نزن
                //  ⚠️ «بیش از حد بزرگ» دو کد دارد: سقفِ فایل (‎too_large‎) و سقفِ بدنهٔ
                //  درخواست (‎body_too_large‎) — هر دو یعنی «تا عکس عوض نشده نزن».
                else _cloudLivePending = put.Code is not ("subscription_required" or "too_large" or "body_too_large");
                went |= put.Ok;
            }
            else if (karOk && cloudOn && hash != _cloudLiveHash) _cloudLivePending = true;

            // کیو‌آرِ زنده: حساب‌های کیو‌آردار، فقط وقتی چیزی عوض شده — یا
            // دورِ پیش یکی‌شان نرفته و هنوز طلبکار است.
            if (qrOk && (AcctLive.TakeFresh() || force || hash != _lastAcctHash || _accts.Pending > 0
                         || (!ready && dataChanged)))
            {
                _lastAcctHash = hash;
                await PublishAccountsAsync(ready, ct);
            }

            return went;
        }
        catch (OperationCanceledException) { throw; }
        catch { return false; }
    }

    /// <summary>نامِ فایلِ عکسِ زنده روی سرورِ حساب — همان که `/api/pump/public/live` می‌خواند.</summary>
    public const string CloudLiveFile = "live.json";

    /// <summary>
    /// عکسِ عوض‌شده دست‌بالا هر این‌قدر یک بار به سرورِ حساب می‌رود. ⛔ پانزده ثانیه از
    /// ۱۴۰۵/۰۷/۲۲ (بود شصت) — «اطلاعات در لحظه»؛ عکسِ عوض‌نشده اصلاً نمی‌رود.
    /// </summary>
    public static readonly TimeSpan CloudLiveGap = TimeSpan.FromSeconds(5); // ⛔ ۳.۱.۲۶۶: بود ۱۵

    private string _cloudLiveHash = "";
    private DateTime _cloudLiveAt = DateTime.MinValue;
    private bool _cloudLivePending;

    /// <summary>انتشارِ حساب‌های کیو‌آردار — به هر دو مقصد (<see cref="AcctLive"/>).</summary>
    private readonly AcctLivePublisher _accts = new();
    private string _lastAcctHash = "";

    /// <summary>آیا برنامه با کدِ شش‌رقمی به ابر وصل شده — بی این، فایلی به ابر نمی‌رود.</summary>
    private static bool CloudActivated => !string.IsNullOrWhiteSpace(AppSettings.Load().CloudDeviceToken);

    /// <summary>حساب‌های کیو‌آردار در این دور — برای آزمون و گزارشِ صفحهٔ تنظیمات.</summary>
    public int LastAccountsSent => _accts.LastSent;

    /// <summary>خبرهای این پمپ روی ابر — فقط برای سرورِ کهنه‌ای که «حالِ زنده» را نمی‌شناسد.</summary>
    private readonly CloudEvents _events = new();

    /// <summary>خبرهایی که آخرین بار از راهِ قدیمی به ابر رفت — برای سنجه‌ها.</summary>
    public int LastEventsSent => _events.LastSent;

    // ══ هشدارها ⇒ میرزا، سرور و بات ══════════════════════════════════════
    //
    //  گزارشِ صاحب ریپو (۱۴۰۵/۰۷/۱۴): «بزار برنامه به سرور و بات بگه و
    //  سرور به بات دستور بده و بات هم لایو آپدیت توی گروه بره، درجا.»
    //
    //  هر پنج ثانیه (همان تیکِ اتصال): `AlertWatch` با ترمزِ `Version`
    //  می‌سنجد چیزی عوض شده یا نه (نه ⇒ صفر دستورِ دیتابیس)، و اگر فهرستِ
    //  هشدارها عوض شده باشد همان لحظه **کلِ** فهرست به سرور می‌رود. سرور
    //  خودش باز و بسته شدن را می‌سنجد، پس بستن و باز کردنِ برنامه همان
    //  هشدارها را دوباره «تازه» نمی‌کند.

    /// <summary>بی تغییر هم، هر این‌قدر یک بار — تا سرور بداند برنامه روشن است.</summary>
    public static readonly TimeSpan StateHeartbeat = TimeSpan.FromMinutes(10);

    /// <summary>خلاصهٔ قرض‌داران (برای جست‌وجوی بات) دست‌بالا هر این‌قدر یک بار.</summary>
    public static readonly TimeSpan DebtorsGap = TimeSpan.FromSeconds(30); // ⛔ ۳.۱.۲۶۶: بود ۹۰

    private string _pushedAlerts = "\u0001";
    private DateTime _lastStatePush = DateTime.MinValue;
    private DateTime _lastDebtorsPush = DateTime.MinValue;
    private long _debtorsRevision = -1;
    private string _pushedOwe = "";
    private long _oweVersion = -1;
    private DateTime _lastOweCheck = DateTime.MinValue;
    private DateTime _stateRetryAt = DateTime.MinValue;
    private DateTime _stateUnsupportedAt = DateTime.MinValue;
    private string _stateStation = "";

    /// <summary>حالِ زنده‌ای که آخرین بار واقعاً به سرور رسید — برای سنجه‌ها.</summary>
    public int LastStateAlerts { get; private set; } = -1;

    /// <summary>یک تیکِ هشدار: سنجیدن (ارزان) و اگر لازم بود، فرستادن.</summary>
    private async Task AlertTickAsync(CancellationToken ct)
    {
        var watch = _host.LiveAlerts;
        try { await watch.CheckAsync(_host, false, ct); }
        catch (OperationCanceledException) { throw; }
        catch { /* دفتر در دسترس نیست — دورِ بعد */ }
        if (!watch.Ready) return;
        await PushStateAsync(watch, ct);
    }

    /// <summary>
    /// حالِ زنده ⇒ سرورِ حساب. هیچ‌وقت استثنا بیرون نمی‌دهد جز لغو.
    /// خروجی: آیا واقعاً رفت.
    /// </summary>
    internal async Task<bool> PushStateAsync(AlertWatch watch, CancellationToken ct)
    {
        try
        {
            var file = AppSettings.Load();
            if (string.IsNullOrWhiteSpace(file.CloudDeviceToken)) return false;   // هنوز به پمپی بند نیست
            //  ⛔ حالِ مخزن و قرض‌دار فقط با خدماتِ سرور (سرور هم ‎plan_no_services‎ می‌دهد)
            if (Entitlements.PlanDenies(Entitlements.Online)) return false;
            var now = AppClock.Mono;
            if (now < _stateRetryAt) return false;

            //  پمپِ دیگر (جابه‌جاییِ حساب) ⇒ همه‌چیز از نو
            var station = file.CloudStationId ?? "";
            if (!string.Equals(station, _stateStation, StringComparison.Ordinal))
            {
                _stateStation = station;
                _pushedAlerts = "\u0001";
                _lastStatePush = DateTime.MinValue;
                _debtorsRevision = -1;
                _pushedOwe = "";
                _oweVersion = -1;
                _events.Reset();
            }

            var alerts = watch.Current;
            var hash = string.Join("|", alerts.Select(a => a.Key).OrderBy(k => k, StringComparer.Ordinal));
            var changed = hash != _pushedAlerts;
            var beat = now - _lastStatePush >= StateHeartbeat;
            //  ⚠️ جست‌وجوی بات مالِ «اپِ کارمندان و ربات» است (`kar`)؛ هشدار پشتِ اشتراک نیست
            var withDebtors = Entitlements.Allows(Entitlements.Kar)
                              && watch.Revision != _debtorsRevision
                              && now - _lastDebtorsPush >= DebtorsGap;
            //  بدهیِ پمپ به شرکت‌ها — برای «اعلامیه»ی بات. ترمزِ Version و
            //  همان فاصلهٔ خلاصهٔ قرض‌داران؛ فقط وقتی عوض شد می‌رود.
            List<object>? owe = null;
            string oweHash = _pushedOwe;
            var version = PumpYaqobi.Persistence.PumpDbContext.Version;
            if (version != _oweVersion && now - _lastOweCheck >= DebtorsGap)
            {
                _lastOweCheck = now;
                try
                {
                    owe = await StationSnapshot.OweAsync(_host, ct);
                    oweHash = System.Text.Json.JsonSerializer.Serialize(owe);
                    _oweVersion = version;
                }
                catch (OperationCanceledException) { throw; }
                catch { owe = null; }
            }
            var withOwe = owe is not null && oweHash != _pushedOwe;
            if (!changed && !beat && !withDebtors && !withOwe) return false;

            var cloud = new CloudLink(file, () => { file.Save(); return Task.CompletedTask; });

            //  سرورِ کهنه: همان راهِ قدیمی (فقط هشدارهای تازه) — ساعتی یک بار دوباره می‌پرسیم
            if (now - _stateUnsupportedAt < TimeSpan.FromHours(1))
            {
                if (changed) { await _events.PublishAsync(cloud, AsSnapshot(alerts), ct); _pushedAlerts = hash; }
                return false;
            }

            var revision = watch.Revision;
            var res = await cloud.SendStateAsync(
                alerts.Select(a => (object)new { k = a.Key, n = a.Name, f = a.Fuel, s = a.State, t = a.Text, a = a.Action }),
                watch.Tank,
                withDebtors ? Compact(watch.Debtors) : null, ct,
                withOwe ? owe : null);
            if (res.Ok)
            {
                _pushedAlerts = hash;
                if (withOwe) _pushedOwe = oweHash;
                _lastStatePush = now;
                LastStateAlerts = alerts.Count;
                if (withDebtors) { _debtorsRevision = revision; _lastDebtorsPush = now; }
                return true;
            }
            if (res.Code == "not_found")
            {
                _stateUnsupportedAt = now;
                if (changed) { await _events.PublishAsync(cloud, AsSnapshot(alerts), ct); _pushedAlerts = hash; }
            }
            else
            {
                //  نرسید (اینترنت، سرورِ خاموش) ⇒ نیم دقیقه بعد، نه هر پنج ثانیه
                _stateRetryAt = now + TimeSpan.FromSeconds(30);
            }
            return false;
        }
        catch (OperationCanceledException) { throw; }
        catch { return false; }
    }

    /// <summary>همان شکلِ <see cref="StationSnapshot.Alerts"/> — برای راهِ قدیمیِ <see cref="CloudEvents"/>.</summary>
    private static List<object?> AsSnapshot(IReadOnlyList<AlertItem> alerts) =>
        alerts.Select(a => (object?)new Dictionary<string, object?>
        {
            ["k"] = a.Key, ["n"] = a.Name, ["f"] = a.Fuel, ["s"] = a.State, ["t"] = a.Text, ["a"] = a.Action,
        }).ToList();

    /// <summary>خلاصهٔ هر قرض‌دار برای بات: نام، حالِ سه دفتر و الباقی — بی جدول.</summary>
    internal static IEnumerable<object> Compact(List<object?> people)
    {
        foreach (var p in people)
        {
            if (p is not Dictionary<string, object?> d) continue;
            string S(string k) => d.TryGetValue(k, out var v) ? v as string ?? "" : "";
            var bal = d.TryGetValue("bal", out var b) ? b as Dictionary<string, object?> : null;
            double N(string k) => bal is not null && bal.TryGetValue(k, out var v) && v is double x ? x : 0;
            yield return new
            {
                n = S("name"),
                sp = S("stP"), sd = S("stD"), sm = S("stM"),
                p = N("petrol"), d = N("diesel"), m = N("money"),
            };
        }
    }

    /// <summary>
    /// ── چرا این از انتشارِ اصلی جداست ──────────────────────────────────
    /// مشتری روی اینترنت است، نه در شبکهٔ پمپ؛ پس مقصدِ اصلی‌اش **ابر** است
    /// و باید حتی وقتی سرورِ خانگی خاموش است برود. مقصدِ خانگی فقط وقتی هست
    /// که درِ تازه (پوشهٔ همین پمپ) باز باشد: درِ قدیمی شاخهٔ ‎acct‎ ندارد.
    /// </summary>
    private async Task PublishAccountsAsync(bool homeReady, CancellationToken ct)
    {
        try
        {
            var items = await AcctLive.CollectAsync(_host, ct);
            if (items.Count == 0 && _accts.Pending == 0) return;

            Func<string, object, CancellationToken, Task<bool>>? home =
                homeReady && _sync.Mode == HomeSyncMode.Station
                    ? (p, v, c) => _sync.SetAsync(p, v, c)
                    : null;

            Func<string, object, CancellationToken, Task<AcctLivePublisher.CloudPut>>? cloud = null;
            var file = AppSettings.Load();
            if (!string.IsNullOrWhiteSpace(file.CloudDeviceToken))
            {
                var link = new CloudLink(file, () => { file.Save(); return Task.CompletedTask; });
                cloud = async (p, v, c) =>
                {
                    var put = await link.PutFileAsync(p, v, c);
                    //  ⛔ ردِ صریحِ سرور (پمپ خدماتِ سرور ندارد) طلبکار نیست — وگرنه ترمزِ
                    //  ‎Version‎ هیچ‌وقت نمی‌گرفت و عکسِ کامل تا ابد از نو ساخته می‌شد. با
                    //  عوض شدنِ اشتراک (‎CloudLink.LicenseChanged‎) دوباره می‌رود.
                    return put.Ok ? AcctLivePublisher.CloudPut.Sent
                        : put.Code is "subscription_required" or "plan_no_services"
                            ? AcctLivePublisher.CloudPut.Refused
                            : AcctLivePublisher.CloudPut.Failed;
                };
            }

            await _accts.PublishCodedAsync(items, home, cloud, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch { _lastAcctHash = ""; _lastVersion = -1; } // Retry a failed collection even without another edit.
    }

    /// <summary>آخرین باری که نشانی به ابر رفت — تا هر بیست ثانیه نرود.</summary>
    private DateTime _lastHomePush = DateTime.MinValue;

    /// <summary>
    /// سپردنِ نشانی و رمزِ فقط‌خواندنیِ سرورِ خانگی به ابر.
    ///
    /// ── چرا ────────────────────────────────────────────────────────────
    /// اپِ کارمند دیگر آدرس نمی‌پرسد: با گوگل وارد می‌شود و نشانی را از ابر
    /// می‌گیرد. ولی ابر فقط وقتی می‌داند که همین‌جا گفته باشیم.
    ///
    /// ⚠️ هیچ‌وقت جلوی انتشارِ اصلی را نمی‌گیرد: اگر اینترنت نباشد یا
    /// برنامه هنوز فعال نشده باشد، بی‌صدا رد می‌شود. دفترِ پمپ روی سرورِ
    /// خانگی کارِ خودش را می‌کند.
    /// </summary>
    private async Task PublishHomeToCloudAsync(CancellationToken ct)
    {
        try
        {
            if ((AppClock.Mono - _lastHomePush) < TimeSpan.FromMinutes(10)) return;

            var file = AppSettings.Load();
            if (string.IsNullOrWhiteSpace(file.CloudDeviceToken)) return;   // هنوز فعال نشده

            //  ⛔ نشانیِ گوشی‌ها، نه ‎127.0.0.1‎ی خودِ این کامپیوتر
            var url = HomeLink.ShareUrl(_host);
            if (string.IsNullOrWhiteSpace(url)) return;

            _lastHomePush = AppClock.Mono;
            var cloud = new CloudLink(file, () => { file.Save(); return Task.CompletedTask; });
            await cloud.PublishHomeAsync(url, HomeLink.ReadKey(_host), ct, HomeLink.StationCode(_host));
        }
        catch (OperationCanceledException) { throw; }
        catch { /* ابر نرسید — کارِ پمپ نباید بایستد */ }
    }

    /// <summary>
    /// «نشانی و رمز داریم و وصل‌ایم؟» — و اگر نه، خودش درستش می‌کند.
    ///
    /// این همان «اگر آدرس نداشت، برایش بساز» است: تا سرور پیدا نشود چیزی
    /// منتشر نمی‌شود، و کاربر هم هیچ‌وقت آدرسی تایپ نمی‌کند.
    /// </summary>
    private async Task<bool> ReadyAsync(bool force, CancellationToken ct)
    {
        //  ⛔ پوشهٔ فعلی مالِ این حساب نیست (‎pump1‎ی کهنه، یا کدِ حسابِ دیگر)
        //  ⇒ پوشهٔ خودِ همین حساب را بگیر (۱۴۰۵/۰۷/۱۳). تا ثبتِ تازه ننشسته،
        //  اتصالِ فعلی دست نمی‌خورد؛ و با همان ترمزِ ثبتِ همیشگی، نه هر ۵ ثانیه.
        if (StationLink.NeedsMove(AppSettings.Load())
            && (force || AppClock.Mono - _lastEnrollTry >= EnrollRetryLost))
        {
            _lastEnrollTry = AppClock.Mono;
            var moved = await StationLink.EnsureAsync(_host, ct: ct);
            if (moved.Ok && !StationLink.NeedsMove(AppSettings.Load()))
            {
                //  پوشهٔ تازه خالی است ⇒ همه‌چیز از نو برود
                await _sync.DropAsync();
                _inboxWatched = false;
                _lastHash = "";
                _lastVersion = -1;
                _lastAcctHash = "";
                _accts.ForgetHome();
                //  و سرورِ حساب همان لحظه پوشهٔ تازه را بداند — نه ده دقیقهٔ بعد
                _lastHomePush = DateTime.MinValue;
            }
        }

        if (!_sync.Configured || _sync.Mode == HomeSyncMode.None)
        {
            // روی سرورِ خاموش، هر بیست ثانیه نگردیم — ولی اگر یک بار وصل
            // بوده‌ایم و قطع شده، زود دوباره بگرد (آی‌پی عوض شده باشد).
            var wait = _everLinked ? EnrollRetryLost : EnrollRetry;
            var due = AppClock.Mono - _lastEnrollTry >= wait;
            if (force || due)
            {
                _lastEnrollTry = AppClock.Mono;
                await StationLink.EnsureAsync(_host, ct: ct);
            }
            else if (!_sync.Configured)
            {
                return false;
            }
        }

        if (!await _sync.ConnectAsync(ct))
        {
            //  ⛔ **نشانیِ ذخیره‌شده دیگر جواب نمی‌دهد ⇒ دوباره بگرد** (۱۴۰۵/۰۷/۱۳).
            //  تا امروز `EnsureAsync` با «نشانی و رمز داریم» همان‌جا برمی‌گشت، پس
            //  نشانی‌ای که یک بار مُرد (آی‌پیِ تازهٔ مودم، یا نشانیِ کارتِ شبکهٔ
            //  سروری که فقط روی ‎127.0.0.1‎ گوش می‌داد) برای همیشه می‌ماند و چراغ
            //  هیچ‌وقت سبز نمی‌شد. حالا با `force` دوباره ثبت می‌شود، و اگر آن
            //  نشانی نرسید، کشفِ خودکار سرورِ رسیدنی را پیدا می‌کند — با همان رمز.
            if (!_sync.Configured || !(force || AppClock.Mono - _lastRepairTry >= EnrollRetryLost))
                return false;
            _lastRepairTry = AppClock.Mono;
            var before = HomeLink.Url(_host);
            var repaired = await StationLink.EnsureAsync(_host, force: true, ct: ct);
            if (!repaired.Ok) return false;
            await _sync.DropAsync();
            _inboxWatched = false;
            if (!string.Equals(before, HomeLink.Url(_host), StringComparison.OrdinalIgnoreCase)) _lastHomePush = DateTime.MinValue;
            if (!await _sync.ConnectAsync(ct)) return false;
        }
        _everLinked = true;
        LastLinkedAt = AppClock.Now;
        await WatchInboxAsync(ct);
        return true;
    }

    /// <summary>
    /// «فقط وصل بمان» — بی ساختنِ عکس و بی هیچ دستورِ دیتابیس.
    ///
    /// ⚠️ **قفلِ اشتراک روی عکسِ زنده است، نه روی خودِ اتصال.** پیش از این،
    /// برنامهٔ بی‌اشتراک در نخستین خطِ <see cref="PublishOnceAsync"/> برمی‌گشت
    /// و هیچ‌وقت به سرورِ خانگی وصل نمی‌شد — پس چراغِ سربرگ «سرور جواب
    /// نمی‌دهد» می‌گفت در حالی که سرور روشن بود. حالا اتصال همیشه برقرار
    /// می‌ماند (که رایگان است) و آن‌چه قفل می‌شود همان انتشارِ عکس است.
    /// </summary>
    public async Task<bool> KeepLinkAsync(bool force = false, CancellationToken ct = default)
    {
        //  ⛔ پلنی که خدماتِ سرور ندارد (استاندارد، دائمیِ بی‌تمدید) اصلاً به سرورِ
        //  خانگی وصل نمی‌شود — ‎Entitlements.Online‎ (۱۴۰۵/۰۷/۲۰).
        if (Entitlements.PlanDenies(Entitlements.Online)) return false;
        try { return await ReadyAsync(force, ct); }
        catch { return false; }
    }

    /// <summary>
    /// گوش دادن به صندوقِ ورودی — یک‌بار، و <see cref="HomeSync"/> خودش با هر
    /// قطعیِ شبکه از نو می‌گیردش.
    /// </summary>
    private async Task WatchInboxAsync(CancellationToken ct)
    {
        if (_inboxWatched || _sync.Mode != HomeSyncMode.Station) return;
        _inboxWatched = await _sync.SubscribeAsync("inbox", InboxPath, OnInbox, ct);
    }

    /// <summary>
    /// عکسِ تازهٔ صندوق رسید. سرور کلِ شاخه را می‌فرستد (نه فقط تفاوت را)،
    /// پس خودمان می‌فهمیم کدام‌ها تازه‌اند.
    /// </summary>
    private void OnInbox(JsonElement box)
    {
        if (box.ValueKind != JsonValueKind.Object) return;
        foreach (var note in Notes(box))
        {
            if (!_seenNotes.Add(note.Id)) continue;
            NoteArrived?.Invoke(note);
            var who = note.From.Length > 0 ? note.From + ": " : "";
            _host.Toast(who + note.Text, ToastKind.Info);
        }
    }

    /// <summary>خواندنِ شاخهٔ صندوق. هر ردیفِ ناشناس بی‌صدا رد می‌شود.</summary>
    public static IReadOnlyList<StationNote> Notes(JsonElement box)
    {
        var list = new List<StationNote>();
        if (box.ValueKind != JsonValueKind.Object) return list;

        foreach (var row in box.EnumerateObject())
        {
            if (row.Value.ValueKind != JsonValueKind.Object) continue;
            string S(string k) =>
                row.Value.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            var text = S("text");
            if (text.Length == 0) continue;
            var at = row.Value.TryGetProperty("at", out var a) && a.TryGetInt64(out var n) ? n : 0;
            var kind = S("kind");
            list.Add(new StationNote(row.Name, text, S("from"), kind.Length > 0 ? kind : "note", at));
        }
        list.Sort((x, y) => x.At.CompareTo(y.At));
        return list;
    }

    /// <summary>پیامِ خوانده‌شده را از سرور بردار.</summary>
    public async Task<bool> ClearNoteAsync(string id, CancellationToken ct = default)
    {
        if (_sync.Mode != HomeSyncMode.Station || string.IsNullOrWhiteSpace(id)) return false;
        return await _sync.RemoveAsync(InboxPath + "/" + id, ct);
    }

    /// <summary>
    /// خاموشِ صریح — فقط برای آزمون‌های واحد (<c>PumpYaqobi.Tests</c>).
    ///
    /// <para>
    /// ⛔ <b>چرا لازم شد:</b> هر آزمونی که <c>MainViewModel</c> می‌سازد و وارد
    /// می‌شود، این حلقه را راه می‌انداخت و هیچ‌کس نمی‌بستش. حلقه هر دقیقه
    /// <c>LicenseClock.Tick</c> ⇒ <c>SaveSoon()</c> می‌زند و <c>SaveSoon</c>
    /// پوشهٔ <b>همان لحظه</b> را برمی‌دارد؛ پس اگر آزمونِ بعدی تازه
    /// <c>AppSettings.DirOverride</c> را عوض کرده بود، تنظیمات در پوشهٔ
    /// <b>او</b> می‌نشست. <c>NevashtaneDarSaf_DarPushehyeDigari_Nemineshinad</c>
    /// همین را در یکی از دو اجرای CI دید و در دیگری نه — شکلِ مسابقه.
    /// </para>
    /// <para>⚠️ سنجه‌های رابط (<c>serverdot</c> و …) خودِ حلقه را می‌خواهند و این را نمی‌زنند.</para>
    /// <para>⛔ در برنامهٔ واقعی هیچ‌جا نوشته نمی‌شود — همان قاعدهٔ <c>SyncEngine.Disabled</c>.</para>
    /// </summary>
    public static bool Disabled { get; set; }

    /// <summary>
    /// «اینترنت برگشت» — دورِ ابر همان لحظه (اشتراکی که آفلاین تمدید شده بود
    /// خودش برسد). یک پرچم است، نه یک درخواست: خودِ حلقه در تیکِ بعدیِ
    /// پنج‌ثانیه‌ای می‌رود، پس لرزشِ شبکه ده درخواست نمی‌سازد.
    /// </summary>
    private static int _netBack;

    /// <summary>پیامِ سرور (مثلاً «اشتراک تمدید شد») یا برگشتنِ اینترنت ⇒ دورِ ابر همین حالا.</summary>
    public static void CloudSoon() => Interlocked.Exchange(ref _netBack, 1);

    private static (long, long, long) ReadBoundaries()
    {
        var f = AppSettings.Load();
        var c = LicenseGuard.CheckStored(f, LicenseClock.Now(f));
        //  پایانِ کدِ اشتراکِ آفلاین هم یک مرز است — بی اینترنت، همان لحظه
        //  قفل‌ها از نو خوانده می‌شوند (‎OfflineKey‎).
        var off = OfflineKey.Stored(f, LicenseClock.Now(f));
        var offEnd = off.Valid && !off.Permanent ? off.EndsAt : 0;
        if (!c.SignatureOk) return (offEnd, 0, 0);
        var grace = c.ExpiresAt > 0 ? c.ExpiresAt + (long)Entitlements.Grace.TotalMilliseconds : 0;
        var now = Entitlements.Now();
        //  سه خانه بیشتر نیست: مرزِ آفلاین در نخستین خانه‌ای می‌نشیند که
        //  دیگر آینده نیست — «مرزِ بعدی» همان کمینهٔ آینده‌هاست.
        long exp = c.ExpiresAt, sub = c.SubscriptionEndsAt;
        if (offEnd > now)
        {
            if (exp <= now) exp = offEnd;
            else if (sub <= now) sub = offEnd;
            else if (grace <= now) grace = offEnd;
            else exp = Math.Min(exp, offEnd);
        }
        return (exp, sub, grace);
    }

    /// <summary>حلقهٔ پس‌زمینه. صدا زدنش دو بار، یکی بیشتر نمی‌سازد.</summary>
    public void Start()
    {
        if (Disabled) return;
        if (_loop is not null) return;
        try
        {
            System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += (_, e) => { if (e.IsAvailable) CloudSoon(); };
            System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += (_, _) => CloudSoon();
        }
        catch { /* سیستمی که خبرِ شبکه نمی‌دهد — همان تیکِ یک‌دقیقه‌ای کافی است */ }
        var cts = new CancellationTokenSource();
        _loop = cts;
        PumpYaqobi.Persistence.PumpDbContext.Saved += OnSaved;
        _ = Task.Run(() => LoopAsync(cts.Token), cts.Token);
        //  ⛔ شورا ج۷: نرخِ اتحادیه ماژولِ جدای خودش است — شکستنش فقط خودش را می‌بندد
        Modules.Start("rate", () => _ = Task.Run(() => RateWatchLoopAsync(cts.Token), cts.Token));
    }

    /// <summary>پیش از اولین انتشار — تا ورود و اولین صفحه بی رقیب بمانند.</summary>
    public static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(12);

    private async Task LoopAsync(CancellationToken ct)
    {
        // ⚠️ نه همان لحظهٔ ورود: عکسِ ایستگاه با داده‌ی زیاد یک ثانیه CPU است و
        // درست وقتی می‌رفت که کاربر تازه رمز زده و منتظرِ صفحهٔ اول بود.
        //  ⛔ ساعتِ واقعی از اینترنت — پیش از هر کارِ دیگر، یک پرسشِ سبکِ فقط‌سرآیند
        //  (‎TimeSync‎). دو ثانیه صبر تا بالا آمدنِ پنجره بی رقیب بماند.
        var lastTimeCheck = DateTime.MinValue;
        try { await Task.Delay(TimeSpan.FromSeconds(2), ct); } catch { return; }
        try { lastTimeCheck = AppClock.Mono; await TimeSync.CheckAsync(ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
        catch { /* بی‌اینترنت خطا نیست */ }
        try { await Task.Delay(FirstDelay - TimeSpan.FromSeconds(2), ct); } catch { return; }
        var lastPublish = DateTime.MinValue;
        //  ⚠️ `MinValue` یعنی همان دورِ اول می‌رود — «در جا وصل شود».
        var lastCloud = DateTime.MinValue;
        while (!ct.IsCancellationRequested)
        {
            //  ۱) اتصال — هر پنج ثانیه، بی هیچ هزینه‌ای (وصل باشیم، همین
            //     بی‌درنگ برمی‌گردد). چراغِ سربرگ از همین حرف می‌زند.
            //  ⛔ شورا ج۷: هر گام از درِ ماژولِ خودش (`Modules.Run`) — خطای شبکه همان
            //  «سرورِ خاموش»ِ همیشه است، ولی باگ فقط همان ماژول را خاموش می‌کند.
            try { await Modules.Run("publisher", () => KeepLinkAsync(false, ct), ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch { /* سرورِ خاموش خطا نیست */ }

            //  ۱ب) هشدارها — همین تیکِ پنج‌ثانیه‌ای، با ترمزِ `Version`:
            //      داده عوض نشده ⇒ صفر دستورِ دیتابیس. شرحش بالای `AlertTickAsync`.
            try { await Modules.Run("alerts", () => AlertTickAsync(ct), ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch { /* خبر رفاه است، دفتر اصل */ }

            //  ۲) انتشار — همان بیست ثانیهٔ همیشگی، نه زودتر: ساختنِ عکس با
            //     پنج سال داده یک ثانیه CPU است.
            if (AppClock.Mono - lastPublish >= Interval)
            {
                lastPublish = AppClock.Mono;
                try { await Modules.Run("publisher", () => PublishOnceAsync(false, ct), ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
                catch { /* سرورِ خاموش خطا نیست */ }
            }

            //  ۲ب) مرزهای خودِ مجوز — آفلاین هم. تا مرزِ بعدی نرسیده هیچ کاری
            //      نمی‌کند (نه فایل، نه امضا). شرحش بالای `SubscriptionWatch.LocalTick`.
            try { SubscriptionWatch.LocalTick(Entitlements.Now, ReadBoundaries); }
            catch { /* نمایش رفاه است */ }

            //  ۳) ابر — خودش، بی این‌که کاربر صفحه‌ای را باز کند. و «اینترنت
            //     برگشت» همان لحظه، نه یک دقیقه بعد (`_netBack`).
            if (Interlocked.Exchange(ref _netBack, 0) == 1) lastCloud = DateTime.MinValue;
            if (AppClock.Mono - lastCloud >= CloudTick)
            {
                lastCloud = AppClock.Mono;
                try { await CloudKeepAsync(ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
                catch { /* بی‌اینترنت خطا نیست */ }
                //  🏷️ نرخِ اتحادیه از تلگرام حلقهٔ «درجا»ی خودش را دارد (`RateWatchLoopAsync`)
                //  ⚙️ «تنظیماتِ زنده» — فقط وقتی نسخه روی همان پاسخِ بالا عوض شده باشد
                try { await Modules.Run("liveconfig", () => LiveConfigTickAsync(ct), ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
                catch { /* بی‌اینترنت خطا نیست */ }
            }

            //  ۴) ساعت — هر پاسخِ سرورِ حساب خودش ساعت می‌آورد؛ فقط وقتی شش
            //     ساعت هیچ ساعتی نیامده (یا هنوز هیچ) یک پرسشِ سبک، و دست‌بالا
            //     هر ده دقیقه یک بار.
            var age = AppClock.TrustedAgeMs;
            if ((age < 0 || age > (long)TimeSync.Recheck.TotalMilliseconds)
                && AppClock.Mono - lastTimeCheck >= TimeSpan.FromMinutes(10))
            {
                lastTimeCheck = AppClock.Mono;
                try { await TimeSync.CheckAsync(ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
                catch { /* بی‌اینترنت خطا نیست */ }
            }

            //  ⛔ ذخیرهٔ تازه ⇒ زودتر از پنج ثانیه، پس از مکثِ رگبار (۱۴۰۵/۰۷/۲۲)
            try
            {
                if (await _saved.WaitAsync(LinkTick, ct))
                    await Task.Delay(SaveDebounce, ct);
            }
            catch { return; }
        }
    }

    /// <summary>
    /// وصل شدن به ابر — خودکار، و بی هیچ ادعای دروغ.
    ///
    /// <para>
    /// دو حالت، و هر دو یک درخواستِ <b>واقعی</b> می‌زنند:
    /// </para>
    /// <list type="bullet">
    ///   <item>توکنِ حساب داریم ⇒ <see cref="CloudLink.HomeFromAccountAsync"/>:
    ///     نشست را تازه می‌کند، دستگاه را (اگر نبند بود) خودش بند می‌کند،
    ///     حالِ اشتراک را می‌خواند و نشانیِ سرورِ خانگی را می‌گیرد؛ و بعد
    ///     <see cref="CloudLink.KeepLicenseFreshAsync"/> مجوزِ امضاشده را
    ///     تازه می‌کند.
    ///     ⚠️ آن دومی <b>لازم است</b>: خودِ <c>HomeFromAccountAsync</c>
    ///     برای دستگاهی که از قبل بند شده هیچ مجوزی نمی‌گیرد، و مجوز
    ///     تنها جایی است که <b>فهرستِ قابلیت‌های پلن</b> در آن است.</item>
    ///   <item>حساب نداریم ⇒ فقط <see cref="CloudLink.CloudHealthAsync"/>، تا
    ///     دستِ‌کم بدانیم ابر بالا است یا نه. این بی توکن است و هیچ دری را
    ///     باز نمی‌کند.</item>
    /// </list>
    ///
    /// <para>
    /// ⚠️ خروجی‌اش دور ریخته می‌شود و هیچ استثنایی بیرون نمی‌دهد: چراغِ ابر
    /// از <see cref="CloudLink.Reach"/> حرف می‌زند که خودِ
    /// <c>SendFull</c> پرش می‌کند — یعنی از جوابِ واقعیِ سرور، نه از این‌که
    /// این تابع صدا زده شده باشد.
    /// </para>
    /// </summary>
    /// <summary>
    /// همان دورِ شصت‌ثانیه‌ای — <b>همین حالا</b>. کلیکِ چراغِ سربرگ و دکمهٔ
    /// «ثبتِ همین کامپیوتر»ِ پروفایل از همین می‌روند، نه از راهِ دومی
    /// (۱۴۰۵/۰۷/۱۳: کلیکِ چراغ فقط «سرور بالاست؟» را می‌پرسید و هیچ‌وقت این
    /// کامپیوتر را ثبت نمی‌کرد). هیچ استثنایی بیرون نمی‌دهد.
    /// ⛔ و مثلِ خودِ حلقه **هیچ پمپی نمی‌سازد** — «هر حساب یک پمپ».
    /// </summary>
    public static async Task CloudKeepNowAsync(CancellationToken ct = default)
    {
        try { await CloudKeepAsync(ct, forceBind: true); }
        catch { /* بی‌اینترنت خطا نیست — چراغ از `Reach` راست می‌گوید */ }
    }

    /// <summary>
    /// ══ نرخِ اتحادیه از تلگرام ⇒ همین برنامه ═════════════════════════════
    ///
    /// با پرسشِ بازِ «درجا» (‎RateWatchLoopAsync‎) و توکنِ دستگاهِ همین پمپ می‌پرسد؛ فرمانی بود ⇒
    /// همان راهی که کادرِ «نرخ اتحادیه»ی مفاد/ضرر می‌نشاند (تنظیمات +
    /// «📈 تاریخچهٔ نرخ») و بعد «نشست» به سرور، تا بات به صاحبِ پمپ بگوید.
    /// <para>
    /// ⛔ هیچ حسابی این‌جا حساب نمی‌شود و هیچ ردیفی عوض نمی‌شود — فقط همان
    /// دو تنظیم. صفحهٔ باز با <c>SettingsService.Written</c> همان لحظه تازه
    /// می‌شود (<c>ProfitSectionViewModel</c>).
    /// </para>
    /// <para>
    /// ⚠️ این پرسش همان «برنامه روشن است»ِ سرورِ حساب هم هست: تا برنامه باز است،
    /// پیامِ مشتری‌های کیو‌آر به «چت‌های میرزا»ی تلگرام نمی‌رود.
    /// </para>
    /// </summary>
    private async Task<RatePoll> RateTickAsync(int wait, CancellationToken ct)
    {
        var file = AppSettings.Load();
        if (string.IsNullOrWhiteSpace(file.CloudDeviceToken)) return RatePoll.None;
        //  ⛔ نرخ از تلگرام مالِ بات است — بی خدماتِ سرور هیچ پرسشی
        if (Entitlements.PlanDenies(Entitlements.Online)) return RatePoll.None;
        var cloud = new CloudLink(file, () => { file.Save(); return Task.CompletedTask; });
        var poll = await cloud.RatePollAsync(wait, ct);
        //  📷 درخواستِ عکس/PDFِ بات — در پس‌زمینه، تا پرسشِ بعدیِ نرخ منتظرِ ساختنِ PDF نماند
        foreach (var r in poll.Reqs) _ = AnswerBotAsync(cloud, r, ct);
        var cmd = poll.Cmd;
        if (cmd is null) return poll;
        //  ⛔ همان فرمان دوباره (یعنی «نشست» به سرور نرسید) ⇒ فقط دوباره «نشست» —
        //  نه نشاندنِ دوباره و ردیفِ تکراری در «📈 تاریخچهٔ نرخ».
        if (string.Equals(cmd.Id, _rateApplied, StringComparison.Ordinal))
        {
            await cloud.RateAckAsync(cmd.Id, true, "", ct);
            return poll;
        }

        var note = "";
        var applied = false;
        try
        {
            await UnionRateApply.ApplyAsync(_host, cmd.Petrol, cmd.Diesel);
            applied = true;
            _rateApplied = cmd.Id;
        }
        catch (Exception e)
        {
            //  کاربرِ واردشده اجازهٔ تنظیمات ندارد (بیننده)، یا دیتابیس قفل بود
            note = e is PumpYaqobi.Application.Security.PermissionDeniedException
                ? "کاربری که در برنامه وارد است اجازهٔ عوض کردنِ نرخ را ندارد"
                : "برنامه نتوانست بنویسد";
        }
        await cloud.RateAckAsync(cmd.Id, applied, note, ct);
        if (applied)
            _host.Toast("🏷️ نرخِ اتحادیه از تلگرام نشست: " + CloudLink.RateLine(cmd), ToastKind.Ok);
        return poll;
    }

    /// <summary>یک درخواستِ بات در یک زمان — ساختنِ PDF و عکس برنامه را سنگین نکند.</summary>
    private readonly SemaphoreSlim _botGate = new(1, 1);

    /// <summary>
    /// ══ عکس و PDF برای باتِ تلگرام (۱۴۰۵/۰۷/۲۱) ═══════════════════════════════
    /// همان سرویس‌ها و همان سندهای خودِ برنامه (<see cref="BotReports"/>)؛ هیچ فایلی روی
    /// دیسک نمی‌ماند. ⛔ هیچ‌وقت استثنا بیرون نمی‌دهد — درخواستِ بات برنامه را نمی‌خواباند.
    /// </summary>
    private async Task AnswerBotAsync(CloudLink cloud, BotRequest req, CancellationToken ct)
    {
        try
        {
            await _botGate.WaitAsync(ct);
            try
            {
                var report = await BotReports.BuildAsync(_host, req, ct);
                await cloud.ReportAnswerAsync(req.Id, report, ct);
            }
            finally { _botGate.Release(); }
        }
        catch { /* بی‌اینترنت یا بسته شدنِ برنامه — بات خودش «جواب نیامد» می‌گوید */ }
    }

    /// <summary>آخرین فرمانی که همین‌جا نشست — تا تکرارش دوباره نشانده نشود.</summary>
    private string _rateApplied = "";

    /// <summary>
    /// «درجا»: چند ثانیه پرسش باز می‌ماند. ⚠️ کمتر از مهلتِ ۲۰ ثانیه‌ایِ
    /// <c>CloudLink.Http</c> و کمتر از سقفِ سرور (۱۵).
    /// </summary>
    public const int RateWait = 12;

    /// <summary>بینِ دو پرسشِ باز — فقط تا حلقه داغ نشود.</summary>
    public static readonly TimeSpan RateGap = TimeSpan.FromSeconds(1);

    /// <summary>بی‌اینترنت یا هنوز بی دستگاه — دوباره پس از این.</summary>
    public static readonly TimeSpan RateRetry = TimeSpan.FromSeconds(10);

    /// <summary>
    /// ══ نرخِ اتحادیه «درجا» ══════════════════════════════════════════════
    ///
    /// صاحب ریپو (۱۴۰۵/۰۷/۱۷): «روی سرور فشار بیاد برام مهم نیست — باید درجا
    /// نرخِ اتحادیه عوض بشه.» تا این نسخه نرخ با تیکِ شصت‌ثانیه‌ایِ ابر می‌آمد؛
    /// حالا پرسشِ <c>/rate?wait=</c> باز می‌ماند و سرور همان لحظه‌ای که بات فرمان
    /// ساخت جواب می‌دهد، و بلافاصله پرسشِ بعدی باز می‌شود.
    /// <para>
    /// ⚠️ سرورِ حسابِ کهنه (بی <c>waitMax</c>) همان لحظه جواب می‌دهد ⇒ همان
    /// فاصلهٔ شصت‌ثانیه‌ایِ قبلی، نه حلقهٔ داغ.
    /// </para>
    /// </summary>
    private async Task RateWatchLoopAsync(CancellationToken ct)
    {
        try { await Task.Delay(FirstDelay, ct); } catch { return; }
        while (!ct.IsCancellationRequested)
        {
            if (!Modules.Alive("rate")) return;
            TimeSpan next = RateRetry;
            try
            {
                await Modules.Run("rate", async () =>
                {
                    var poll = await RateTickAsync(RateWait, ct);
                    next = RateNextDelay(poll);
                }, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch { next = RateRetry; }
            try { await Task.Delay(next, ct); } catch { return; }
        }
    }

    /// <summary>فاصله تا پرسشِ بعدی. خالص — آزمون دارد.</summary>
    public static TimeSpan RateNextDelay(RatePoll poll) =>
        !poll.Ok ? RateRetry : poll.WaitMax > 0 ? RateGap : CloudTick;

    /// <summary>
    /// «تنظیماتِ زنده» (<see cref="LiveConfig"/>): تا سرور نسخهٔ تازه‌ای نگفته، هیچ
    /// درخواستی نمی‌رود. ⛔ امروز هیچ بخشی از برنامه از آن نمی‌خواند — فقط در است.
    /// </summary>
    private static async Task LiveConfigTickAsync(CancellationToken ct)
    {
        if (!LiveConfig.NeedsFetch) return;
        if (Entitlements.PlanDenies(Entitlements.Online)) return;
        var file = AppSettings.Load();
        if (string.IsNullOrWhiteSpace(file.CloudDeviceToken)) return;
        var cloud = new CloudLink(file, () => { file.Save(); return Task.CompletedTask; });
        await cloud.LiveConfigTickAsync(ct);
    }

    //  ⛔ یک دورِ ابر در یک زمان (۱۴۰۵/۰۷/۲۰، ‎live/linkstates‎ روی CI): حلقهٔ پس‌زمینه،
    //  کلیکِ چراغ و باز شدنِ پروفایل هر سه همین را می‌زنند. دو دورِ هم‌زمان هر دو پیش از
    //  نوشته شدنِ ‎_lastBindFailAt‎ «وقتِ ثبت است» می‌دیدند و دو ‎device/bind‎ می‌رفت — همان
    //  سقفِ نرخِ سرور. هر کس وسطِ یک دور برسد منتظرِ همان می‌ماند، نه دورِ دوم.
    //  آزمون: ‎LicenseDeliveryTests.DoDoreHamzaman_YekSabt_Mizanand‎.
    private static readonly SemaphoreSlim KeepGate = new(1, 1);

    private static async Task CloudKeepAsync(CancellationToken ct, bool forceBind = false)
    {
        if (!await KeepGate.WaitAsync(0, ct))
        {
            await KeepGate.WaitAsync(ct);   // دورِ در جریان تمام شد — نتیجه‌اش همین حالا تازه است
            KeepGate.Release();
            return;
        }
        try { await CloudKeepOnceAsync(ct, forceBind); }
        finally { KeepGate.Release(); }
    }

    private static async Task CloudKeepOnceAsync(CancellationToken ct, bool forceBind)
    {
        var file = AppSettings.Load();
        //  کفِ ساعتِ مجوز — هر دقیقه، هم‌پای زمانی که برنامه باز است
        //  (`LicenseClock`). یک خواندنِ فایل که همین‌جا بود، نه دستورِ دیتابیس.
        LicenseClock.Tick(file);
        if (!string.IsNullOrWhiteSpace(file.CloudAccountToken))
        {
            var cloud = new CloudLink(file, () => { file.Save(); return Task.CompletedTask; });
            await cloud.HomeFromAccountAsync(ct, forceBind);
            //  ⛔ **نشست همین حالا مُرد** (۴۰۱ و تازه‌سازیِ ناموفق) — مثلاً حساب
            //  از ریشه در پنل حذف شد. سنجهٔ `linkstates` روی پشتهٔ واقعی دید
            //  که توکنِ دستگاهِ پمپِ حذف‌شده ده دقیقه زنده می‌ماند و چراغ سبز
            //  «به سرورِ حساب وصل است» و پروفایل «فعال — وصل به پمپِ شما»
            //  می‌گفتند. پس همین حالا خودِ دستگاه پرسیده می‌شود: سرور اگر
            //  «device_not_registered» گفت، `DevSendAsync` توکن را برمی‌دارد.
            //  ⚠️ نشستِ مرده به‌تنهایی دستگاه را پاک **نمی‌کند** — نشستِ
            //  نودروزه هم طبیعی می‌میرد و دستگاه سالم می‌ماند؛ فقط جوابِ صریحِ
            //  سرور دربارهٔ خودِ دستگاه.
            if (!cloud.SignedIn && cloud.Activated)
            {
                await cloud.RefreshAsync(ct);
                return;
            }
            //  ⛔ و مجوز — وگرنه اشتراکی که مدیر همین حالا روی سرور داد
            //  هیچ‌وقت به این دستگاه نمی‌رسید مگر کاربر صفحهٔ پروفایل را
            //  باز کند. شرحِ کامل بالای `CloudLink.KeepLicenseFreshAsync`.
            await cloud.KeepLicenseFreshAsync(ct);
            //  🤖 پیگیرِ اشتراک — حرفِ سرور را با مجوزِ این‌جا می‌سنجد؛ یکی
            //  نبودند ⇒ خودش می‌رساند. شرحش بالای `SubscriptionWatch`.
            await cloud.WatchSubscriptionAsync(forceBind, ct);
            //  ⛔ کدِ اپِ گوشی فقط با اپِ گوشی در پلن
            if (!Entitlements.PlanDenies(Entitlements.Kar)) await cloud.KeepAccessCodeAsync(ct);
            //  🔑 کدِ اشتراکِ آفلاینِ این کامپیوتر ⇒ «سرور همون کد رو ببینه»
            await cloud.RedeemOfflineAsync(ct);
            return;
        }

        //  ⛔ دستگاهی که **بی حساب** بند است (با کدِ شش‌رقمی فعال شده، یا
        //  کاربر از حسابش بیرون آمده) هم مجوزش باید تازه شود — تا
        //  ۱۴۰۵/۰۷/۱۲ فقط حالتِ بالا تازه می‌شد، پس اشتراکی که مدیر برداشته
        //  بود روی چنین نصبی تا انقضای خودِ مجوز باز می‌ماند و تمدیدش هم
        //  هیچ‌وقت نمی‌رسید. (ترمزِ ده‌دقیقه‌ایِ خودِ همان تابع سرِ جایش است.)
        if (!string.IsNullOrWhiteSpace(file.CloudDeviceToken))
        {
            var device = new CloudLink(file, () => { file.Save(); return Task.CompletedTask; });
            await device.KeepLicenseFreshAsync(ct);
            if (!Entitlements.PlanDenies(Entitlements.Kar)) await device.KeepAccessCodeAsync(ct);
            await device.RedeemOfflineAsync(ct);
        }

        await CloudLink.CloudHealthAsync(ct);
    }

    /// <summary>
    /// اثرِ انگشتِ عکس، بی ‎seq‎ و بی زمان — تا «عوض شد؟» معنی داشته باشد.
    /// </summary>
    public static string HashOf(Dictionary<string, object?> snap)
    {
        var copy = new Dictionary<string, object?>(snap);
        copy.Remove("seq");
        copy.Remove("at");
        copy.Remove("atUtc");
        using var hash = SHA256.Create();
        using var stream = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
        JsonSerializer.Serialize(stream, copy);
        stream.FlushFinalBlock();
        return Convert.ToHexString(hash.Hash!);
    }

    public async ValueTask DisposeAsync()
    {
        CloudLink.LicenseChanged -= OnLicenseChanged;
        PumpYaqobi.Persistence.PumpDbContext.Saved -= OnSaved;
        var cts = _loop;
        _loop = null;
        if (cts is not null)
        {
            await cts.CancelAsync();
            cts.Dispose();
        }
        await _sync.DisposeAsync();
    }
}
