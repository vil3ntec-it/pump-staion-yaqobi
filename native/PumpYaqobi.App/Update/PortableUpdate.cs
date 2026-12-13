using System.Diagnostics;
using PumpYaqobi.Services.Data;

namespace PumpYaqobi.App.Update;

public static class PortableUpdate
{
    internal const string FileName = "PumpYaqobi-Portable.exe";

    internal static string? LauncherPath
    {
        get
        {
            var data = DataHome.PortableRoot(AppContext.BaseDirectory);
            if (data is null) return null;
            var name = Environment.GetEnvironmentVariable("PUMP_PORTABLE_FILENAME");
            if (string.IsNullOrWhiteSpace(name) || Path.GetFileName(name) != name ||
                !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = FileName;
            return Path.Combine(Directory.GetParent(data)!.Parent!.FullName, name);
        }
    }

    internal static UpdateInfo Select(UpdateInfo info)
    {
        if (!info.Available || LauncherPath is null) return info;
        return Package(info);
    }

    public static UpdateInfo Package(UpdateInfo info)
    {
        if (info.IsTester)
        {
            // A private tester release must come from the station's authorized feed.
            if (Uri.TryCreate(info.DownloadUrl, UriKind.Absolute, out var uri) &&
                uri.Segments.Last().Equals(FileName, StringComparison.OrdinalIgnoreCase)) return info;
            return info with { Available = false, DownloadUrl = null, Problem = "بستهٔ قابل‌حملِ این نسخهٔ آزمایشی برای این حساب عرضه نشده است." };
        }
        var tag = "portable-v" + Uri.EscapeDataString(info.LatestVersion);
        var release = "https://github.com/vil3ntec-it/pump-staion-yaqobi/releases/download/" + tag + "/";
        return info with { DownloadUrl = release + FileName, SumsUrl = release + "SHA256SUMS.txt", SizeBytes = 0, IsSmallPackage = false };
    }

    internal static bool Apply(FileStream verified, string launcher, string? targetVersion, Action<ProcessStartInfo> start)
    {
        var metadata = FileVersionInfo.GetVersionInfo(verified.Name);
        if (metadata.ProductName != "Pump Yaqobi Portable" || !Version.TryParse(targetVersion, out var target) ||
            metadata.FileMajorPart != target.Major || metadata.FileMinorPart != target.Minor ||
            metadata.FileBuildPart != target.Build || metadata.FilePrivatePart != Math.Max(0, target.Revision)) return false;
        if (File.Exists(launcher) && FileVersionInfo.GetVersionInfo(launcher).ProductName != metadata.ProductName)
            return false;

        var staged = launcher + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                verified.CopyTo(output);
                output.Flush(true);
            }
            File.Move(staged, launcher, overwrite: true);
            UpdateService.MarkPending(targetVersion);
            start(new ProcessStartInfo(launcher, "--after-update") {
                UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(launcher)!
            });
            return true;
        }
        finally { if (File.Exists(staged)) File.Delete(staged); }
    }
}
