using System.Net;
using System.Net.Http;
using PumpYaqobi.App.Services;
using Xunit;

namespace PumpYaqobi.Tests;

public class AccountPreviewTests
{
    [Fact]
    public async Task EmbeddedPageServesOnlyHtmlAndKeepsTheAccountKeyInTheFragment()
    {
        var link = AcctView.ShortUrl(AcctLive.Fragment("pump1", "c7", "abcdef0123456789abcd", 1234));
        Assert.True(AccountPreview.CanShow(link));
        Assert.False(AccountPreview.CanShow("https://yaqobipump.top/kar/#s=abc"));
        Assert.False(AccountPreview.CanShow("https://example.com/view/#s=abc"));
        using var preview = new AccountPreview();
        var local = new Uri(preview.UrlFor(link));
        Assert.True(local.IsLoopback);
        Assert.Equal(new Uri(link).Fragment, local.Fragment);
        Assert.DoesNotContain("abcdef0123456789abcd", local.PathAndQuery);
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false });
        using var res = await client.GetAsync(local);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True(res.Headers.CacheControl!.NoStore);
        var html = await res.Content.ReadAsStringAsync();
        Assert.Contains("ro=1", html);
        Assert.Contains(CloudConfig.BaseUrl, html);
        Assert.DoesNotContain("abcdef0123456789abcd", html);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(new Uri(local, "data"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync(local, null)).StatusCode);
    }
}
