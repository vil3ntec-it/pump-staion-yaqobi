using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PumpYaqobi.App.Services;
using PumpYaqobi.App.ViewModels;
using PumpYaqobi.App.ViewModels.Sections;
using PumpYaqobi.App.Views;
using PumpYaqobi.Services.Data;

namespace PumpYaqobi.UiTests;

/// <summary>رندر و آزمون فرم ایمیل و ثبت‌نام در پنجرهٔ واقعی برنامه.</summary>
internal static class LoginArtProbe
{
    private static int _bad;

    private static void Check(string what, bool ok, string? detail = null)
    {
        Console.WriteLine($"  {(ok ? "✔" : "✖")} {what}{(detail is null ? "" : " — " + detail)}");
        if (!ok) _bad++;
    }

    public static int Run()
    {
        var tmpDb = Path.Combine(Path.GetTempPath(), "pump-loginart-" + Guid.NewGuid().ToString("N"), "pump.db");
        AppHost.Start(tmpDb);
        //  ⛔ نصبِ تازه از ۱۴۰۵/۰۷/۰۷ **بی‌رمز** باز می‌شود و صفحهٔ قفل ندارد.
        //  این سنجه همان مسیرِ رمزدار را می‌سنجد، پس رمز را خودش می‌گذارد.
        if (AppHost.Current.Auth.NeedsFirstRun()) AppHost.Current.Auth.CreateFirstAdmin("1234");

        //  سنجه با نصبِ **پلن‌دار** می‌دود — وگرنه داشبورد و مفاد/ضرر و
        //  تاریخچه‌ها قفل‌اند و باز نمی‌شوند. شرحش در `FakeLicense`؛ خودِ
        //  قفل در بندِ ۱۷ی `verify` و در `EntitlementsTests` سنجیده می‌شود.
        FakeLicense.Grant();

        AppBuilder.Configure<PumpYaqobi.App.App>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        var win = new MainWindow { Width = 1440, Height = 900 };
        win.Show(); Pump(win);
        var vm = (MainViewModel)win.DataContext!;
        vm.Lock.Password = "1234"; LockIn.Wait(vm.Lock);
        for (var i = 0; i < 40; i++) Pump(win);

        var account = (AccountSectionViewModel)vm.Sections.First(s => s.Id == "account");

        // ── ۱) هیچ عکسی نمانده ────────────────────────────────────────────
        var go = vm.GoAsync(account);
        var timeout = Stopwatch.StartNew();
        while (!go.IsCompleted && timeout.Elapsed < TimeSpan.FromSeconds(20))
        {
            Pump(win);
            Thread.Sleep(1);
        }
        if (!go.IsCompletedSuccessfully) return 1;
        Pump(win);

        T Named<T>(string name) where T : Control =>
            win.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
        void Click(string name)
        {
            Named<Button>(name).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Pump(win);
        }
        void Shot(string name)
        {
            var path = Path.Combine(Path.GetTempPath(), $"pump-yaqobi-{name}.png");
            using var frame = win.CaptureRenderedFrame();
            Check("تصویر صفحه آماده است", frame is not null);
            frame?.Save(path);
        }

        var email = Named<TextBox>("IdentityEmail");
        var password = Named<TextBox>("RegistrationPassword");
        var next = Named<Button>("ContinueRegistration");
        Check("ورود با ایمیل تنها", email.IsEffectivelyVisible && !password.IsEffectivelyVisible);
        Check("نشان برداری", Named<Avalonia.Controls.Shapes.Path>("LoginMark").Data is not null);
        Shot("email");
        win.Width = 800;
        win.Height = 600;
        account.SetSignUpCommand.Execute("yes");
        Pump(win);
        Check("گام مشخصات", next.IsEffectivelyVisible && !password.IsEffectivelyVisible);
        Click("ContinueRegistration");
        Check("مشخصات خالی پذیرفته نمی‌شود", next.IsEffectivelyVisible && account.LoginStatus.Length > 0);
        Named<TextBox>("IdentityName").Text = "کاربر آزمون";
        email.Text = "operator@example.org";
        Pump(win);
        Click("ContinueRegistration");
        Check("گام رمز", password.IsEffectivelyVisible && !email.IsEffectivelyVisible && account.StepAccount);
        Shot("registration");
        Click("EditIdentity");
        Check("برگشت، ایمیل را نگه می‌دارد", email.IsEffectivelyVisible && email.Text == "operator@example.org");
        account.SetSignUpCommand.Execute("no");
        Pump(win);
        Check("ورود با رمز", password.IsEffectivelyVisible && email.IsEffectivelyVisible && !next.IsEffectivelyVisible);
        account.SetSignUpCommand.Execute("code");
        Pump(win);
        Check("برگشت به ورود با کد", email.IsEffectivelyVisible && !password.IsEffectivelyVisible);
        CheckCodeEntry(account);
        return _bad == 0 ? 0 : 1;
    }

