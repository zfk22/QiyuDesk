$ErrorActionPreference = 'Stop'
$source = $PSScriptRoot
$testDir = Join-Path $source ('isolated-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testDir | Out-Null
Get-ChildItem -LiteralPath $source -File | Where-Object {
    $_.Extension -in '.cs','.ico','.xaml' -or $_.Name -eq 'build.ps1'
} | Copy-Item -Destination $testDir
& (Join-Path $testDir 'build.ps1') -Isolated
Set-Location -LiteralPath $testDir
$exe = Join-Path $testDir 'Qiyu.exe'
$qa = Join-Path $testDir 'qa-config'
New-Item -ItemType Directory -Path $qa | Out-Null
$state = Join-Path $qa 'state.txt'
$gate = Join-Path $testDir 'ready.flag'
$started = Join-Path $testDir 'starter.txt'
$launcher = Join-Path $testDir 'TestLauncher.exe'

# Only the off-screen QA executable and this temporary launcher enter the test job.
# Start the application AFTER assigning the launcher, so there is no timing race.
@'
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
internal static class TestLauncher
{
    static int Main()
    {
        string root = AppDomain.CurrentDomain.BaseDirectory;
        for (int n = 0; !File.Exists(Path.Combine(root, "ready.flag")); n++)
        {
            if (n > 500) return 2;
            Thread.Sleep(20);
        }
        using (var p = Process.Start(new ProcessStartInfo(Path.Combine(root, "Qiyu.exe"),
                                                          "--startup --verify-start") {
            WorkingDirectory = root, UseShellExecute = false
        }))
            File.WriteAllText(Path.Combine(root, "starter.txt"), p.Id.ToString());
        return 0;
    }
}
'@ | Set-Content -LiteralPath (Join-Path $testDir 'TestLauncher.cs') -Encoding UTF8
$compiler = "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $compiler /nologo /target:winexe /platform:x64 /out:TestLauncher.exe TestLauncher.cs
if ($LASTEXITCODE) {throw 'Test launcher build failed'}

Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
public static class QiyuJobTest
{
    [DllImport("kernel32.dll", SetLastError=true)] static extern IntPtr CreateJobObject(IntPtr attrs, string name);
    [DllImport("kernel32.dll", SetLastError=true)] static extern bool SetInformationJobObject(IntPtr j, int cls, byte[] bytes, int n);
    [DllImport("kernel32.dll", SetLastError=true)] static extern bool AssignProcessToJobObject(IntPtr j, IntPtr p);
    [DllImport("kernel32.dll", SetLastError=true)] static extern bool IsProcessInJob(IntPtr p, IntPtr j, out bool result);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int n);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int message, IntPtr w, IntPtr l);
    public static int Owner(IntPtr h) { int pid; GetWindowThreadProcessId(h,out pid); return pid; }
    public static IntPtr Create(bool allowIndependent)
    {
        IntPtr job = CreateJobObject(IntPtr.Zero,null);
        if(job==IntPtr.Zero) throw new Win32Exception();
        // JOBOBJECT_EXTENDED_LIMIT_INFORMATION, x64. KILL_ON_JOB_CLOSE plus optional BREAKAWAY_OK.
        byte[] data = new byte[144];
        BitConverter.GetBytes(allowIndependent ? 0x2800 : 0x2000).CopyTo(data,16);
        if(SetInformationJobObject(job,9,data,data.Length)) return job;
        int error=Marshal.GetLastWin32Error();
        CloseHandle(job);
        throw new Win32Exception(error);
    }
    public static void Add(IntPtr j, IntPtr p)
    {
        if(!AssignProcessToJobObject(j,p)) throw new Win32Exception();
    }
    public static bool Inside(IntPtr j, IntPtr p)
    {
        bool inside;
        if(!IsProcessInJob(p,j,out inside)) throw new Win32Exception();
        return inside;
    }
}
'@
function Wait-QiyuCheck([string]$label,[scriptblock]$test,[int]$limit=12000) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        [System.Windows.Forms.Application]::DoEvents()
        if (& $test) {
            "PASS $label" | Tee-Object -FilePath (Join-Path $testDir 'launch.log') -Append
            return
        }
        Start-Sleep -Milliseconds 25
    } while ($timer.ElapsedMilliseconds -lt $limit)
    throw "Check failed in $testDir ($label)"
}
# Allow the off-screen app to replace a snapshot while the harness reads the previous one.
function Read-QiyuSnapshot([string]$path) {
    $file = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read,
                          [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
    try {
        $reader = [IO.StreamReader]::new($file, [Text.Encoding]::UTF8)
        try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
    } finally { $file.Dispose() }
}
function Read-QiyuSurface {
    try {
        $values = (Read-QiyuSnapshot $state).Split('|')
        if ($values.Count -eq 3 -and [long]$values[0] -ne 0 -and [int]$values[1] -gt 0) {return $values}
    } catch {}
    return @('0','0','0')
}
function Stop-QiyuFixture($main,[IntPtr]$window) {
    if ($main -and !$main.HasExited -and $main.Path -eq $exe -and [QiyuJobTest]::Owner($window) -eq $main.Id) {
        $null = [QiyuJobTest]::PostMessage($window,0x10,[IntPtr]::Zero,[IntPtr]::Zero)
    }
}

function Test-QiyuLifetime([bool]$allowIndependent) {
    $handle = [IntPtr]::Zero
    $main = $null
    $helper = $null
    $surface = New-Object System.Windows.Forms.Form
    $surface.ShowInTaskbar = $false
    $surface.StartPosition = 'Manual'
    $surface.Location = New-Object Drawing.Point(-16500,-16500)
    $null = [QiyuJobTest]::ShowWindow($surface.Handle,4)
    [IO.File]::WriteAllText((Join-Path $testDir 'mock-handle.txt'),$surface.Handle.ToInt64().ToString())
    [IO.File]::WriteAllText((Join-Path $qa 'layout.xml'),'<Config><initialized>true</initialized><autoDesk>true</autoDesk><opacity>63</opacity></Config>')
    foreach ($name in @('ready.flag','starter.txt','qa-config\state.txt','qa-config\last-start.txt')) {
        $old = Join-Path $testDir $name
        if (Test-Path -LiteralPath $old) {Remove-Item -LiteralPath $old}
    }
    $job = [QiyuJobTest]::Create($allowIndependent)
    try {
        $starter = Start-Process -FilePath $launcher -WorkingDirectory $testDir -WindowStyle Hidden -PassThru
        [QiyuJobTest]::Add($job,$starter.Handle)
        [IO.File]::WriteAllText($gate,'go')
        Wait-QiyuCheck 'test launcher finished inside its job' { $starter.HasExited -and $starter.ExitCode -eq 0 }
        $firstId = [int][IO.File]::ReadAllText($started)
        Wait-QiyuCheck 'mock icons protected' {
            [int](Read-QiyuSurface)[1] -gt 0 -and ![QiyuJobTest]::IsWindowVisible($surface.Handle)
        } 16000
        $parts = Read-QiyuSurface
        $handle = [IntPtr][long]$parts[0]
        $main = Get-Process -Id ([QiyuJobTest]::Owner($handle))
        $helper = Get-Process -Id ([int]$parts[1])
        if ($main.Path -ne $exe -or $helper.Path -ne $exe) {throw 'Unexpected fixture executable'}
        $mainInside = [QiyuJobTest]::Inside($job,$main.Handle)
        $guardInside = [QiyuJobTest]::Inside($job,$helper.Handle)
        $expectInside = !$allowIndependent
        "Allowed $allowIndependent / bootstrap $firstId / main $($main.Id) inside $mainInside / guard $($helper.Id) inside $guardInside"
        Wait-QiyuCheck 'main and helper obey launcher policy' {
            $mainInside -eq $expectInside -and $guardInside -eq $expectInside -and
            ($firstId -eq $main.Id) -eq $expectInside -and $parts[2] -eq '63'
        } 600
        if ($allowIndependent) {
            if (![QiyuJobTest]::CloseHandle($job)) {throw 'Job close failed'}
            $job = [IntPtr]::Zero
            Wait-QiyuCheck 'fresh startup report from surviving panel' {
                $report = Join-Path $qa 'last-start.txt'
                if (!(Test-Path -LiteralPath $report)) {return $false}
                $lines = Get-Content -LiteralPath $report
                $lines -contains 'Desktop True' -and $lines -contains 'Guard True' -and
                $lines -contains ('Process '+$main.Id) -and $lines -contains 'Launch independent'
            }
            Wait-QiyuCheck 'both processes remain active and mock icons stay hidden' {
                !$main.HasExited -and !$helper.HasExited -and [QiyuJobTest]::IsWindowVisible($handle) -and
                ![QiyuJobTest]::IsWindowVisible($surface.Handle) -and [int](Read-QiyuSurface)[1] -eq $helper.Id
            }
            $second = Start-Process -FilePath $exe -ArgumentList '--startup','--verify-start' -WorkingDirectory $testDir -WindowStyle Hidden -PassThru
            Wait-QiyuCheck 'duplicate startup exits without creating another desktop' {
                $second.HasExited -and $second.ExitCode -eq 0 -and
                @((Get-Process -Name Qiyu -ErrorAction SilentlyContinue) | Where-Object Path -eq $exe).Count -eq 2
            }
        }
        Stop-QiyuFixture $main $handle
        Wait-QiyuCheck 'manual exit ends both processes and restores icons' {
            $main.HasExited -and $main.ExitCode -eq 0 -and $helper.HasExited -and [QiyuJobTest]::IsWindowVisible($surface.Handle)
        }
    } finally {
        Stop-QiyuFixture $main $handle
        if ($job -ne [IntPtr]::Zero) {$null = [QiyuJobTest]::CloseHandle($job)}
        $surface.Dispose()
        if ($main) {$main.Dispose()}
        if ($helper) {$helper.Dispose()}
        if ($starter) {$starter.Dispose()}
    }
}
try {
    Test-QiyuLifetime $true
    Test-QiyuLifetime $false
    "Completed in $testDir"
} finally {
    Set-Location -LiteralPath $source
}
