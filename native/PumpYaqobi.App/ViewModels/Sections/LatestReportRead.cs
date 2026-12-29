namespace PumpYaqobi.App.ViewModels.Sections;

/// <summary>
/// One reader per read-only report. SQLite's async API can execute synchronously.
/// Start from the UI thread, and publish only on that context, for this ledger.
/// </summary>
internal sealed class LatestReportRead
{
    private CancellationTokenSource? _request;

    // The reader still runs on every activation. A Reset destroys every
    // realized Avalonia row, even when sorting and all displayed values
    // are unchanged. In that case only rebind the action/print payloads.
    public static void Publish<T, TView>(BulkRows<TView> target, IReadOnlyList<T> rows,
        Func<T, int, TView> make, Func<TView, T, bool> same, Action<TView, T>? rebind = null)
    {
        if (target.Count == rows.Count)
        {
            var i = 0;
            while (i < rows.Count && same(target[i], rows[i])) i++;
            if (i == rows.Count)
            {
                if (rebind != null)
                    for (int j = 0; j < rows.Count; j++) rebind(target[j], rows[j]);
                return;
            }
        }
        using (target.Batch())
        {
            target.Clear();
            for (int i = 0; i < rows.Count; i++) target.Add(make(rows[i], i + 1));
        }
    }

    public async Task<T?> ReadAsync<T>(Func<string> currentLedger, Func<CancellationToken, Task<T>> read)
        where T : class
    {
        var ledger = currentLedger();
        _request?.Cancel();
        using var source = _request = new CancellationTokenSource();
        var token = source.Token;
        try
        {
            var rows = await Task.Run(() => read(token), token);
            return !token.IsCancellationRequested && currentLedger() == ledger ? rows : null;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return null; }
        finally { if (ReferenceEquals(source, _request)) _request = null; }
    }
}
