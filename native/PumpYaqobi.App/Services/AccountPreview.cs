using System.Net;
using System.Net.Sockets;

namespace PumpYaqobi.App.Services;

/// <summary>Only the bundled viewer is served, on loopback while the QR window is open.
/// Account keys stay in the browser fragment. No file access, API proxy or ledger routes.</summary>
public sealed class AccountPreview : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly string _prefix;

    public static bool CanShow(string link) =>
        link.StartsWith(AcctView.DefaultBase, StringComparison.Ordinal)
        && Uri.TryCreate(link, UriKind.Absolute, out var uri)
        && (uri.Fragment.StartsWith("#d=", StringComparison.Ordinal)
            || uri.Fragment.StartsWith("#s=", StringComparison.Ordinal));

    public AccountPreview()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        _prefix = $"http://127.0.0.1:{port}/{Guid.NewGuid():N}/";
        try
        {
            _listener.Prefixes.Add(_prefix);
            _listener.Start();
            _ = ServeAsync();
        }
        catch { _listener.Close(); throw; }
    }

    public string UrlFor(string link)
    {
        if (!CanShow(link)) throw new ArgumentException(nameof(link));
        return _prefix + new Uri(link).Fragment;
    }

    private async Task ServeAsync()
    {
        while (_listener.IsListening)
        {
            try
            {
                var ctx = await _listener.GetContextAsync().ConfigureAwait(false);
                using var response = ctx.Response;
                if (ctx.Request.HttpMethod != "GET" || ctx.Request.RawUrl != new Uri(_prefix).AbsolutePath)
                {
                    response.StatusCode = 404;
                    continue;
                }
                using var html = typeof(AccountPreview).Assembly.GetManifestResourceStream("PumpYaqobi.AccountView.html")!;
                response.ContentType = "text/html; charset=utf-8";
                response.Headers["Cache-Control"] = "no-store";
                response.Headers["Referrer-Policy"] = "no-referrer";
                response.Headers["X-Frame-Options"] = "DENY";
                response.ContentLength64 = html.Length;
                await html.CopyToAsync(response.OutputStream).ConfigureAwait(false);
            }
            catch (ObjectDisposedException) { return; }
            catch (HttpListenerException) when (!_listener.IsListening) { return; }
            catch (IOException) { /* Browser cancelled a transfer. */ }
            catch (HttpListenerException) { /* Browser disconnected. */ }
        }
    }

    public void Dispose() => _listener.Close();
}
