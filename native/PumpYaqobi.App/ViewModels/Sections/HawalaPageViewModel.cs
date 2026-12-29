using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PumpYaqobi.App.Controls;
using PumpYaqobi.App.Services;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;

namespace PumpYaqobi.App.ViewModels.Sections;

// ══ ⛽ تیل چکنهٔ حواله — صفحهٔ جداگانه روی حسابِ قرض‌دار (۱۴۰۵/۰۷/۲۵) ═══════════════
// خواستهٔ صاحب ریپو: «در حسابِ هر قرض‌دار، بغلِ کشوییِ فیصدی، بخشی به اسمِ تیل چکنهٔ
// حواله باشد؛ بزنم صفحهٔ جدید بیاید، حواله را ثبت کنم، و هر چه تیل از آن حواله رفت کم
// شود… ۷۰ درصد که رفت و وقتی تمام شد، نقطهٔ سرخ.» و «در ورق‌ها هم که آن حواله زده
// می‌شود از همان‌جا کم شود… برای هر قرض‌دار مالِ خودش.»
// ⚠️ برداشت‌ها نوشته نمی‌شوند، شمرده می‌شوند: ردیف‌های همین حساب با همین شمارهٔ حواله
// (دستی یا از ورق). شرح: ‎HawalaCalc‎.

public sealed partial class HawalaItemViewModel : ObservableObject
{
    private readonly HawalaPageViewModel _page;

    public HawalaItemViewModel(HawalaQuota q, IReadOnlyList<HawalaCalc.Take> takes, HawalaPageViewModel page,
                               DebtStatusInfo? account = null)
    {
        Entity = q; _page = page;
        _takes = takes;
        _status = HawalaCalc.FromTakings(q, takes, account);
        _litersEdit = Shamsi.Money(q.Liters);
    }

    public HawalaQuota Entity { get; }
    private readonly IReadOnlyList<HawalaCalc.Take> _takes;
    private IReadOnlyList<HawalaTakeViewModel>? _details;
    public IReadOnlyList<HawalaTakeViewModel> Takings =>
        _details ??= _takes.Select(t => new HawalaTakeViewModel(t)).ToList();
    public IReadOnlyList<HawalaTakeViewModel>? VisibleTakings => IsOpen ? Takings : null;
    private HawalaCalc.Status _status;

    public string Title => "حوالهٔ " + Entity.Number + (string.IsNullOrWhiteSpace(Entity.Note) ? "" : " — " + Entity.Note);
    public string DateText => "ثبت: " + (Entity.DateShamsi ?? "—");
    public string TotalText => Shamsi.Money(_status.Total) + " لیتر";
    public string UsedText => Shamsi.Money(_status.Used) + " لیتر";
    public string LeftText => IsBurned
        ? "0 لیتر (" + Shamsi.Money(_status.Left) + " لیتر سوخت)"
        : Shamsi.Money(Math.Max(0m, _status.Left)) + " لیتر"
          + (_status.Left < 0m ? " (" + Shamsi.Money(-_status.Left) + " بیشتر رفت)" : "");
    public bool IsBurned => _status.State == HawalaCalc.State.Burned;
    public string ShareText => Shamsi.Money(Math.Round(_status.Share * 100m, 0)) + "٪ رفت";
    public double SharePercent => IsBurned ? 100d : (double)Math.Clamp(_status.Share * 100m, 0m, 100m);
    public bool Alert => _status.Alert;
    public bool IsDone => _status.State is HawalaCalc.State.Done or HawalaCalc.State.Burned;
    public string StateText => _status.State switch
    {
        HawalaCalc.State.Done => "🔴 تمام شد",
        HawalaCalc.State.Burned => "🔴 تمام شد — قرض‌دار دیگر تیل ندارد، مانده سوخت",
        HawalaCalc.State.Warn => "🔴 ۷۰٪ رفت — کم مانده",
        _ => "🟢 باز",
    };
    public string StateBrushKey => _status.Alert ? "Pump.Danger" : "Pump.Ok";
    public string TakeCountText => _takes.Count == 0 ? "هنوز برداشتی نشده" : Shamsi.Money(_takes.Count) + " برداشت";
    public bool HasTakings => _takes.Count > 0;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(VisibleTakings))] private bool _isOpen;
    [ObservableProperty] private string _litersEdit;

    [RelayCommand] private void Toggle() => IsOpen = !IsOpen;
    [RelayCommand] private Task DeleteAsync() => _page.DeleteAsync(this);
    [RelayCommand] private Task SaveLitersAsync() => _page.SaveLitersAsync(this, LitersEdit);
}

