using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Built with Windows' .NET Framework compiler; the embedded applications include their own .NET runtimes.
internal static class PortableLauncher
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool probe = args.Contains("--integrity");
        try
        {
            string arch = NativeAmd64() && !args.Contains("--portable-x86") ? "x64" : "x86";
            string hash = arch == "x64" ? Payload.X64 : Payload.X86;
            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PumpYaqobi-USB");
            string runtime = Path.Combine(root, arch + "-" + hash.Substring(0, 16));
            string stamp = hash + "\n" + Environment.MachineName + "\n" + Path.GetFullPath(runtime);
            if (!Ready(runtime, stamp))
            {
                Action extract = () => Prepare(root, runtime, arch, hash, stamp);
                if (probe) extract();
                else WithProgress(extract);
            }
            if (!probe)
            {
                string data = Directory.CreateDirectory(Path.Combine(root, "data")).FullName;
                using (new FileStream(Path.Combine(data, ".write-" + Guid.NewGuid().ToString("N")),
                    FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
            }

            string exe = Path.Combine(runtime, "PumpYaqobi.exe");
            var start = new ProcessStartInfo(exe, string.Join(" ", args.Where(a => a != "--portable-x86").Select(Quote)))
            {
                WorkingDirectory = runtime, UseShellExecute = false
            };
            start.EnvironmentVariables["PUMP_PORTABLE_FILENAME"] = Path.GetFileName(Assembly.GetExecutingAssembly().Location);
            using (var child = Process.Start(start))
            {
                if (!probe) return 0;
                child.WaitForExit();
                return child.ExitCode;
            }
        }
        catch (Exception ex)
        {
            if (!probe)
                MessageBox.Show("نسخهٔ قابل‌حمل باز نشد. فضای خالی و اجازهٔ نوشتن در پوشهٔ کنار فایل را بررسی کنید."
                    + Environment.NewLine + ex.Message, "پمپ یعقوبی", MessageBoxButtons.OK, MessageBoxIcon.Error);
            else Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    [DllImport("kernel32.dll")]
    private static extern bool IsWow64Process2(IntPtr process, out ushort processMachine, out ushort nativeMachine);

    private static bool NativeAmd64()
    {
        try
        {
            ushort processMachine, nativeMachine;
            using (var current = Process.GetCurrentProcess())
                if (IsWow64Process2(current.Handle, out processMachine, out nativeMachine))
                    return nativeMachine == 0x8664;
        }
        catch (EntryPointNotFoundException) { }
        return Environment.Is64BitOperatingSystem && string.Equals(
            Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") ??
            Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"), "AMD64", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasRuntime(string dir)
    {
        return File.Exists(Path.Combine(dir, "PumpYaqobi.exe"))
            && File.Exists(Path.Combine(dir, "PumpYaqobi.dll")) && File.Exists(Path.Combine(dir, "coreclr.dll"));
    }

    private static bool Ready(string dir, string stamp)
    {
        string marker = Path.Combine(dir, "portable.ready");
        return HasRuntime(dir) && File.Exists(marker) && File.ReadAllText(marker) == stamp;
    }

    private static bool CompleteCopy(ZipArchive zip, string runtime)
    {
        if (!HasRuntime(runtime)) return false;
        string prefix = Path.GetFullPath(runtime) + Path.DirectorySeparatorChar;
        foreach (var entry in zip.Entries)
        {
            if (entry.Name.Length == 0) continue;
            string file = Path.GetFullPath(Path.Combine(runtime, entry.FullName));
            if (!file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
            var info = new FileInfo(file);
            if (!info.Exists || info.Length != entry.Length) return false;
        }
        return true;
    }

    private static void Prepare(string root, string runtime, string arch, string hash, string stamp)
    {
        using (var mutex = new Mutex(false, @"Local\PumpYaqobi-USB-" + hash))
        {
            try { mutex.WaitOne(); } catch (AbandonedMutexException) { }
            try
            {
                if (Ready(runtime, stamp)) return;
                Directory.CreateDirectory(root);
                string stage = Directory.CreateDirectory(Path.Combine(root, ".extract-" + Guid.NewGuid().ToString("N"))).FullName;
                try
                {
                    using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(arch))
                    {
                        using (var sha = SHA256.Create())
                        {
                            string actual = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
                            if (!string.Equals(actual, hash, StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException("فایل هنگام کپی ناقص شده است. آن را دوباره کپی کنید.");
                        }
                        stream.Position = 0;
                        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                        {
                            if (CompleteCopy(zip, runtime))
                            {
                                File.WriteAllText(Path.Combine(runtime, "portable.ready"), stamp);
                                return;
                            }
                            zip.ExtractToDirectory(stage);
                        }
                    }
                    if (!HasRuntime(stage)) throw new InvalidDataException("بستهٔ برنامه کامل نیست.");
                    File.WriteAllText(Path.Combine(stage, "portable.ready"), stamp);
                    if (Directory.Exists(runtime))
                        Directory.Move(runtime, runtime + ".previous-" + Guid.NewGuid().ToString("N"));
                    Directory.Move(stage, runtime);
                }
                finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
            }
            finally { mutex.ReleaseMutex(); }
        }
    }

    private static void WithProgress(Action extract)
    {
        Exception failure = null;
        Application.EnableVisualStyles();
        using (var box = new Form { Text = "آماده‌سازی نسخهٔ قابل‌حمل پمپ یعقوبی", Width = 380, Height = 88,
            StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog,
            ControlBox = false, RightToLeft = RightToLeft.Yes })
        {
            box.Controls.Add(new ProgressBar { Dock = DockStyle.Fill, Style = ProgressBarStyle.Marquee });
            box.Shown += async delegate {
                try { await Task.Run(extract); } catch (Exception ex) { failure = ex; }
                finally { box.Close(); }
            };
            Application.Run(box);
        }
        if (failure != null) throw failure;
    }

    // Windows CommandLineToArgvW quoting, including paths ending in a backslash.
    private static string Quote(string arg)
    {
        if (arg.Length > 0 && !arg.Any(c => char.IsWhiteSpace(c) || c == '"')) return arg;
        var result = new StringBuilder("\"");
        int slashes = 0;
        foreach (char c in arg)
        {
            if (c == '\\') { slashes++; continue; }
            result.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
            slashes = 0;
        }
        return result.Append('\\', slashes * 2).Append('"').ToString();
    }
}
