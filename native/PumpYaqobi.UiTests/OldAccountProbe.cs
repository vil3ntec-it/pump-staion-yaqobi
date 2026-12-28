using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using PumpYaqobi.App.Services;
using PumpYaqobi.App.ViewModels;
using PumpYaqobi.App.ViewModels.Sections;
using PumpYaqobi.App.Views;

namespace PumpYaqobi.UiTests;

/// <summary>
/// ══ «حسابِ قدیمی آزمایشی نگرفت، و اشتراکی که از سرور دادم به برنامه نرسید» ══
///
/// گزارشِ صاحب ریپو پس از به‌روزرسانی به ۳.۱.۱۷۹. سنجه‌های پیشین همه با
/// حسابی کار می‌کردند که **همین برنامه** همان لحظه ساخته بود؛ مشتریِ واقعی
/// اما حسابی دارد که با نسخهٔ پیشین ساخته شده و حالا برنامه را به‌روز کرده.
/// پس این سنجه همان تاریخچه‌ها را روی **پشتهٔ واقعی** می‌سازد — حساب و پمپ
/// با خودِ API سرور، و برنامه با همان چیزی که نسخهٔ پیشین روی دیسک گذاشته —
/// و فقط **حلقهٔ خودِ برنامه** را می‌گذارد کار کند:
///
///   الف) حسابِ واردشده، بی پمپ (نسخهٔ پیشین گامِ پمپ را «بعداً» زده بود)
///   ب)  حسابی که پمپ دارد ولی این کامپیوتر به آن وصل نیست
///   ج)  مدیر از پنل وی‌آی‌پی داد — پیش از آن‌که برنامه وصل شود
///   د)  مدیر از پنل وی‌آی‌پی داد — وقتی برنامه وصل و باز است
///
///     dotnet run --project PumpYaqobi.UiTests -c Release -- oldacct &lt;live.json&gt; [پوشهٔ عکس]
/// </summary>
internal static partial class OldAccountProbe
{
    private static int _bad;
    private static void Check(string what, bool ok, string? detail = null)
    {
        Console.WriteLine((ok ? "  ✔ " : "  ✖ ") + what + (detail is null ? "" : " — " + detail));
        if (!ok) _bad++;
    }

    private static readonly HttpClient Http = new(new SocketsHttpHandler { AllowAutoRedirect = false })
    { Timeout = TimeSpan.FromSeconds(30) };
    private static string _panel = "", _panelToken = "", _mailCodes = "", _pub = "";
    //  ⚠️ «حلقهٔ واقعی»: هیچ دوری با بازتاب صدا زده نمی‌شود — فقط تایمرِ خودِ
    //  برنامه (StationPublisher) باید کار را برساند، در زمانِ واقعی.
    private static bool _real;
    private static Func<bool>? _until;
    private const string Pass = "Pump!1405old";