public sealed class HawalaTakeViewModel
{
    public HawalaTakeViewModel(HawalaCalc.Take t) { Liters = t.Liters; Date = t.Date; Name = t.Name; }
    public decimal Liters { get; }
    public string Date { get; }
    public string Name { get; }
    public string LitersText => Shamsi.Money(Liters) + " لیتر";
}

public sealed partial class HawalaPageViewModel : ObservableObject
{
    private readonly AppHost _host;
    private readonly DebtSectionViewModel _section;

    public HawalaPageViewModel(AppHost host, PersonViewModel person, AccountViewModel acct, DebtSectionViewModel section)
    {
        _host = host; _section = section; Account = acct;
        Title = "⛽ تیل چکنهٔ حواله — " + person.Name
              + (acct.Entity.MainOfDebtorId is null ? " · 📄 " + acct.Title : "");
    }

    public AccountViewModel Account { get; }
    public string Title { get; }
    public ObservableCollection<HawalaItemViewModel> Items { get; } = new();
    public bool IsEmpty => Items.Count == 0;

    [ObservableProperty] private string _newNumber = "";
    [ObservableProperty] private string _newLiters = "";
    [ObservableProperty] private string _newNote = "";

    public string SummaryText
    {
        get
        {
            if (Items.Count == 0) return "";
            var open = Items.Count(i => !i.IsDone);
            var alerts = Items.Count(i => i.Alert);
            return Shamsi.Money(Items.Count) + " حواله · " + Shamsi.Money(open) + " باز"
                   + (alerts > 0 ? " · 🔴 " + Shamsi.Money(alerts) + " کم‌مانده یا تمام" : "");
        }
    }

    private long _request;

    public async Task LoadAsync()
    {
        var request = ++_request;
        var (ledger, service, entity) = (_host.DbPath, _host.Hawalas, Account.Entity);
        var id = entity.Id;
        var summary = Account.HawalaRequest;
        bool Obsolete() => request != _request || ledger != _host.DbPath || !ReferenceEquals(Account.Entity, entity);

        var qs = await Task.Run(() => service.ListAsync(id));
        if (Obsolete()) return;
        var takes = qs.Count == 0 ? null : await Task.Run(() => service.ReadTakesAsync(id, qs));
        if (Obsolete()) return;

        var acct = HawalaCalc.ForMode(_host.Debt.Status(new[] { entity }), entity.Mode);
        var sorted = await Task.Run(() => qs
            .Select(q => new HawalaItemViewModel(q, takes!.Ordered(q.Number), this, acct))
            .OrderByDescending(i => i.Alert && !i.IsDone).ThenBy(i => i.IsDone).ThenBy(i => i.Entity.SortIndex).ToList());
        if (Obsolete()) return;
        var open = Items.Where(i => i.IsOpen).Select(i => i.Entity.Id).ToHashSet();
        Items.Clear();
        foreach (var item in sorted)
        {
            item.IsOpen = open.Contains(item.Entity.Id);
            Items.Add(item);
        }
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(SummaryText));
        if (summary == Account.HawalaRequest)
            Account.ApplyHawalaSummary(sorted.Count, sorted.Any(i => i.Alert));
        else
            await Account.LoadHawalaAsync();
    }

    [RelayCommand]
    private Task AddAsync() => CrashGuard.RunAsync("ثبتِ حواله", async () =>
    {
        var liters = Shamsi.Num(NewLiters);
        var err = await _host.Hawalas.AddAsync(Account.Entity.Id, NewNumber, liters, NewNote);
        if (err is not null) { _host.Toast(err, ToastKind.Warn); return; }
        _host.Toast("حوالهٔ " + HawalaCalc.Norm(NewNumber) + " ثبت شد", ToastKind.Ok);
        NewNumber = ""; NewLiters = ""; NewNote = "";
        await LoadAsync();
    });

    public Task SaveLitersAsync(HawalaItemViewModel it, string text) => CrashGuard.RunAsync("مقدارِ حواله", async () =>
    {
        var v = Shamsi.Num(text);
        if (v <= 0m) { _host.Toast("مقدارِ تیلِ حواله باید بیشتر از صفر باشد", ToastKind.Warn); return; }
        if (v == it.Entity.Liters) return;
        await _host.Hawalas.UpdateAsync(it.Entity.Id, v, it.Entity.Note);
        await LoadAsync();
    });

    public Task DeleteAsync(HawalaItemViewModel it) => CrashGuard.RunAsync("حذفِ حواله", async () =>
    {
        if (!await Dialogs.ConfirmAsync("حذفِ حواله",
                "«" + it.Title + "» از فهرستِ حواله‌ها برداشته شود؟ ردیف‌های حساب دست نمی‌خورند.")) return;
        await _host.Hawalas.DeleteAsync(it.Entity.Id);
        await LoadAsync();
    });

    [RelayCommand] private Task CloseAsync() => _section.CloseOverlayAsync();
}
