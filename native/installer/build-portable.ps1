param([Parameter(Mandatory)][string]$ReleaseDir, [Parameter(Mandatory)][version]$Version)
$ErrorActionPreference = 'Stop'
$release = (Resolve-Path -LiteralPath $ReleaseDir).Path
$x64 = Join-Path $release 'PumpYaqobi-Windows.zip'
$x86 = Join-Path $release 'PumpYaqobi-Windows-x86.zip'
$generated = Join-Path ([IO.Path]::GetTempPath()) ("pump-payload-" + [guid]::NewGuid().ToString('N') + ".cs")
try {
    $metadata = @"
using System.Reflection;
[assembly: AssemblyVersion("$Version")]
[assembly: AssemblyFileVersion("$Version")]
[assembly: AssemblyProduct("Pump Yaqobi Portable")]
internal static class Payload {
    public const string X64 = "$((Get-FileHash -LiteralPath $x64).Hash)";
    public const string X86 = "$((Get-FileHash -LiteralPath $x86).Hash)";
}
"@
    [IO.File]::WriteAllText($generated, $metadata)
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (!(Test-Path $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
    & $compiler /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ /utf8output "/out:$release\PumpYaqobi-Portable.exe" "/win32icon:$PSScriptRoot\..\PumpYaqobi.App\Assets\app.ico" /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /reference:System.Windows.Forms.dll "/resource:$x64,x64" "/resource:$x86,x86" "$PSScriptRoot\PortableLauncher.cs" $generated
    if ($LASTEXITCODE) { throw "Portable launcher compilation failed ($LASTEXITCODE)" }
} finally { Remove-Item -LiteralPath $generated -ErrorAction SilentlyContinue }
