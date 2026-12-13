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
        if (_account is not null) _account.PropertyChanged -= OnAccountChanged;
        _account = account;
        if (_account is not null) _account.PropertyChanged += OnAccountChanged;
        SetRegistrationPage(false);
    }

    private void OnAccountChanged(object? sender, PropertyChangedEventArgs e)
    {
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

    private bool _codeBusy;
    private bool _codeHooked;

    private TextBox?[] CodeCells()
    {
        var boxes = new TextBox?[ViewModels.CodeBoxesViewModel.Size];
        for (var i = 0; i < boxes.Length; i++) boxes[i] = this.FindControl<TextBox>("Code" + i);
        return boxes;
    }

    private void HookCodeBoxes()
    {
        //  ⚠️ یک بار: صفحه با هر بار دیده شدن دوباره به درخت می‌چسبد و
        //  بی این، هر بار یک شنوندهٔ تازه روی هر کادر می‌نشست.
        if (_codeHooked) return;
        var boxes = CodeCells();
        _codeHooked = true;
        for (var i = 0; i < boxes.Length; i++)
        {
            if (boxes[i] is not { } box) continue;
            var index = i;
            box.TextChanged += (_, _) => OnCodeTyped(index, box);
        }
    }

    private void OnCodeTyped(int index, TextBox box)
    {
        //  ⚠️ نگهبانِ بازگشت: نوشتنِ ویومدل روی کادر دوباره همین را صدا می‌زند
        if (_codeBusy) return;
        if (DataContext is not ViewModels.Sections.AccountSectionViewModel vm) return;

        _codeBusy = true;
        try
        {
            var next = vm.CodeBoxes.Put(index, box.Text);
            var boxes = CodeCells();
            if (next >= 0 && next < boxes.Length) boxes[next]?.Focus();
        }
        finally { _codeBusy = false; }
    }
}
