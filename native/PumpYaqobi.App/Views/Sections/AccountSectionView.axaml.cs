using System;
using System.ComponentModel;
using Avalonia.Input;
using Avalonia.Interactivity;
using PumpYaqobi.App.Services;
using PumpYaqobi.App.ViewModels.Sections;
using Avalonia;
using Avalonia.Controls;

namespace PumpYaqobi.App.Views.Sections;

/// <summary>
/// ══ پروفایل — و صفحهٔ ورودی که کلِ پنجره را می‌گیرد ═════════════════════════
/// خواستهٔ صریحِ صاحب ریپو (۱۴۰۵/۰۶/۲۹): «این لاگین تمام صفحه باشد و کلِ صفحه
/// را بگیرد… فقط همین را نشان بده در صفحه، نه بخش‌ها باشند نه غیره.»
///
/// ⚠️ «تمامِ صفحه» با XAML تنها نمی‌شود: خودِ صفحه‌ها داخلِ یک
/// <see cref="ScrollViewer"/> و یک <c>StackPanel</c> می‌نشینند، پس بلندیشان
/// **خودکار** است و کادرِ ورود فقط به اندازهٔ محتوایش بلند می‌شد. بلندیِ قابِ
/// پنجره را از خودِ <see cref="TopLevel"/> می‌گیریم و روی همان می‌نشانیم.
/// ⚠️ و این کار **بی هیچ شنوندهٔ چیدمانی** است (قاعدهٔ سرعت):
/// فقط با عوض شدنِ اندازهٔ پنجره خبر می‌رسد.
/// </summary>
public partial class AccountSectionView : UserControl
{
    private TopLevel? _top;

    private AccountSectionViewModel? _account;
    private bool _editingCredentials;

