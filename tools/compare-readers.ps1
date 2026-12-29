# Opens the same PDF in Pagelet, Okular and SumatraPDF and measures each the same way. Child processes are counted.
#   First page: from starting the exe until the magenta band at the top of page 1 is visible in its window.
#   Memory and CPU: once the reader has settled. The first run of each reader is a warm-up and not counted.
# Prepare: ./native/build.sh, publish src/Pagelet to artifacts/publish, and run the explicit test Samples.Write.
# Windows open on the real desktop, but may stay behind others. Readers already open are not touched or counted.
param(
    [string[]]$Pdf = @('text-100.pdf', 'text-3000.pdf'),
    [int]$Runs = 5,
    [int]$SettleSeconds = 2,
    [string]$Okular = "$env:ProgramFiles\Okular\bin\okular.exe",
    [string]$Sumatra = "$env:LOCALAPPDATA\SumatraPDF\SumatraPDF.exe"
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$sumatraData = Join-Path $root 'artifacts\sumatra-data' # keeps the benchmark out of the user's own SumatraPDF settings
New-Item -ItemType Directory -Force $sumatraData | Out-Null

$env:PAGELET_HOME = Join-Path $root 'artifacts\pagelet-data' # the same for Pagelet, and away from a window that is already open

$readers = @(
    @{ Name = 'Pagelet'; Exe = "$root\artifacts\publish\Pagelet.exe"; Folder = "$root\artifacts\publish"; Arguments = '"{0}"' }
    @{ Name = 'Okular'; Exe = $Okular; Folder = Split-Path (Split-Path $Okular); Arguments = '"{0}"' }
    @{ Name = 'SumatraPDF'; Exe = $Sumatra; Folder = Split-Path $Sumatra; Arguments = "-appdata `"$sumatraData`" `"{0}`"" }
) | Where-Object { Test-Path $_.Exe }

Add-Type -ReferencedAssemblies System.Drawing @'
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

public static class ReaderWindow
{
    delegate bool EnumProc(IntPtr window, IntPtr parameter);
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);

    static IntPtr Find(int processId)
    {
        var found = IntPtr.Zero;
        EnumWindows((window, _) =>
        {
            int owner;
            Rect rect;
            GetWindowThreadProcessId(window, out owner);
            // Large enough to be the main window, not a splash screen or helper.
            if (owner == processId && IsWindowVisible(window) && GetWindowRect(window, out rect) && rect.Right - rect.Left > 400 && rect.Bottom - rect.Top > 400) found = window;
            return found == IntPtr.Zero;
        }, IntPtr.Zero);
        return found;
    }

    // Reads the window's own content, so it works while covered by others and never captures them.
    static bool ShowsMagenta(IntPtr window)
    {
        Rect rect;
        if (!GetWindowRect(window, out rect) || rect.Bottom <= rect.Top) return false;
        using (var content = new Bitmap(rect.Right - rect.Left, rect.Bottom - rect.Top, PixelFormat.Format32bppRgb))
        {
            using (var graphics = Graphics.FromImage(content))
            {
                var dc = graphics.GetHdc();
                PrintWindow(window, dc, 2); // 2 = PW_RENDERFULLCONTENT: what the desktop shows, also for GPU-drawn windows
                graphics.ReleaseHdc(dc);
            }
            // The band is as wide as the page text, so the column in the middle of the window crosses it.
            var found = 0;
            for (var y = 0; y < content.Height; y += 4)
            {
                var pixel = content.GetPixel(content.Width / 2, y);
                if (pixel.R > 200 && pixel.G < 60 && pixel.B > 200) found++;
            }
            return found >= 5;
        }
    }

    public static bool WaitForFirstPage(int processId, int timeoutMs)
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < timeoutMs)
        {
            var window = Find(processId);
            if (window != IntPtr.Zero && ShowsMagenta(window)) return true;
            Thread.Sleep(1);
        }
        return false;
    }
}
'@
[ReaderWindow]::SetProcessDPIAware() | Out-Null