    public static int Run(string[] args)
    {
        if (args.Length < 2 || !File.Exists(args[1]))
        {
            Console.WriteLine("⚠️ live.json نیست — اول signup-stack.mjs را روشن کنید. رد شد.");
            return 0;
        }
        var live = JsonDocument.Parse(File.ReadAllText(args[1])).RootElement;
        var pub = new Uri(live.GetProperty("public").GetString()!);
        _pub = pub.ToString().TrimEnd('/');
        _mailCodes = live.GetProperty("mailCodes").GetString()!;
        _panel = live.GetProperty("panel").GetString()!.TrimEnd('/');
        _panelToken = live.GetProperty("panelToken").GetString()!;
        var shots = args.Length > 2 ? args[2] : Path.Combine(Path.GetTempPath(), "pump-oldacct");
        _real = args.Contains("real") || Environment.GetEnvironmentVariable("PUMP_OLDACCT_REAL") == "1";
        if (_real) Console.WriteLine("     ⓘ حالتِ حلقهٔ واقعی: فقط تایمرِ خودِ برنامه");
        Directory.CreateDirectory(shots);

        var seen = new List<string>();
        CloudLink.TestTransport = async (req, ct) =>
        {
            var to = new UriBuilder(req.RequestUri!) { Scheme = pub.Scheme, Host = pub.Host, Port = pub.Port }.Uri;
            var fwd = new HttpRequestMessage(req.Method, to);
            foreach (var h in req.Headers) fwd.Headers.TryAddWithoutValidation(h.Key, h.Value);
            if (req.Content is not null)
            {
                var bytes = await req.Content.ReadAsByteArrayAsync(ct);
                fwd.Content = new ByteArrayContent(bytes);
                foreach (var h in req.Content.Headers) fwd.Content.Headers.TryAddWithoutValidation(h.Key, h.Value);
            }
            var res = await Http.SendAsync(fwd, ct);
            lock (seen) seen.Add($"{req.Method} {req.RequestUri!.AbsolutePath} ⇒ {(int)res.StatusCode}");
            return res;
        };

        var dir = Path.Combine(Path.GetTempPath(), "pump-oldacct-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        AppHost.Start(Path.Combine(dir, "pump.db"));

        AppBuilder.Configure<PumpYaqobi.App.App>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        if (args.Contains("karcode")) return KarCode(shots, args.Contains("pass"));
        if (args.Contains("subwatch")) return SubWatch(shots, pub);
        if (args.Contains("offline")) return OfflineCodes(shots);

        var onlyE = Environment.GetEnvironmentVariable("PUMP_OLDACCT_ONLY") == "e";
        Avalonia.Controls.Window win = null!; MainViewModel vm = null!; AccountSectionViewModel account = null!;
        if (!onlyE) {
        // ── الف) حسابِ واردشده، بی پمپ ────────────────────────────────────
        Console.WriteLine("══ الف) حسابی که با نسخهٔ پیشین ساخته شد و پمپ ندارد — برنامه به‌روز شد");
        var a = MakeAccount("old-a-" + Guid.NewGuid().ToString("N")[..8] + "@example.com", withStation: false);
        SeatOnDisk(a, loginSkipped: true);
        (win, vm, account) = Open();
        Loop(win, 2);
        //  ⚠️ گامِ «حساب آماده» پس از همان مکثِ آرامِ ناشر (۱۲ ثانیه) می‌دود —
        //  پس تا چهل ثانیهٔ واقعی صبر، بی باز کردنِ پروفایل.
        for (var i = 0; i < 400 && AppSettings.Load().CloudDeviceToken.Length == 0; i++) { Pump(win); Thread.Sleep(100); }
        Settle(win);
        Report(win, vm, account, shots, "a-1-loop");
        Check("⛔ حسابِ واردشده بی باز کردنِ پروفایل هم آزمایشی گرفت",
              account.SubActive && account.VipDays >= 29, $"{account.SubPlanText} · {account.VipDays} · {account.PillText}");
        Wait(win, vm.GoAsync(account));
        for (var i = 0; i < 80 && AppSettings.Load().CloudDeviceToken.Length == 0; i++) { Pump(win); Thread.Sleep(100); }
        Report(win, vm, account, shots, "a-2-profile");
        Check("با باز کردنِ پروفایل آزمایشی آمد", account.SubActive && account.VipDays >= 29,
              $"{account.SubPlanText} · {account.VipDays} · {account.PillText}");
        win.Close();

        // ── ب) حساب با پمپ، این کامپیوتر وصل نیست ─────────────────────────
        Console.WriteLine("══ ب) حسابی که پمپ دارد ولی این کامپیوتر به آن وصل نیست");
        var b = MakeAccount("old-b-" + Guid.NewGuid().ToString("N")[..8] + "@example.com", withStation: true);
        SeatOnDisk(b, loginSkipped: false);
        (win, vm, account) = Open();
        var accB = account;
        _until = () => { accB.RefreshAll(); return AppSettings.Load().CloudDeviceToken.Length > 0 && accB.SubActive; };
        Loop(win, 2);
        Report(win, vm, account, shots, "b-loop");
        var f = AppSettings.Load();
        Check("حلقهٔ خودِ برنامه این کامپیوتر را وصل کرد", f.CloudDeviceToken.Length > 0, CloudLink.LastBindWhy);
        Check("⛔ و آزمایشی آمد (بی باز کردنِ پروفایل)", account.SubActive && account.VipDays >= 29,
              $"{account.SubPlanText} · {account.VipDays} · {account.PillText}");

        // ── د) وی‌آی‌پی از پنل، برنامه وصل و باز ───────────────────────────
        Console.WriteLine("══ د) مدیر از پنل وی‌آی‌پی داد — برنامه وصل و باز است");
        var gd = Grant(b.Email);
        Check("پنل اشتراک را ثبت کرد", gd.Length > 0, gd);
        _until = () => { accB.RefreshAll(); return accB.SubKind == "VIP"; };
        Loop(win, 2);
        Report(win, vm, account, shots, "d-vip");
        Wait(win, vm.GoAsync(account));
        Report(win, vm, account, shots, "d-vip-profile");
        Check("⛔ وی‌آی‌پی به برنامه رسید", account.SubKind == "VIP", $"{account.SubPlanText} · {account.PillText}");
        win.Close();

        // ── ج) وی‌آی‌پی از پنل پیش از وصل شدنِ برنامه ──────────────────────
        Console.WriteLine("══ ج) مدیر وی‌آی‌پی داد، بعد کاربر برنامه را باز کرد");
        var c = MakeAccount("old-c-" + Guid.NewGuid().ToString("N")[..8] + "@example.com", withStation: true);
        var gc = Grant(c.Email);
        Check("پنل اشتراک را ثبت کرد", gc.Length > 0, gc);
        SeatOnDisk(c, loginSkipped: false);
        (win, vm, account) = Open();
        var accC = account;
        _until = () => { accC.RefreshAll(); return accC.SubKind == "VIP"; };
        Loop(win, 2);
        Report(win, vm, account, shots, "c-vip");
        Wait(win, vm.GoAsync(account));
        Report(win, vm, account, shots, "c-vip-profile");
        Check("⛔ وی‌آی‌پی به برنامه رسید", account.SubKind == "VIP", $"{account.SubPlanText} · {account.PillText}");
        win.Close();

        }

        // ── ه/و) نصبی که روزی با کدِ شش‌رقمی فعال شده بود، بعد وارد حساب شد ──
        foreach (var (tag, withStation) in new[] { ("e", true), ("f", false) })
        {
            Console.WriteLine(withStation
                ? "══ ه) نصبِ قدیمی با کدِ شش‌رقمی فعال شده بود؛ صاحبش وارد حسابش (با پمپ) شد و مدیر به حسابش VIP داد"
                : "══ و) نصبِ قدیمی با کدِ شش‌رقمی فعال شده بود؛ صاحبش وارد حسابش (بی پمپ) شد، بعد مدیر VIP داد");
            var fresh = AppSettings.Load();
            fresh.CloudAccountToken = ""; fresh.CloudRefreshToken = ""; fresh.CloudUserId = ""; fresh.CloudEmail = "";
            fresh.CloudDeviceToken = ""; fresh.CloudLicense = ""; fresh.CloudStationId = ""; fresh.CloudPublicKey = "";
            fresh.CloudStationCode = ""; fresh.StationCode = ""; fresh.PumpStepDone = false; fresh.LoginSkipped = true;
            fresh.Save();
            CloudLink.AccountHasStation = null;
            var made = Panel(HttpMethod.Post, "/api/account-admin/vip-codes", new { app = "pump", plan = "std", days = 3 });
            var code = made.ValueKind == JsonValueKind.Object && made.TryGetProperty("code", out var cc) ? cc.GetString() ?? "" : "";
            Check("پنل کدِ شش‌رقمی ساخت", code.Length > 0);
            var dev = AppSettings.Load();
            var link = new CloudLink(dev, () => { dev.Save(); return Task.CompletedTask; });
            var act = Task.Run(() => link.ActivateAsync(code, "پمپِ کدی")).GetAwaiter().GetResult();
            Check("نصبِ قدیمی با کد فعال شد (پمپِ بی‌صاحب)", act.Ok, act.Why);
            var codeStation = AppSettings.Load().CloudStationId;
            var e = MakeAccount($"old-{tag}-" + Guid.NewGuid().ToString("N")[..8] + "@example.com", withStation);
            //  همان چیزی که ورودِ نخستین روی دیسک می‌گذارد: حساب، و دستگاهِ قبلی دست‌نخورده
            var fe = AppSettings.Load();
            fe.CloudAccountToken = e.Access; fe.CloudRefreshToken = e.Refresh;
            fe.CloudUserId = e.UserId; fe.CloudEmail = e.Email; fe.LoginSkipped = false;
            fe.Save();
            if (withStation)
            {
                var ge = Grant(e.Email);
                Check("پنل به پمپِ حساب VIP داد", ge.Length > 0, ge);
            }
            (win, vm, account) = Open();
            var accE = account;
            if (!withStation)
            {
                //  حساب باید صاحبِ همان پمپِ کد شود — و بعد مدیر به حسابش VIP بدهد
                var lastAsk = DateTime.MinValue;
                _until = () =>
                {
                    //  ⚠️ پنل سقفِ نرخ دارد — هر ده ثانیه یک بار بپرس
                    if (DateTime.UtcNow - lastAsk < TimeSpan.FromSeconds(10)) return false;
                    lastAsk = DateTime.UtcNow;
                    return Grant(e.Email, probeOnly: true);
                };
                Loop(win, 2);
                Report(win, vm, account, shots, $"{tag}-claimed");
                var gf = Grant(e.Email);
                Check("⛔ پمپِ کد مالِ حساب شد و مدیر با ایمیلِ حساب پیدایش کرد و VIP داد", gf.Length > 0, gf);
            }
            _until = () => { accE.RefreshAll(); return accE.SubKind == "VIP"; };
            Loop(win, 2);
            Report(win, vm, account, shots, $"{tag}-code-then-account");
            Wait(win, vm.GoAsync(account));
            Report(win, vm, account, shots, $"{tag}-code-then-account-profile");
            Console.WriteLine($"     ⓘ پمپِ کد: {codeStation} · پمپِ حالا: {AppSettings.Load().CloudStationId}");
            Check("⛔ VIPِ حساب به نصبِ قدیمیِ کددار هم رسید", account.SubKind == "VIP",
                  $"{account.SubPlanText} · {account.PillText} · {CloudLink.LastBindWhy}");
            win.Close();
        }

        Console.WriteLine("     ⓘ درخواست‌ها: " + string.Join(" · ", seen.TakeLast(80)));
        CloudLink.TestTransport = null;
        Console.WriteLine(_bad == 0 ? "✅ حساب‌های قدیمی هم آزمایشی و اشتراکشان را گرفتند" : $"❌ {_bad} ایراد");
        return _bad == 0 ? 0 : 1;
    }

    /// <summary>
    /// ══ کدِ هشت‌رقمیِ اپِ گوشی — نیمهٔ کامپیوتر (۱۴۰۵/۰۷/۱۴) ═════════════
    ///
    /// «برای هر حساب کاربری یک کد هشت‌رقمی درست بشه تا به برنامهٔ گوشیِ
    /// اندروید و آیفون وصل شد و برنامه رو دید.» حسابِ تازه ⇒ خودِ برنامه
    /// پمپ می‌سازد و وصل می‌شود ⇒ کدِ هشت‌رقمی **بی زدنِ هیچ دکمه‌ای** در
    /// پروفایل دیده می‌شود ⇒ عکسِ زنده به سرورِ حساب می‌رسد. کد و نامِ پمپ
    /// در `karcode.json` می‌نشیند تا `tools/check-kar-live.mjs` با اپِ گوشیِ
    /// واقعی (کرومیوم) همان را بزند.
    ///
    ///     oldacct &lt;live.json&gt; &lt;پوشه&gt; karcode [pass] real
    /// </summary>
    /// <summary>عکسِ زندهٔ پوشهٔ <paramref name="code"/> روی سرورِ خانگی (از پورتِ عمومی، با رمزِ خواندن) نشسته است؟</summary>
    private static bool HomeLiveIn(string code, string readKey, string expectedDebtor)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(readKey)) return false;
        try
        {
            var r = Task.Run(() => Http.GetAsync(_pub + "/api/stations/" + Uri.EscapeDataString(code) + "/live?token=" + Uri.EscapeDataString(readKey)))
                .GetAwaiter().GetResult();
            if (!r.IsSuccessStatusCode) return false;
            var body = Task.Run(() => r.Content.ReadAsStringAsync()).GetAwaiter().GetResult();
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            return root.GetProperty("code").GetString() == code &&
                root.TryGetProperty("live", out var live) &&
                live.TryGetProperty("tank", out _) &&
                !live.TryGetProperty("sections", out _) && !live.TryGetProperty("banner", out _) &&
                !live.TryGetProperty("gate", out _) &&
                live.GetProperty("debtors").EnumerateArray().Any(d => d.GetProperty("name").GetString() == expectedDebtor);
        }
        catch { return false; }
    }

    /// <summary>پوشهٔ خانگی‌ای که سرورِ حساب برای این کد به گوشی می‌دهد (<c>home.station</c>ِ درِ ‹join›).</summary>
    private static string JoinHome(string code)
    {
        try
        {
            var req = new HttpRequestMessage(HttpMethod.Post, _pub + "/api/pump/public/join")
            { Content = new StringContent(JsonSerializer.Serialize(new { code }), Encoding.UTF8, "application/json") };
            var r = Task.Run(() => Http.SendAsync(req)).GetAwaiter().GetResult();
            if (!r.IsSuccessStatusCode) return "";
            using var d = JsonDocument.Parse(Task.Run(() => r.Content.ReadAsStringAsync()).GetAwaiter().GetResult());
            return d.RootElement.TryGetProperty("home", out var h) && h.ValueKind == JsonValueKind.Object
                && h.TryGetProperty("station", out var st) ? st.GetString() ?? "" : "";
        }
        catch { return ""; }
    }

    private static int KarCode(string shots, bool withPass)
    {
        Console.WriteLine("══ کدِ هشت‌رقمی: حسابِ تازه، بی زدنِ هیچ دکمه‌ای" + (withPass ? " — با رمزِ برنامه" : " — بی رمز"));
        var a = MakeAccount("kar-" + Guid.NewGuid().ToString("N")[..8] + "@example.com", withStation: false);
        SeatOnDisk(a, loginSkipped: false);
        var host = AppHost.Current;
        //  PUMP_KAR_TAG: چند حساب پشتِ سرِ هم (tools/check-multi-account.mjs) — هر حساب
        //  قرض‌دارِ نام‌دارِ خودش و فایلِ خودش، تا قاطی شدن دیده شود.
        var tag = Environment.GetEnvironmentVariable("PUMP_KAR_TAG") ?? "";
        var debtor = tag.Length > 0 ? "قرض‌دارِ حسابِ " + tag : "هارونِ آزمون";
        if (withPass && host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1405");
        //  چند حساب ⇒ همگام‌سازیِ واقعی هم روشن، تا دفترِ سرور هم برای قاطی شدن سنجیده شود
        if (tag.Length > 0) SyncEngine.Disabled = false;
        var (win, vm, account) = Open(withPass ? "1405" : "");
        //  یک قرض‌دار، تا گوشی چیزی از **همین** پمپ ببیند (پس از ورود — اجازه می‌خواهد)
        // A new account can still be read-only until the initial license
        // arrives. Never silently swallow a failed seed or write during prime.
        var readyBy = DateTime.UtcNow.AddSeconds(120);
        while ((host.Sync.Priming || !host.Permissions.Can(PumpYaqobi.Application.Security.Permission.EditData))
            && DateTime.UtcNow < readyBy) { Pump(win); Thread.Sleep(100); }
        var add = host.Debtors.AddDebtorAsync(debtor, "0700000001", false);
        Wait(win, add);
        if (!add.IsCompletedSuccessfully)
        {
            Console.WriteLine("✖ Synthetic debtor not committed: " + (add.Exception?.GetBaseException().GetType().Name ?? add.Status.ToString()));
            win.Close();
            return 1;
        }
        Console.WriteLine("✔ Synthetic debtor committed");
        var pubLive = false;
        _until = () =>
        {
            var f = AppSettings.Load();
            if (!CloudLink.IsDigitCode(f.CloudAccessCode)) return false;
            if (tag.Length > 0 && (host.Sync.LastOkAt is null || host.Sync.Queued > 0)) return false;
            //  و پوشهٔ سرورِ خانگی مالِ **همین حساب** شده باشد، نه کدِ بی‌حسابِ این کامپیوتر
            if (tag.Length > 0 && (f.ServerToken.Length == 0 || StationLink.NeedsMove(f))) return false;
            //  ⚠️ «جابه‌جا شد» با «عکسِ زنده در پوشهٔ تازه نشست» یکی نیست: پس از جابه‌جایی
            //  پوشهٔ تازه خالی است تا دورِ بعدِ ناشر — سنجه باید همان را هم ببیند.
            if (tag.Length > 0 && !HomeLiveIn(f.StationCode, f.ServerReadKey, debtor)) return false;
            //  و سرورِ حساب هم همان پوشه را به گوشی بگوید — همان «کدِ پمپ ⇒ پوشهٔ خانگی»
            if (tag.Length > 0 && JoinHome(f.CloudAccessCode) != f.StationCode) return false;
            if (pubLive) return true;
            //  عکسِ زندهٔ همین پمپ از درِ عمومیِ همان کد — همان راهی که گوشی می‌رود
            var r = Task.Run(() => Http.GetAsync(_pub + "/api/pump/public/live?code=" + f.CloudAccessCode)).GetAwaiter().GetResult();
            pubLive = r.IsSuccessStatusCode;
            return pubLive;
        };
        Loop(win, 3);
        var file = AppSettings.Load();
        Check("⛔ کدِ هشت‌رقمی خودش آمد (بی زدنِ «گرفتنِ کد»)", CloudLink.IsDigitCode(file.CloudAccessCode), file.CloudAccessCode);
        Check("عکسِ زندهٔ این پمپ با همان کد از سرورِ حساب خوانده می‌شود", pubLive);

        Wait(win, vm.GoAsync(account));
        Settle(win);
        Report(win, vm, account, shots, "k-profile" + (withPass ? "-pass" : ""));
        Check("پروفایل همان کد را نشان می‌دهد", account.AccessCodeDisplay == CloudLink.FormatAccessCode(file.CloudAccessCode),
              account.AccessCodeDisplay);

        var settings = vm.Sections.First(x => x.Id == "settings");
        var apps = (AppsSectionViewModel)settings.SubSections.First(x => x.Id == "apps");
        Wait(win, vm.GoAsync(settings));
        settings.ShowSubCommand.Execute(apps);
        for (var i = 0; i < 40; i++) Pump(win);
        Settle(win);
        Check("صفحهٔ «اپِ گوشی» همان کد را دارد", apps.ShareText.Contains(CloudLink.FormatAccessCode(file.CloudAccessCode))
              || apps.ShareText.Contains(file.CloudAccessCode), apps.ShareText.Replace("\n", " ⏎ "));
        using (var shot = win.CaptureRenderedFrame()) shot?.Save(Path.Combine(shots, "k-apps" + (withPass ? "-pass" : "") + ".png"));
        Console.WriteLine("  📷 " + Path.Combine(shots, "k-apps" + (withPass ? "-pass" : "") + ".png"));

        File.WriteAllText(Path.Combine(shots, "karcode" + (withPass ? "-pass" : "") + (tag.Length > 0 ? "-" + tag : "") + ".json"), JsonSerializer.Serialize(new
        {
            code = file.CloudAccessCode,
            display = CloudLink.FormatAccessCode(file.CloudAccessCode),
            pass = withPass ? "1405" : "",
            debtor,
            station = file.CloudStationCode,
            home = file.StationCode,
            email = a.Email,
            //  ⚠️ فقط سنجه: توکنِ حسابِ ساختگیِ همین پشتهٔ موقت، برای سنجیدنِ دفترِ همگام‌سازی
            access = tag.Length > 0 ? a.Access : "",
        }));
        win.Close();
        Console.WriteLine(_bad == 0 ? "✅ کدِ هشت‌رقمی آماده است" : $"❌ {_bad} ایراد");
        return _bad == 0 ? 0 : 1;
    }

    /// <summary>
    /// ══ پیگیرِ اشتراک — «به حساب VIP یک‌ساله دادم، برنامه گفت تمدید شد ولی قفل ماند» ══
    ///
    /// همان کارِ صاحبِ سامانه، با زمانِ واقعی و فقط تایمرِ خودِ برنامه:
    /// حسابِ تازه ⇒ آزمایشی ⇒ VIPِ یک‌ساله ⇒ تمدیدِ یک سالِ دیگر ⇒ دائمی ⇒
    /// لغو ⇒ آفلاین + VIPِ تازه ⇒ آنلاین. هر گام: پلن، روزِ مانده، و این‌که
    /// شش بخشِ اشتراکی واقعاً باز/بسته‌اند.
    ///
    ///     oldacct &lt;live.json&gt; &lt;پوشه&gt; subwatch real
    /// </summary>
    private static int SubWatch(string shots, Uri pub)
    {
        //  ⚠️ همان برنامهٔ واقعی: موتورِ همگام‌سازی (تپش و پیامِ «تمدید شد») هم روشن
        if (Environment.GetEnvironmentVariable("PUMP_SW_SYNC") == "1") SyncEngine.Disabled = false;
        //  ⚠️ «notrial»: همان حالِ گزارشِ صاحب ریپو — روزِ آزمایشی در پنل صفر، پس
        //  حسابِ تازه **هیچ** مجوزی ندارد، و بعد مدیر VIP می‌دهد.
        var noTrial = Environment.GetEnvironmentVariable("PUMP_SW_NOTRIAL") == "1";
        if (noTrial) Panel(HttpMethod.Patch, "/api/account-admin/account-config", new { pump_trial_days = "0" });
        var a = MakeAccount("sw-" + Guid.NewGuid().ToString("N")[..8] + "@example.com", withStation: true);
        SeatOnDisk(a, loginSkipped: false);
        var (win, vm, account) = Open();
        var acc = account;
        var sw = System.Diagnostics.Stopwatch.StartNew();

        bool Paid() => Entitlements.Paid.All(Entitlements.Allows);
        bool NonePaid() => !Entitlements.Paid.Any(Entitlements.Allows);
        void Step(string name, Func<bool> done, string what)
        {
            _until = () => { acc.RefreshAll(); return done(); };
            sw.Restart();
            Loop(win, 3);
            Report(win, vm, account, shots, "sw-" + name);
            Check($"⛔ {what} (پس از {sw.Elapsed.TotalSeconds:0} ثانیه)", done(),
                  $"{acc.SubPlanText} · {acc.PillText} · باز: {string.Join(",", Entitlements.Paid.Where(Entitlements.Allows))} · {CloudLink.LastBindWhy}");
        }

        if (noTrial)
        {
            Step("1-notrial", () => !acc.SubActive && NonePaid() && AppSettings.Load().CloudDeviceToken.Length > 0 && acc.SubStatus.Contains("خاموش"),
                 "آزمایشی در پنل خاموش ⇒ بی مجوز، و پروفایل همین را می‌گوید");
            Console.WriteLine("     ⓘ " + acc.SubStatus.Replace("\n", " ⏎ "));
        }
        else
            Step("1-trial", () => acc.SubActive && acc.VipDays >= 29 && Paid(), "حسابِ تازه آزمایشی گرفت و شش بخش باز است");

        var tenant = GrantTarget(a.Email);
        var year = DateTimeOffset.UtcNow.AddDays(365).ToUnixTimeMilliseconds();
        //  ⛔ همان لحظهٔ دادنِ VIP، سرور یک بار سکسکه می‌کند: گرفتنِ مجوز تا
        //  هفتاد ثانیه ۵۰۰ می‌دهد (بقیهٔ درها سالم). پیش از پیگیر، برنامه آن
        //  شکست را «رسید» می‌شمرد و آزمایشیِ کهنه ده دقیقه و بیشتر می‌ماند.
        var realNet = CloudLink.TestTransport!;
        var hiccupUntil = noTrial ? DateTime.MinValue : DateTime.UtcNow.AddSeconds(70);
        CloudLink.TestTransport = (req, ct) =>
            DateTime.UtcNow < hiccupUntil && req.RequestUri!.AbsolutePath == "/api/pump/device/license"
                ? Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError)
                  { Content = new StringContent("{\"error\":{\"code\":\"internal\",\"message\":\"خطای داخلی سرور\"}}", Encoding.UTF8, "application/json") })
                : realNet(req, ct);
        var g = Panel(HttpMethod.Post, "/api/account-admin/subs/pump/grant", new { tenantId = tenant, plan = "vip", endsAt = year });
        var subId = g.ValueKind == JsonValueKind.Object && g.TryGetProperty("subscription", out var gs) && gs.ValueKind == JsonValueKind.Object
            ? gs.GetProperty("id").ToString() : "";
        Check("پنل VIPِ یک‌ساله داد", subId.Length > 0, g.ToString());
        Step("2-vip-year", () => acc.SubKind == "VIP" && acc.VipDays >= 364 && Paid(),
             "VIPِ یک‌ساله با وجودِ سکسکهٔ سرور رسید و روزِ مانده را می‌گوید");
        Console.WriteLine("     ⓘ " + SubscriptionWatch.Line().Replace("\n", " ⏎ "));
        CloudLink.TestTransport = realNet;

        Panel(HttpMethod.Post, $"/api/account-admin/subs/pump/{subId}/extend", new { amount = 1, unit = "year" });
        Step("3-extend", () => acc.SubKind == "VIP" && acc.VipDays >= 729 && Paid(), "تمدیدِ یک سالِ دیگر رسید");

        Panel(HttpMethod.Post, $"/api/account-admin/subs/pump/{subId}/permanent", null);
        Step("4-permanent", () => acc.SubPermanent && Paid(), "دائمی رسید");

        Panel(HttpMethod.Post, $"/api/account-admin/subs/pump/{subId}/status", new { status = "cancelled" });
        Step("5-cancelled", NonePaid, "لغو رسید و شش بخش بسته شدند");

        //  آفلاین: مدیر همین حالا VIP می‌دهد ولی این کامپیوتر اینترنت ندارد
        var online = CloudLink.TestTransport;
        CloudLink.TestTransport = (_, _) => throw new HttpRequestException("offline");
        var g2 = Panel(HttpMethod.Post, "/api/account-admin/subs/pump/grant", new { tenantId = tenant, plan = "vip", endsAt = year });
        Check("پنل در حالِ آفلاینِ برنامه دوباره VIP داد", g2.ValueKind == JsonValueKind.Object);
        _until = null;
        sw.Restart();
        while (sw.Elapsed < TimeSpan.FromSeconds(70)) { Pump(win); Thread.Sleep(200); }
        acc.RefreshAll();
        Report(win, vm, account, shots, "sw-6-offline");
        Check("آفلاین: دفتر باز و بخش‌های اشتراکی همان حالِ پیش (بسته)", NonePaid());
        CloudLink.TestTransport = online;
        Step("7-online", () => acc.SubKind == "VIP" && acc.VipDays >= 364 && Paid(), "اینترنت برگشت ⇒ VIP خودش رسید و قفل‌ها باز شدند");
        Wait(win, vm.GoAsync(account));
        Report(win, vm, account, shots, "sw-8-profile");
        Check("پروفایل حرفِ پیگیر را نشان می‌دهد", account.WatchLine.Contains("یکی‌اند"), account.WatchLine);

        win.Close();
        if (noTrial) Panel(HttpMethod.Patch, "/api/account-admin/account-config", new { pump_trial_days = "30" });
        Console.WriteLine(_bad == 0 ? "✅ پیگیرِ اشتراک: همه رسید" : $"❌ {_bad} ایراد");
        return _bad == 0 ? 0 : 1;
    }

    private sealed record Acct(string Email, string UserId, string Access, string Refresh);

    /// <summary>حساب با خودِ API سرورِ حساب — نه با برنامه (برنامه آن را نساخته).</summary>
    private static Acct MakeAccount(string email, bool withStation)
    {
        var sentAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Post("/api/auth/register/start", new { name = "صاحبِ قدیمی", email, password = Pass, passwordConfirm = Pass, app = "pump" }, null);
        var code = CodeFor(email, sentAt);
        var v = Post("/api/auth/register/verify", new { email, code, app = "pump" }, null);
        var ticket = v.GetProperty("ticket").GetString()!;
        var ver = v.TryGetProperty("terms", out var t) && t.TryGetProperty("version", out var tv) ? tv.GetString() : "";
        var done = Post("/api/auth/register/complete", new
        {
            ticket, name = "صاحبِ قدیمی", password = Pass,
            terms = new { accepted = true, version = ver },
            //  ⚠️ دستگاهِ **دیگری** — این کامپیوتر نباید از همین‌جا وصل شود
            device = new { uid = "other-" + Guid.NewGuid().ToString("N")[..8], name = "old", platform = "windows" },
            app = "pump",
        }, null);
        var access = done.GetProperty("accessToken").GetString()!;
        var refresh = done.GetProperty("refreshToken").GetString()!;
        var uid = done.GetProperty("user").GetProperty("id").ToString();
        if (withStation) Post("/api/pump", new { name = "پمپِ قدیمی" }, access);
        Console.WriteLine($"     ⓘ حساب ساخته شد: {email} · پمپ؟ {withStation}");
        return new Acct(email, uid, access, refresh);
    }

    /// <summary>همان چیزی که نسخهٔ پیشین پس از ورود روی دیسک گذاشته بود — بی توکنِ دستگاه.</summary>
    private static void SeatOnDisk(Acct a, bool loginSkipped)
    {
        var f = AppSettings.Load();
        f.CloudAccountToken = a.Access;
        f.CloudRefreshToken = a.Refresh;
        f.CloudUserId = a.UserId;
        f.CloudEmail = a.Email;
        f.CloudDeviceToken = ""; f.CloudLicense = ""; f.CloudStationId = ""; f.CloudPublicKey = "";
        f.PumpStepDone = false;
        f.LoginSkipped = loginSkipped;
        f.Save();
        CloudLink.AccountHasStation = null;
    }

    private static (Avalonia.Controls.Window, MainViewModel, AccountSectionViewModel) Open(string pass = "")
    {
        var win = new MainWindow { Width = 1440, Height = 900 };
        win.Show(); Pump(win);
        var vm = (MainViewModel)win.DataContext!;
        if (pass.Length > 0) vm.Lock.Password = pass;
        LockIn.Wait(vm.Lock);
        Settle(win);
        //  صفحهٔ اول، نه پروفایل — کاربر فقط برنامه را باز کرده
        Wait(win, vm.GoAsync(vm.Sections.First(x => x.Id != "account" && x.Id != "chat")));
        return (win, vm, (AccountSectionViewModel)vm.Sections.First(s => s.Id == "account"));
    }

    /// <summary>همان دورِ شصت‌ثانیه‌ایِ پس‌زمینه، n بار.</summary>
    private static void Loop(Avalonia.Controls.Window win, int n)
    {
        if (_real)
        {
            //  هر «دور» تا ۷۵ ثانیهٔ واقعی؛ زودتر اگر شرطِ بندِ جاری رسید
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.Elapsed < TimeSpan.FromSeconds(75 * n) && !(_until?.Invoke() ?? false))
            { Pump(win); Thread.Sleep(200); }
            Console.WriteLine($"     ⓘ پس از {sw.Elapsed.TotalSeconds:0} ثانیهٔ واقعی");
            Settle(win);
            return;
        }
        var m = typeof(StationPublisher).GetMethod("CloudKeepAsync", BindingFlags.NonPublic | BindingFlags.Static)!;
        for (var i = 0; i < n; i++)
        {
            var t = (Task)m.Invoke(null, new object[] { CancellationToken.None, false })!;
            try { Wait(win, t); } catch { }
            if (t.Exception is { } ex) Console.WriteLine("     ⓘ دور خطا داد: " + ex.InnerException?.GetType().Name);
        }
        Settle(win);
    }

    private static bool Grant(string email, bool probeOnly) =>
        GrantTarget(email).Length > 0;

    private static string GrantTarget(string email)
    {
        var targets = Panel(HttpMethod.Get, "/api/account-admin/grant-targets?app=pump&q=" + Uri.EscapeDataString(email), null);
        return targets.ValueKind == JsonValueKind.Object && targets.TryGetProperty("items", out var it) && it.GetArrayLength() > 0
            ? it[0].GetProperty("tenantId").ToString() : "";
    }

    private static string Grant(string email)
    {
        var tenant = GrantTarget(email);
        if (tenant.Length == 0) return "";
        var g = Panel(HttpMethod.Post, "/api/account-admin/subs/pump/grant", new { tenantId = tenant, plan = "vip" });
        return g.ValueKind == JsonValueKind.Object && g.TryGetProperty("subscription", out var s) && s.ValueKind == JsonValueKind.Object
            ? s.GetProperty("id").ToString() : "";
    }

    private static void Report(Avalonia.Controls.Window win, MainViewModel vm, AccountSectionViewModel account,
                               string shots, string name)
    {
        account.RefreshAll();
        vm.TickLinkDot();
        Settle(win);
        var f = AppSettings.Load();
        Console.WriteLine($"     ⓘ سربرگ: {account.PillText} · پلن: {account.SubPlanText} · روز: {account.VipDays} · {account.SubKind}");
        Console.WriteLine($"     ⓘ چراغ: {vm.LinkDotBrushKey} · {vm.CloudDotReason}");
        Console.WriteLine($"     ⓘ پروفایل: LinkingNow={account.LinkingNow} · {account.LinkingLine}");
        Console.WriteLine($"     ⓘ دیسک: حساب={f.CloudAccountToken.Length > 0} دستگاه={f.CloudDeviceToken.Length > 0} مجوز={f.CloudLicense.Length > 0} پمپ={f.CloudStationId} · LastBindWhy={CloudLink.LastBindWhy}");
        using var shot = win.CaptureRenderedFrame();
        var path = Path.Combine(shots, name + ".png");
        shot?.Save(path);
        Console.WriteLine("  📷 " + path);
    }

    private static JsonElement Post(string path, object body, string? bearer)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, _pub + path)
        { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
        req.Headers.TryAddWithoutValidation("X-App-Id", CloudConfig.ApplicationId);
        if (bearer is not null) req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bearer);
        var res = Task.Run(() => Http.SendAsync(req)).GetAwaiter().GetResult();
        var text = Task.Run(() => res.Content.ReadAsStringAsync()).GetAwaiter().GetResult();
        if (!res.IsSuccessStatusCode) Console.WriteLine($"     ⓘ {path} ⇒ {(int)res.StatusCode} {text[..Math.Min(200, text.Length)]}");
        try { return JsonDocument.Parse(text).RootElement.Clone(); } catch { return default; }
    }

    private static JsonElement Panel(HttpMethod m, string path, object? body)
    {
        var req = new HttpRequestMessage(m, _panel + path);
        req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _panelToken);
        if (body is not null)
            req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        var res = Task.Run(() => Http.SendAsync(req)).GetAwaiter().GetResult();
        var text = Task.Run(() => res.Content.ReadAsStringAsync()).GetAwaiter().GetResult();
        if (!res.IsSuccessStatusCode) Console.WriteLine($"     ⓘ پنل {m} {path} ⇒ {(int)res.StatusCode} {text[..Math.Min(200, text.Length)]}");
        try { return JsonDocument.Parse(text).RootElement.Clone(); } catch { return default; }
    }

    private static string CodeFor(string email, long sentAt)
    {
        for (var i = 0; i < 120; i++)
        {
            if (File.Exists(_mailCodes))
                foreach (var line in File.ReadAllLines(_mailCodes).Reverse())
                {
                    try
                    {
                        var j = JsonDocument.Parse(line).RootElement;
                        if (j.GetProperty("at").GetInt64() + 2000 < sentAt) continue;
                        if (!j.GetProperty("to").GetString()!.Contains(email, StringComparison.OrdinalIgnoreCase)) continue;
                        var c = j.GetProperty("code").GetString() ?? "";
                        if (c.Length == 6) return c;
                    }
                    catch { }
                }
            Thread.Sleep(250);
        }
        return "";
    }

    private static void Pump(Avalonia.Controls.Window w)
    {
        for (var i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
    }

    private static void Settle(Avalonia.Controls.Window w)
    {
        for (var i = 0; i < 40; i++) { Pump(w); Thread.Sleep(5); }
    }

    private static void Wait(Avalonia.Controls.Window w, Task t)
    {
        for (var i = 0; i < 3000 && !t.IsCompleted; i++) { Pump(w); Thread.Sleep(5); }
        Settle(w);
    }
}
