namespace PumpYaqobi.App.ViewModels.Sections;

/// <summary>
/// One reader per read-only report. SQLite's async API can execute synchronously.
/// Start from the UI thread, and publish only on that context, for this ledger.
/// </summary>
internal sealed class LatestReportRead
{
    private CancellationTokenSource? _request;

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