    public AccountSectionView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => BindAccount(DataContext as AccountSectionViewModel);
    }

    private void BindAccount(AccountSectionViewModel? account)
    {
        if (_account == account) return;
        if (_account is not null)
        {
            _account.PropertyChanged -= OnAccountChanged;
            _account.CodeBoxes.Cleared -= FocusFirstCode;
        }
        _account = account;
        if (_account is not null)
        {
            _account.PropertyChanged += OnAccountChanged;
            _account.CodeBoxes.Cleared += FocusFirstCode;
        }
        SetRegistrationPage(false);
    }

    private void OnAccountChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AccountSectionViewModel.StepEmailCode)) FocusFirstCode();
        if (e.PropertyName is nameof(AccountSectionViewModel.IsSignUp)
            or nameof(AccountSectionViewModel.IsCodeLogin) or nameof(AccountSectionViewModel.StepAccount)
            or nameof(AccountSectionViewModel.ShowLoginPage))
            SetRegistrationPage(false);
    }

    private void SetRegistrationPage(bool credentials)
    {
        var registration = _account is { IsSignUp: true, IsCodeLogin: false };
        _editingCredentials = registration && credentials;
        IdentityFields.IsVisible = !_editingCredentials;
        ContinueRegistration.IsVisible = registration && !_editingCredentials;
        CredentialFields.IsVisible = !registration || _editingCredentials;
        EditIdentity.IsVisible = _editingCredentials;
    }

    private void OnIdentityKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || _account is not { Busy: false } account) return;
        e.Handled = true;
        if (account.IsCodeLogin || !account.IsSignUp)
        {
            if (account.AccountStepCommand.CanExecute(null)) account.AccountStepCommand.Execute(null);
        }
        else if (sender == IdentityName)
            IdentityEmail.Focus();
        else
            ContinueToPassword(account);
    }

    private void OnContinueRegistration(object? sender, RoutedEventArgs e)
    {
        if (_account is { Busy: false } account) ContinueToPassword(account);
    }

    private void ContinueToPassword(AccountSectionViewModel account)
    {
        var invalidEmail = LoginRules.BadEmail(account.LoginEmail) is not null;
        if (invalidEmail || (account.LoginName ?? "").Trim().Length < 2)
        {
            // The existing command reports its normal validation error before any request.
            account.AccountStepCommand.Execute(null);
            (invalidEmail ? IdentityEmail : IdentityName).Focus();
            return;
        }
        account.LoginStatus = "";
        SetRegistrationPage(true);
        RegistrationPassword.Focus();
    }

    private void OnEditIdentity(object? sender, RoutedEventArgs e)
    {
        SetRegistrationPage(false);
        IdentityEmail.Focus();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        BindAccount(DataContext as AccountSectionViewModel);
        _top = TopLevel.GetTopLevel(this);
        if (_top is null) return;
        _top.PropertyChanged += OnTopChanged;
        FillHeight();
        HookCodeBoxes();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_top is not null) _top.PropertyChanged -= OnTopChanged;
        _top = null;
        BindAccount(null);
        base.OnDetachedFromVisualTree(e);
    }

    private void OnTopChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TopLevel.ClientSizeProperty) FillHeight();
    }

    private void FillHeight()
    {
        if (this.FindControl<Border>("LoginPage") is not { } page || _top is null) return;
        var h = _top.ClientSize.Height;
        if (h > 0) page.MinHeight = Math.Max(h, 480);
    }

    // ══ شش خانهٔ کد — فقط فوکوس ══════════════════════════════════════════
    //
    //  ⛔ **هیچ تصمیمی این‌جا نیست.** «این نویسه رقم است؟ چسباندن بود؟ چند
    //  رقم شد؟» همه در `CodeBoxesViewModel` است و آزمون دارد. این‌جا فقط
    //  همان چیزی انجام می‌شود که فقط صفحه می‌تواند: جابه‌جا کردنِ فوکوس.
    //
    //  ⚠️ `Text` عمداً `OneWay` است: اگر دوطرفه بود، متنِ خامِ کادر (که
    //  می‌تواند رقمِ فارسی یا شش رقمِ چسبانده باشد) مستقیم در ویومدل
    //  می‌نشست و نرمال‌سازی دور می‌خورد.

    private bool _codeHooked;

    private void FocusFirstCode()
    {
        var account = _account;
        if (account is not { IsCodeLogin: true, StepEmailCode: true }) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_account == account && Code0.IsEffectivelyVisible && account.CodeBoxes.Code.Length == 0)
                Code0.Focus();
        });
    }

    private void HookCodeBoxes()
    {
        //  ⚠️ یک بار: صفحه با هر بار دیده شدن دوباره به درخت می‌چسبد و
        //  بی این، هر بار یک شنوندهٔ تازه روی هر کادر می‌نشست.
        if (_codeHooked) return;
        TextBox[] boxes = { Code0, Code1, Code2, Code3, Code4, Code5 };
        _codeHooked = true;
        for (var i = 0; i < boxes.Length; i++)
        {
            var box = boxes[i];
            var index = i;
            // Handle editing before the native caret changes. Backspace on an
            // empty TextBox never raises TextChanged.
            box.AddHandler(KeyDownEvent, (_, e) =>
            {
                if (e.Key is not (Key.Back or Key.Delete) || e.KeyModifiers != KeyModifiers.None
                    || _account is not { IsCodeLogin: true, StepEmailCode: true } vm) return;
                e.Handled = true;
                boxes[vm.CodeBoxes.Erase(index, e.Key == Key.Back)].Focus();
            }, RoutingStrategies.Tunnel);
            box.AddHandler(TextInputEvent, (_, e) =>
            {
                if (_account is not { IsCodeLogin: true, StepEmailCode: true } vm) return;
                e.Handled = true;
                if (LoginRules.Digits(e.Text).Length > 0)
                    boxes[vm.CodeBoxes.Put(index, e.Text)].Focus();
            }, RoutingStrategies.Tunnel);

            // Clipboard and accessibility edits may bypass TextInput. Ignore
            // queued notifications for values already written by the binding.
            box.PastingFromClipboard += (_, _) => box.SelectAll();
            box.TextChanged += (_, _) =>
            {
                if (_account is not { IsCodeLogin: true, StepEmailCode: true } vm) return;
                var code = vm.CodeBoxes;
                var raw = box.Text ?? "";
                if (raw == code.Cell(index)) return;
                var next = raw.Length == 0 ? code.Erase(index, false) : code.Put(index, raw);
                box.SetCurrentValue(TextBox.TextProperty, code.Cell(index));
                boxes[next].Focus();
            };
        }
    }
}
