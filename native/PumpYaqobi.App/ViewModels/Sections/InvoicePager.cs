using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PumpYaqobi.App.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;

namespace PumpYaqobi.App.ViewModels.Sections;

public sealed partial class InvoicePager : ObservableObject
{
    private readonly AppHost _host;
    private InvoiceService.Position? _first, _last;
    private CancellationTokenSource? _reading;
    private Func<Invoice, bool>? _test;
    private Action<List<Invoice>>? _show;
    private InvoiceStatus? _status;
    public InvoicePager(AppHost host) => _host = host;
    [ObservableProperty] private bool _hasPrevious;
    [ObservableProperty] private bool _hasNext;
    [ObservableProperty] private bool _busy;
    public Task Current { get; private set; } = Task.CompletedTask;

    public void Clear()
    {
        _reading?.Cancel();
        HasPrevious = HasNext = false;
        _first = _last = null;
        _show = null;
        _test = null;
    }

    public Task Filter(InvoiceStatus? status, Func<Invoice, bool>? test, Action<List<Invoice>> show)
    {
        Clear();
        (_status, _test, _show) = (status, test, show);
        return Current = Fetch(null, false);
    }

    [RelayCommand] private Task PreviousAsync() => HasPrevious ? Current = Fetch(_first, true) : Task.CompletedTask;
    [RelayCommand] private Task NextAsync() => HasNext ? Current = Fetch(_last, false) : Task.CompletedTask;

    private async Task Fetch(InvoiceService.Position? anchor, bool reverse)
    {
        _reading?.Cancel();
        using var cancel = _reading = new CancellationTokenSource();
        var (service, ledger, status, test) = (_host.Invoices, _host.DbPath, _status, _test);
        Busy = true;
        try
        {
            if (test != null && anchor is null) await Task.Delay(80, cancel.Token);
            var page = await Task.Run(() => service.ReadWindow(status, test, anchor, reverse, cancel.Token), cancel.Token);
            if (cancel.IsCancellationRequested || ledger != _host.DbPath) return;
            var rows = page.Rows;
            _first = rows.Count == 0 ? null : new(rows[0].InvoiceNumber, rows[0].Id);
            _last = rows.Count == 0 ? null : new(rows[^1].InvoiceNumber, rows[^1].Id);
            HasNext = page.HasNext && _last.HasValue;
            HasPrevious = page.HasPrevious && _first.HasValue;
            _show?.Invoke(rows);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        finally { if (_reading == cancel) { _reading = null; Busy = false; } }
    }
}

internal sealed class InvoiceRateTotals
{
    public int Pending, Approved, Count;
    public decimal Liters, Loss, Gain;
    public void Add(InvRateRowViewModel row)
    {
        if (!row.Approved) { Pending++; return; }
        Approved++;
        if (!row.HasDiff) return;
        Count++;
        Liters += row.Liters;
        Loss += row.Loss;
        Gain += row.Gain;
    }

    public static InvoiceRateTotals Read(InvoiceService service, CancellationToken ct)
    {
        var totals = new InvoiceRateTotals();
        service.VisitRates(v => totals.Add(new InvRateRowViewModel(v, 0, 0m)), ct);
        return totals;
    }
}
