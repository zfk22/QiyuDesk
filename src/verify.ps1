$ErrorActionPreference='Stop'
$base=$PSScriptRoot
$testDir=Join-Path $base ("isolated-"+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testDir | Out-Null
Get-ChildItem -LiteralPath $base -File | Where-Object {$_.Extension -in '.cs','.ico','.xaml' -or $_.Name -eq 'build.ps1'} | Copy-Item -Destination $testDir
& (Join-Path $testDir 'build.ps1') -Isolated
Set-Location -LiteralPath $testDir
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System;
using System.Runtime.InteropServices;
public class QyTestHost{
 [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr a,IntPtr b);
 [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int mode);
}
'@
$qa=Join-Path $testDir 'qa-config'
New-Item -ItemType Directory $qa | Out-Null
$stateFile=Join-Path $qa 'state.txt'
$layout=Join-Path $qa 'layout.xml'
$map=Join-Path $testDir 'mock-handle.txt'
$exe=Join-Path $testDir 'Qiyu.exe'
$current=$null
function Invoke-TestPump([int]$ms){
 $watch=[Diagnostics.Stopwatch]::StartNew()
 while($watch.ElapsedMilliseconds -lt $ms){[System.Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 15}
}
function Require-State([string]$desc,[scriptblock]$condition,[int]$timeout=10000){
 $watch=[Diagnostics.Stopwatch]::StartNew()
 while($watch.ElapsedMilliseconds -lt $timeout){
 [System.Windows.Forms.Application]::DoEvents()
 if(&$condition){"PASS $desc" | Tee-Object -FilePath ./qa.log -Append;return}
 Start-Sleep -Milliseconds 25
 }
 throw "Failure $desc"
}
function New-TestSurface{
 $form=New-Object System.Windows.Forms.Form
 $form.ShowInTaskbar=$false;$form.StartPosition='Manual'
 $form.Location=New-Object Drawing.Point(-12000,-12000)
 $null=[QyTestHost]::ShowWindow($form.Handle,4)
 [IO.File]::WriteAllText($map,$form.Handle.ToInt64().ToString())
 return $form
}
function Read-TestState {
 try{ $s=[IO.File]::ReadAllText($stateFile).Split('|');if($s.Count -ne 3){return @('0','0','0')};return $s }catch{return @('0','0','0')}
}
function Read-Arrangement {
 $result=Join-Path $qa ("arrangement-"+$current.Id+".txt")
 if(Test-Path -LiteralPath $result){return [IO.File]::ReadAllText($result)}
 return ''
}
function Start-TestProcess([switch]$Arrange){
 [IO.File]::WriteAllText($stateFile,"0|0|0")
 $extraArgs=if($Arrange){'--arrange-test'}else{'--qa'}
 $script:current=Start-Process -FilePath $exe -ArgumentList $extraArgs -WorkingDirectory $testDir -WindowStyle Hidden -PassThru
 Require-State 'app started' { (Read-TestState)[0] -ne '0' -and !$current.HasExited }
}
function Exit-TestProcess{
 $window=[IntPtr][long](Read-TestState)[0]
 if($window -eq [IntPtr]::Zero){throw 'No window to close'}
 $null=[QyTestHost]::PostMessage($window,0x0010,[IntPtr]::Zero,[IntPtr]::Zero)
 Require-State 'clean shutdown' {$current.HasExited -and $current.ExitCode -eq 0}
}
function Test-Visible($surface){return [QyTestHost]::IsWindowVisible($surface.Handle)}
'<Config><initialized>true</initialized><autoDesk>true</autoDesk><compact>false</compact><opacity>63</opacity></Config>' | Set-Content -LiteralPath $layout -Encoding utf8
$surf1=New-TestSurface
$surf2=$null
try{
 [IO.File]::WriteAllText($map,'0')
 [IO.File]::WriteAllText($stateFile,'0|0|0')
 $current=Start-Process -FilePath $exe -ArgumentList '--startup' -WorkingDirectory $testDir -WindowStyle Hidden -PassThru
 Require-State 'login before Explorer waits hidden' { $h=[IntPtr][long](Read-TestState)[0];$h -ne [IntPtr]::Zero -and ![QyTestHost]::IsWindowVisible($h) -and !$current.HasExited }
 [IO.File]::WriteAllText($map,$surf1.Handle.ToInt64().ToString())
 Require-State 'late desktop connects and reveals panel without manual action' { $h=[IntPtr][long](Read-TestState)[0];$h -ne [IntPtr]::Zero -and [QyTestHost]::IsWindowVisible($h) -and !(Test-Visible $surf1) -and [int](Read-TestState)[1] -gt 0 } 14000
 $extra=Start-Process -FilePath $exe -ArgumentList '--startup' -WorkingDirectory $testDir -WindowStyle Hidden -PassThru
 Require-State 'duplicate login instance exits' {$extra.HasExited -and $extra.ExitCode -eq 0}
 Invoke-TestPump 650
 Require-State 'duplicate login does not pop up existing panel' {!(Test-Path (Join-Path $qa 'awake.txt'))}
 Exit-TestProcess
 Require-State 'login shutdown restores icon layer' {Test-Visible $surf1}
 Start-TestProcess -Arrange
 Require-State 'resized and deleted categories saved by a running process' {(Read-Arrangement) -match '^5\|True\|[0-9]'}
 $arrangement=Read-Arrangement
 Require-State 'icon layer hidden' {!(Test-Visible $surf1) -and [int](Read-TestState)[1] -gt 0}
 $second=Start-Process -FilePath $exe -WorkingDirectory $testDir -WindowStyle Hidden -PassThru
 Require-State 'duplicate exits and signals original' {$second.HasExited -and (Test-Path (Join-Path $qa 'awake.txt'))}
 Exit-TestProcess
 Require-State 'icons restored after normal exit' {Test-Visible $surf1}
 Start-TestProcess
 Require-State 'hidden again after relaunch with opacity retained' {!(Test-Visible $surf1) -and (Read-TestState)[2] -eq '63'}
 Require-State 'fresh process restored deletion, position and dimensions' {(Read-Arrangement) -eq $arrangement}
 $current.Kill()
 Require-State 'guard restored after main crash' {$current.HasExited -and (Test-Visible $surf1)}
 Start-TestProcess
 Require-State 'ready for guard loss' {!(Test-Visible $surf1) -and [int](Read-TestState)[1] -gt 0}
 Require-State 'saved placement survives an unexpected exit' {(Read-Arrangement) -eq $arrangement}
 $helperID=[int](Read-TestState)[1]
 $guard=Get-Process -Id $helperID
 if($guard.Path -ne $exe){throw 'Unexpected child process'}
 $guard.Kill()
 Require-State 'watchdog rebuilt after helper loss' { [int](Read-TestState)[1] -ne $helperID -and [int](Read-TestState)[1] -gt 0 -and !(Test-Visible $surf1)} 15000
 $surf2=New-TestSurface
 Require-State 'reconnected to replacement desktop' {!(Test-Visible $surf2) -and !$current.HasExited} 12000
 Exit-TestProcess
 Require-State 'replacement desktop restored' {Test-Visible $surf2}
 $null=[QyTestHost]::ShowWindow($surf2.Handle,0)
 Start-TestProcess
 Require-State 'no helper when icons were already hidden' {!(Test-Visible $surf2) -and [int](Read-TestState)[1] -eq 0}
 Exit-TestProcess
 Invoke-TestPump 400
 Require-State 'already-hidden state respected' {!(Test-Visible $surf2)}
 if(Test-Path (Join-Path $qa 'diagnostics.log')){Get-Content (Join-Path $qa 'diagnostics.log');throw 'Unexpected diagnostic errors'}
 "Completed in $testDir"
}finally{
 if($current -and !$current.HasExited -and $current.Path -eq $exe){$current.Kill()}
 $surf1.Close();$surf1.Dispose()
 if($surf2){$surf2.Close();$surf2.Dispose()}
 Set-Location -LiteralPath $base
}