    private static void CheckCodeEntry(AccountSectionViewModel account)
    {
        // Exercise the normal code request and rejected verification without a network call.
        int attempts = 0;
        string submitted = "";
        CloudLink.TestTransport = async (request, ct) =>
        {
            var path = request.RequestUri?.AbsolutePath;
            if (path == "/api/auth/pump/verify")
            {
                attempts++;
                using var json = System.Text.Json.JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
                submitted = json.RootElement.GetProperty("code").GetString() ?? "";
                return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.BadRequest)
                    { Content = new System.Net.Http.StringContent("""{"error":{"message":"invalid code","code":"invalid_code"}}""") };
            }
            return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK)
                { Content = new System.Net.Http.StringContent(path == "/api/auth/pump/request-code"
                    ? """{"request_id":"test","masked_email":"a***@example.org","resend_after":60}"""
                    : """{"state":"sent"}""") };
        };
        var view = new PumpYaqobi.App.Views.Sections.AccountSectionView { DataContext = account };
        var window = new Window { Width = 360, Height = 640, Content = view };
        window.Show();
        Pump(window);
        account.LoginEmail = "otp@example.org";
        account.AccountStepCommand.Execute(null);
        var timeout = Stopwatch.StartNew();
        while (!account.StepEmailCode && timeout.Elapsed < TimeSpan.FromSeconds(4)) { Pump(window); Thread.Sleep(5); }
        Check("code requested", account.StepEmailCode);
        Pump(window);
        var row = view.FindControl<Panel>("CodeBoxRow")!;
        var boxes = Enumerable.Range(0, 6).Select(i => view.FindControl<TextBox>("Code" + i)!).ToArray();
        Check("first digit takes focus", boxes[0].IsFocused);
        foreach (var width in new[] { 320, 420, 800, 360 })
        {
            window.Width = width;
            Pump(window);
            var parent = (Control)row.Parent!;
            var x = row.TranslatePoint(default, window)?.X ?? -1000;
            var card = view.FindControl<Border>("LoginCard")!;
            var center = card.TranslatePoint(new Point(card.Bounds.Width / 2, 0), window)?.X ?? -1000;
            Check($"card fits {width}", center >= card.Bounds.Width / 2 &&
                center + card.Bounds.Width / 2 <= window.ClientSize.Width + 1,
                $"center={center} width={card.Bounds.Width}");
            Check($"code fits {width}", row.IsEffectivelyVisible && row.Bounds.Left >= -1 &&
                  x >= -1 && x + row.Bounds.Width <= window.ClientSize.Width + 1 &&
                  row.Bounds.Right <= parent.Bounds.Width + 1 && boxes.All(b =>
                      b.Bounds.Left >= -1 && b.Bounds.Right <= row.Bounds.Width + 1 && b.Bounds.Width > 20) &&
                  boxes.Zip(boxes.Skip(1)).All(pair => pair.First.Bounds.Right < pair.Second.Bounds.Left),
                  $"parent={parent.Bounds.Width} row={row.Bounds.Width} cell={boxes[0].Bounds.Width} x={x}");
        }
        void Tap(PhysicalKey key)
        {
            window.KeyPressQwerty(key, RawInputModifiers.None);
            window.KeyReleaseQwerty(key, RawInputModifiers.None);
            Pump(window);
        }
        void Type(string s) { window.KeyTextInput(s); Pump(window); }
        bool Matches(string code) => account.CodeBoxes.Code == code && string.Concat(boxes.Select(b => b.Text)) == code;
        boxes[0].Focus();
        Type("۱"); Type("٢"); Type("3");
        Check("mixed digits advance", Matches("123") && boxes[3].IsFocused);
        Tap(PhysicalKey.Backspace);
        Check("backspace from an empty cell", Matches("12") && boxes[2].IsFocused);
        Tap(PhysicalKey.Backspace);
        Check("repeat backspace", Matches("1") && boxes[1].IsFocused);
        Tap(PhysicalKey.Backspace);
        Tap(PhysicalKey.Backspace);
        Check("backspace at start", Matches("") && boxes[0].IsFocused);
        account.CodeBoxes.Clear();
        Pump(window);
        boxes[0].Focus();
        window.KeyTextInput("1"); window.KeyTextInput("2"); window.KeyTextInput("3");
        Pump(window);
        Check("fast typing", Matches("123") && boxes[3].IsFocused);
        boxes[1].Focus();
        boxes[1].CaretIndex = 1;
        Type("۹");
        Check("replace one digit", Matches("193") && boxes[2].IsFocused);
        Tap(PhysicalKey.Delete);
        Check("delete current digit", Matches("19") && boxes[2].IsFocused);
        Type("a");
        Check("ignore non-digit", Matches("19") && boxes[2].IsFocused);
        account.Busy = true;
        int completed = 0;
        void Count() => completed++;
        account.CodeBoxes.Completed += Count;
        boxes[1].Focus();
        Type(" ۶۵-۴۳-۲۱ ");
        Check("replace from any cell once", Matches("654321") && completed == 1 && boxes[5].IsFocused);
        Tap(PhysicalKey.Backspace);
        Check("erase sixth digit", Matches("65432") && boxes[5].IsFocused);
        account.CodeBoxes.Clear();
        Pump(window);
        Check("clear resets entry", Matches("") && completed == 1 && boxes[0].IsFocused);
        // The headless window provides its own clipboard. Paste into a populated box.
        Type("8"); Type("7");
        boxes[0].Focus();
        boxes[0].CaretIndex = 1;
        window.Clipboard!.SetTextAsync("۱۲۳-٤٥٦").GetAwaiter().GetResult();
        boxes[0].Paste();
        Pump(window);
        Check("clipboard replaces existing digits once", Matches("123456") && completed == 2);
        account.Busy = false;
        Pump(window);
        using (var frame = window.CaptureRenderedFrame())
            frame?.Save(Path.Combine(Path.GetTempPath(), "pump-yaqobi-code.png"));
        account.CodeBoxes.Clear();
        Pump(window);
        Check("cleared after paste", Matches("") && boxes[0].IsFocused && completed == 2);
        account.CodeBoxes.Completed -= Count;
        foreach (var digit in "۱۲٣۴۵") Type(digit.ToString());
        Check("no incomplete verification", attempts == 0);
        Type("٦");
        timeout.Restart();
        while (account.Busy && timeout.Elapsed < TimeSpan.FromSeconds(4)) { Pump(window); Thread.Sleep(5); }
        Pump(window);
        Check("single verification and rejected code reset", attempts == 1 && submitted == "123456" &&
              !account.Busy && account.StepEmailCode && Matches("") && boxes[0].IsFocused);
        window.Close();
    }

    private static void Pump(Window w)
    {
        for (var i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
    }
}