# Windows reuses process ids, so a stale parent id can point at our process: anything older than the launch is not ours.
function Get-Tree([int]$Id, [datetime]$Launched) {
    $recent = Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId, CreationDate | Where-Object { $_.CreationDate -ge $Launched }
    $ids = @($Id)
    for ($i = 0; $i -lt $ids.Count; $i++) { $ids += @($recent | Where-Object { $_.ParentProcessId -eq $ids[$i] } | ForEach-Object { [int]$_.ProcessId }) }
    Get-Process -Id $ids -ErrorAction SilentlyContinue | Where-Object { $_.StartTime -ge $Launched }
}

function Get-Median($Values) { ($Values | Sort-Object)[[int][Math]::Floor($Values.Count / 2)] }

function Measure-Open($Reader, [string]$Path) {
    # Or the PDF opens where the last run left it, and with the tabs of earlier runs.
    Remove-Item "$env:PAGELET_HOME\documents.json", "$env:PAGELET_HOME\session.json" -ErrorAction SilentlyContinue
    Set-Content "$sumatraData\SumatraPDF-settings.txt" "RestoreSession = false`nRememberOpenedFiles = false`nCheckForUpdates = false"
    $launched = Get-Date
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $process = Start-Process $Reader.Exe -ArgumentList ($Reader.Arguments -f $Path) -PassThru
    $shown = [ReaderWindow]::WaitForFirstPage($process.Id, 30000)
    $elapsed = $clock.ElapsedMilliseconds
    try {
        if (-not $shown) { throw "$($Reader.Name) did not show the first page within 30 s." }
        Start-Sleep $SettleSeconds
        $tree = Get-Tree $process.Id $launched
        if (-not $tree) { throw "$($Reader.Name) handed the file to a copy that was already running: close that one first." }
        $cpu = ($tree | Measure-Object CPU -Sum).Sum
        Start-Sleep 2
        $tree | ForEach-Object { $_.Refresh() }
        [pscustomobject]@{
            FirstPage = $elapsed
            Private = ($tree | Measure-Object PrivateMemorySize64 -Sum).Sum / 1MB
            WorkingSet = ($tree | Measure-Object WorkingSet64 -Sum).Sum / 1MB
            IdleCpu = (($tree | Measure-Object CPU -Sum).Sum - $cpu) * 1000 / 2
        }
    }
    finally {
        Get-Tree $process.Id $launched | Stop-Process -Force -ErrorAction SilentlyContinue
    }
}

$results = foreach ($name in $Pdf) {
    $path = Join-Path $root "artifacts\samples\$name"
    $samples = @{}
    # Readers take turns, so a slow moment of the machine doesn't hit only one of them.
    foreach ($run in 0..$Runs) {
        foreach ($reader in $readers) {
            $sample = Measure-Open $reader $path
            if ($run -gt 0) { $samples[$reader.Name] += @($sample) }
        }
    }

    foreach ($reader in $readers) {
        $own = $samples[$reader.Name]
        [pscustomobject]@{
            Pdf = $name
            Reader = $reader.Name
            'First page, ms' = Get-Median $own.FirstPage
            'Range, ms' = "$(($own.FirstPage | Measure-Object -Minimum).Minimum)-$(($own.FirstPage | Measure-Object -Maximum).Maximum)"
            'Private, MB' = [Math]::Round((Get-Median $own.Private), 1)
            'Working set, MB' = [Math]::Round((Get-Median $own.WorkingSet), 1)
            'Idle CPU, ms/s' = [Math]::Round((Get-Median $own.IdleCpu), 1)
            'On disk, MB' = [Math]::Round((Get-ChildItem $reader.Folder -Recurse -File | Where-Object Extension -ne '.pdb' | Measure-Object Length -Sum).Sum / 1MB, 1)
        }
    }
}

$results | Format-Table -AutoSize | Out-String -Width 200