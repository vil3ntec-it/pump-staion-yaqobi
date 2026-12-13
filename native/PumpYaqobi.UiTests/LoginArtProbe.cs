using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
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
        return _bad == 0 ? 0 : 1;
    }

    private static void Pump(Window w)
    {
        for (var i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
    }
}
