using PumpYaqobi.App.Update;
using Xunit;

namespace PumpYaqobi.Tests;

public class PortableUpdateTests
{
    private static readonly UpdateInfo Release = new(true, "3.1.304", "3.1.305",
        "https://example.invalid/PumpYaqobi-Setup.exe", 42, null, true);

    [Fact]
    public void PortableUpdateUsesMatchingVersionAndSignedManifest()
    {
        var portable = PortableUpdate.Package(Release);
        Assert.True(portable.Available);
        Assert.False(portable.IsSmallPackage);
        Assert.EndsWith("/portable-v3.1.305/PumpYaqobi-Portable.exe", portable.DownloadUrl);
        Assert.EndsWith("/portable-v3.1.305/SHA256SUMS.txt", portable.SumsUrl);
        Assert.True(UpdateService.AllowedUrl(portable.DownloadUrl));
    }

    [Fact]
    public void PrivateTestBuildRequiresItsOwnPortableAsset()
    {
        var privateBuild = Release with { IsTester = true };
        Assert.False(PortableUpdate.Package(privateBuild).Available);
        var portable = privateBuild with { DownloadUrl = "https://example.invalid/PumpYaqobi-Portable.exe" };
        Assert.Equal(portable, PortableUpdate.Package(portable));
    }
}
