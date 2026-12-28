param([switch]$Recovery, [switch]$Trial, [switch]$FreshTrial)
$ErrorActionPreference='Stop'
if($FreshTrial){$Trial=$true}
if($Trial){$Recovery=$true}
$base=$PSScriptRoot
$testDir=Join-Path $base ("isolated-"+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testDir | Out-Null
Get-ChildItem -LiteralPath $base -File | Where-Object {$_.Extension -in '.cs','.ico','.xaml' -or $_.Name -eq 'build.ps1'} | Copy-Item -Destination $testDir
& (Join-Path $testDir 'build.ps1') -Isolated -Trial:$Trial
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
# Allow the off-screen app to replace a snapshot while the harness reads the previous one.
function Read-QiyuSnapshot([string]$path) {
    $file = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read,
                          [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
    try {
        $reader = [IO.StreamReader]::new($file, [Text.Encoding]::UTF8)
        try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
    } finally { $file.Dispose() }
}
function Read-TestState {
 try{ $s=(Read-QiyuSnapshot $stateFile).Split('|');if($s.Count -ne 3){return @('0','0','0')};return $s }catch{return @('0','0','0')}
}
function Read-Arrangement {
 $result=Join-Path $qa ("arrangement-"+$current.Id+".txt")
 if(Test-Path -LiteralPath $result){return (Read-QiyuSnapshot $result)}
 return ''
}
function Start-TestProcess([switch]$Arrange,[string]$Launch='--qa'){
 [IO.File]::WriteAllText($stateFile,"0|0|0")
 $extraArgs=if($Arrange){'--arrange-test'}else{$Launch}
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
# Exercise the off-screen isolated WPF controls. No real mouse, hotkeys or Explorer icons.
function Get-GuideAction([string]$name){
 $h=[IntPtr][long](Read-TestState)[0]
 if($h -eq [IntPtr]::Zero -or !$current -or $current.HasExited){return}
 $panel=[System.Windows.Automation.AutomationElement]::FromHandle($h)
 if(!$panel -or $panel.Current.ProcessId -ne $current.Id){return}
 $byId=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$name)
 $match=$panel.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$byId)
 # WPF retains peers for Visibility.Hidden and Visibility.Collapsed.
 if($match -and !$match.Current.IsOffscreen){return $match}
}
function Invoke-GuideAction([string]$name){
 $control=Get-GuideAction $name
 if(!$control){throw "Missing guide control $name"}
 $control.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Test-FirstRun {
 Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
 Start-TestProcess
 Require-State 'new user sees guide before any overlay or guard' {
  (Get-GuideAction 'Next') -and !(Get-GuideAction 'Enable') -and !(Get-GuideAction 'Back') -and
  !(Get-GuideAction 'Done') -and !(Get-GuideAction 'ReturnToSettings') -and
  ([int](Read-TestState)[1] -eq 0) -and (Test-Visible $surf1)
 }
 Exit-TestProcess
 Start-TestProcess -Launch '--startup'
 Require-State 'login cannot hide pending onboarding' {
  [QyTestHost]::IsWindowVisible([IntPtr][long](Read-TestState)[0]) -and (Get-GuideAction 'Next')
 }
 Require-State 'interrupted onboarding reopens safely' { (Get-GuideAction 'Next') -and (Test-Visible $surf1) }
 $earlySafe=Start-Process -FilePath $exe -ArgumentList '--safe-mode' -WorkingDirectory $testDir -WindowStyle Hidden -PassThru
 Require-State 'a safe launch is honored even during onboarding' {
  $earlySafe.HasExited -and $earlySafe.ExitCode -eq 0 -and (Get-GuideAction 'ResumeNormal') -and
  (Test-Path -LiteralPath (Join-Path $qa ("awake-"+$current.Id+".txt"))) -and
  !(Get-GuideAction 'Next') -and (Test-Visible $surf1) -and [int](Read-TestState)[1] -eq 0
 }
 Invoke-GuideAction 'ResumeNormal'
 Require-State 'resuming from safety still requires the first step' {
  (Get-GuideAction 'Next') -and !(Get-GuideAction 'Done') -and !(Get-GuideAction 'Back') -and
  ([xml][IO.File]::ReadAllText($layout)).Config.guidePending -eq 'true' -and (Test-Visible $surf1)
 }
 $pending=[IO.File]::ReadAllBytes($layout)
 Invoke-GuideAction 'Next'
 Require-State 'no early preview or settings shortcut on the second page' {
  (Get-GuideAction 'Back') -and (Get-GuideAction 'Next') -and !(Get-GuideAction 'Done') -and
  !(Get-GuideAction 'ReturnToSettings') -and !(Get-GuideAction 'Enable') -and (Test-Visible $surf1)
 }
 Invoke-GuideAction 'Next'
 Require-State 'preview and desktop choice appear together on the final page' {
  (Get-GuideAction 'Done') -and (Get-GuideAction 'Enable') -and (Test-Visible $surf1)
 }
 Invoke-GuideAction 'Done'
 Require-State 'explicit preview choice opens the board without starting a guard' {
  !(Get-GuideAction 'Next') -and (Test-Visible $surf1) -and [int](Read-TestState)[1] -eq 0 -and
  ([xml][IO.File]::ReadAllText($layout)).Config.guidePending -ne 'true'
 }
 Exit-TestProcess
 Start-TestProcess
 Require-State 'preview relaunch does not repeat the guide' {
  !(Get-GuideAction 'Next') -and [int](Read-TestState)[1] -eq 0 -and (Test-Visible $surf1)
 }
 Exit-TestProcess
 # Replay the interrupted profile to test the other path.
 [IO.File]::WriteAllBytes($layout,$pending)
 Start-TestProcess
 Invoke-GuideAction 'Next'
 Require-State 'second step keeps original icons' { (Get-GuideAction 'Back') -and (Test-Visible $surf1) }
 Invoke-GuideAction 'Next'
 Require-State 'only final step offers desktop mode' { (Get-GuideAction 'Enable') -and (Test-Visible $surf1) }
 [IO.File]::WriteAllText($map,'0')
 Invoke-GuideAction 'Enable'
 Require-State 'unavailable shell shows feedback and keeps the choice pending' {
  (Get-GuideAction 'Hint') -and (Get-GuideAction 'Done') -and (Test-Visible $surf1) -and
  ([xml][IO.File]::ReadAllText($layout)).Config.guidePending -eq 'true'
 }
 [IO.File]::WriteAllText($map,$surf1.Handle.ToInt64().ToString())
 Invoke-GuideAction 'Enable'
 Require-State 'explicit desktop choice hides mock icons under guard and saves the mode' {
  !(Test-Visible $surf1) -and [int](Read-TestState)[1] -gt 0 -and !(Get-GuideAction 'Enable') -and
  ([xml][IO.File]::ReadAllText($layout)).Config.autoDesk -eq 'true' -and
  ([xml][IO.File]::ReadAllText($layout)).Config.guidePending -ne 'true'
 }
 Exit-TestProcess
 Require-State 'leaving the new desktop restores mock icons' {Test-Visible $surf1}
 Start-TestProcess
 Require-State 'next launch goes directly to desktop mode' {
  !(Test-Visible $surf1) -and [int](Read-TestState)[1] -gt 0 -and !(Get-GuideAction 'Next')
 }
 Exit-TestProcess
 Require-State 'exit still restores icons on the second run' {Test-Visible $surf1}
}
function Test-FreshTrial {
 Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
 $vault=Join-Path $qa 'backups'
 Start-TestProcess -Launch '--safe-mode'
 Require-State 'cold safe launch does not scan the desktop, write an empty layout or arm an icon helper' {
  (Get-GuideAction 'ResumeNormal') -and !(Test-Path -LiteralPath $layout) -and
  (Test-Visible $surf1) -and [int](Read-TestState)[1] -eq 0
 }
 Invoke-GuideAction 'ResumeNormal'
 Require-State 'resume cannot skip initial onboarding or record an empty daily snapshot' {
  (Get-GuideAction 'Next') -and !(Get-GuideAction 'OpenSettings') -and !(Get-GuideAction 'Done') -and
  @(Get-ChildItem -LiteralPath $vault -File -Filter '*.xml').Count -eq 0
 }
 Exit-TestProcess
 Start-TestProcess
 Require-State 'incomplete trial introduction reopens' {(Get-GuideAction 'Next') -and !(Get-GuideAction 'Done')}
 Invoke-GuideAction 'Next'
 Require-State 'trial second page does not enable desktop mode' {
  (Get-GuideAction 'Next') -and (Get-GuideAction 'Back') -and !(Get-GuideAction 'Enable') -and !(Get-GuideAction 'Done')
 }
 Invoke-GuideAction 'Next'
 Require-State 'last trial step offers window mode only' {
  (Get-GuideAction 'Done') -and !(Get-GuideAction 'Enable') -and !(Get-GuideAction 'Next') -and
  (Get-GuideAction 'Done').Current.Name -eq '进入独立试用'
 }
 Invoke-GuideAction 'Done'
 Require-State 'first trial board makes one daily backup without touching desktop icons' {
  (Get-GuideAction 'OpenSettings') -and !(Get-GuideAction 'OpenRecovery') -and !(Get-GuideAction 'Done') -and
  @(Get-ChildItem -LiteralPath $vault -File -Filter 'daily_*.xml').Count -eq 1 -and
  (Test-Visible $surf1) -and [int](Read-TestState)[1] -eq 0 -and
  ([xml][IO.File]::ReadAllText($layout)).Config.autoDesk -eq 'false'
 }
 Exit-TestProcess
 Start-TestProcess
 Require-State 'finished onboarding does not repeat on clean restart' {
  (Get-GuideAction 'OpenSettings') -and !(Get-GuideAction 'OpenRecovery') -and !(Get-GuideAction 'Next') -and
  @(Get-ChildItem -LiteralPath $vault -File -Filter 'daily_*.xml').Count -eq 1 -and
  (Test-Visible $surf1) -and [int](Read-TestState)[1] -eq 0
 }
 Exit-TestProcess
 if(Test-Path -LiteralPath (Join-Path $qa 'diagnostics.log')){throw 'Unexpected first run diagnostics'}
 "Fresh trial checks completed in $testDir"
}
function Test-RecoveryFlow {
 Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
 $marker=Join-Path $qa 'run.state'
 $vault=Join-Path $qa 'backups'
 $sample=Join-Path $testDir 'sample-layout.xml'
 $sampleData='<Config><initialized>true</initialized><autoDesk>true</autoDesk><compact>false</compact><opacity>63</opacity></Config>'
 $seed=if($Trial){$sample}else{$layout}
 [IO.File]::WriteAllText($seed,$sampleData)
 $originalHash=(Get-FileHash -LiteralPath $seed -Algorithm SHA256).Hash
 function Read-RunMarker {try{return (Read-QiyuSnapshot $marker)}catch{return ''}}
 function Test-NormalState {
  if($Trial){
   return (Test-Visible $surf1) -and [int](Read-TestState)[1] -eq 0 -and
          (Get-GuideAction 'OpenSettings') -and !(Get-GuideAction 'OpenRecovery')
  }
  return !(Test-Visible $surf1) -and [int](Read-TestState)[1] -gt 0
 }
 function Test-RecoveryState {
  return (Test-Visible $surf1) -and [int](Read-TestState)[1] -eq 0 -and (Get-GuideAction 'ResumeNormal') -and
         !(Get-GuideAction 'OpenSettings') -and !(Get-GuideAction 'OpenRecovery') -and (Get-GuideAction 'QuitRecovery')
 }
 function Open-RecoveryFromSettings {
  Invoke-GuideAction 'OpenSettings'
  Require-State 'settings exposes backup action' {
   (Get-GuideAction 'OpenRecovery') -and !(Get-GuideAction 'BackupNow')
  }
  Invoke-GuideAction 'OpenRecovery'
  Require-State 'backup panel opened through settings with return action' {
   (Get-GuideAction 'BackupNow') -and (Get-GuideAction 'EnterSafety') -and
   (Get-GuideAction 'CloseRecovery') -and (Get-GuideAction 'CloseRecovery').Current.Name -eq '返回设置'
  }
 }
 function Close-RecoveryToBoard {
  Invoke-GuideAction 'CloseRecovery'
  Require-State 'return takes user to settings' {
   (Get-GuideAction 'OpenSettings') -and (Get-GuideAction 'OpenRecovery') -and !(Get-GuideAction 'BackupNow')
  }
  Invoke-GuideAction 'OpenSettings'
 }
 function Stop-TestAbnormally {
  if($current.HasExited -or $current.Path -ne $exe -or $current.Id -ne (Get-Process -Id $current.Id).Id){
   throw 'Only the live test executable is eligible'
  }
  $current.Kill()
  Require-State 'only mock board ends and desktop is visible' {$current.HasExited -and (Test-Visible $surf1)}
 }
 Start-TestProcess
 Require-State 'first boot records a running session' {(Read-RunMarker) -eq 'running|0' -and (Test-NormalState)}
 Require-State 'first boot makes a daily backup and a program archive' {
  @(Get-ChildItem -LiteralPath $vault -File -Filter 'daily_*.xml').Count -eq 1 -and
  @(Get-ChildItem -LiteralPath $vault -File -Filter '*.exe.bak').Count -eq 1
 }
 Require-State 'program archive matches this build and records the running version' {
  $version=[Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString(3)
  $archive=Join-Path $vault ("QiyuDesk-"+$version+".exe.bak")
  [IO.File]::ReadAllText((Join-Path $vault "version.txt")) -eq $version -and
  (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
 }
 if(!$Trial){
  Require-State 'legacy profile is preserved byte for byte before first use' {
   $saved=@(Get-ChildItem -LiteralPath $vault -File -Filter 'initial_*.xml')
   $saved.Count -eq 1 -and (Get-FileHash -LiteralPath $saved[0].FullName -Algorithm SHA256).Hash -eq $originalHash -and
   (Get-FileHash -LiteralPath $layout -Algorithm SHA256).Hash -eq $originalHash -and !(Get-GuideAction 'Next')
  }
 }
 if($Trial){
  Require-State 'trial imports one copy with desktop mode disabled' {
   ([xml][IO.File]::ReadAllText($layout)).Config.autoDesk -eq 'false' -and (Read-TestState)[2] -eq '63' -and
   [IO.File]::ReadAllText($sample) -eq $sampleData
  }
  Open-RecoveryFromSettings
  Invoke-GuideAction 'BackupNow'
  Require-State 'manual snapshot created' {@(Get-ChildItem -LiteralPath $vault -File -Filter 'manual_*.xml').Count -eq 1}
  Close-RecoveryToBoard
  Require-State 'trial returns to board without recovery shortcut' {Test-NormalState}
 }
 Exit-TestProcess
 Require-State 'clean shutdown disarms journal' {(Read-RunMarker) -eq 'clean|0' -and (Test-Visible $surf1)}
 $different=$sampleData.Replace('63','27')
 if($Trial){$different=$different.Replace('<autoDesk>true','<autoDesk>false')}
 [IO.File]::WriteAllText($layout,$different)
 Start-TestProcess
 Require-State 'relaunch uses local changes, preserving daily backup' {
  (Test-NormalState) -and (Read-TestState)[2] -eq '27' -and
  @(Get-ChildItem -LiteralPath $vault -File -Filter 'daily_*.xml').Count -eq 1
 }
 Stop-TestAbnormally
 Start-TestProcess
 Require-State 'one abnormal exit keeps normal mode with a warning' {
  (Test-NormalState) -and (Read-RunMarker) -eq 'running|1'
 }
 if($Trial){
  Open-RecoveryFromSettings
  Require-State 'interruption warning is accessible' {(Get-GuideAction 'RecoveryNotice')}
  Close-RecoveryToBoard
  Require-State 'warning does not block trial controls' {Test-NormalState}
 }
 Stop-TestAbnormally
 Start-TestProcess -Launch '--startup'
 Require-State 'two consecutive process losses boot directly into recovery even at login' {
  (Read-RunMarker) -eq 'safe|2' -and (Test-RecoveryState) -and (Get-GuideAction 'RestorePoint0') -and
  [QyTestHost]::IsWindowVisible([IntPtr][long](Read-TestState)[0])
 }
 Require-State 'safety preserves layout bytes until restore' {[IO.File]::ReadAllText($layout) -eq $different}
 Invoke-GuideAction 'RestorePoint0'
 Require-State 'single action restores old opacity while remaining in safe mode' {
  (Test-RecoveryState) -and (Read-TestState)[2] -eq '63' -and (Get-GuideAction 'UndoRestore') -and
  ([xml][IO.File]::ReadAllText($layout)).Config.opacity -eq '63'
 }
 Invoke-GuideAction 'UndoRestore'
 Require-State 'undo restores previous values without leaving safe mode' {
  (Test-RecoveryState) -and (Read-TestState)[2] -eq '27' -and
  ([xml][IO.File]::ReadAllText($layout)).Config.opacity -eq '27'
 }
 Invoke-GuideAction 'QuitRecovery'
 Require-State 'quit from safe mode keeps a paused marker' {$current.HasExited -and (Read-RunMarker) -like 'paused|*'}
 Start-TestProcess
 Require-State 'safe mode is sticky until explicit resume' {Test-RecoveryState}
 Invoke-GuideAction 'ResumeNormal'
 Require-State 'explicit resume reenables only eligible desktop services' {(Test-NormalState) -and (Read-RunMarker) -like 'running|*'}
 $extra=Start-Process -FilePath $exe -ArgumentList '--safe-mode' -WorkingDirectory $testDir -WindowStyle Hidden -PassThru
 Require-State 'a second launch can request recovery on the original window' {
  $extra.HasExited -and $extra.ExitCode -eq 0 -and (Test-RecoveryState) -and (Read-RunMarker) -like 'safe|*'
 }
 Invoke-GuideAction 'ResumeNormal'
 Require-State 'second explicit resume succeeds' {Test-NormalState}
 if($Trial){
  Open-RecoveryFromSettings
  Require-State 'manual safety entry is visible' {Get-GuideAction 'EnterSafety'}
  Invoke-GuideAction 'EnterSafety'
  Require-State 'safety control pauses trial without icon changes' {Test-RecoveryState}
  Invoke-GuideAction 'ResumeNormal'
  Require-State 'manual safety can be cleared' {Test-NormalState}
 }
 Exit-TestProcess
 Require-State 'normal exit clears the failure count' {(Read-RunMarker) -eq 'clean|0' -and (Test-Visible $surf1)}
 Start-TestProcess -Launch '--safe-mode'
 Require-State 'manual startup bypasses normal board' {(Read-RunMarker) -eq 'safe|0' -and (Test-RecoveryState)}
 Invoke-GuideAction 'ResumeNormal'
 Require-State 'recover after manual startup' {Test-NormalState}
 Exit-TestProcess
 Require-State 'normal exit leaves desktop visible' {Test-Visible $surf1}
 if($Trial){
  Require-State 'trial never mutates source or enables overlay' {
   [IO.File]::ReadAllText($sample) -eq $sampleData -and ([xml][IO.File]::ReadAllText($layout)).Config.autoDesk -eq 'false'
  }
 }
 if(Test-Path -LiteralPath (Join-Path $qa 'diagnostics.log')){throw 'Unexpected recovery diagnostics'}
 "Recovery tests completed in $testDir"
}
$surf1=New-TestSurface
$surf2=$null
try{
 if($FreshTrial){Test-FreshTrial;return}
 if($Recovery){Test-RecoveryFlow;return}
 Test-FirstRun
 '<Config><initialized>true</initialized><autoDesk>true</autoDesk><compact>false</compact><opacity>63</opacity></Config>' | Set-Content -LiteralPath $layout -Encoding utf8
 [IO.File]::WriteAllText($map,'0')
 [IO.File]::WriteAllText($stateFile,'0|0|0')
 $current=Start-Process -FilePath $exe -ArgumentList '--startup' -WorkingDirectory $testDir -WindowStyle Hidden -PassThru
 Require-State 'login before Explorer waits hidden' { $h=[IntPtr][long](Read-TestState)[0];$h -ne [IntPtr]::Zero -and ![QyTestHost]::IsWindowVisible($h) -and !$current.HasExited }
 [IO.File]::WriteAllText($map,$surf1.Handle.ToInt64().ToString())
 Require-State 'late desktop connects and reveals panel without manual action' { $h=[IntPtr][long](Read-TestState)[0];$h -ne [IntPtr]::Zero -and [QyTestHost]::IsWindowVisible($h) -and !(Test-Visible $surf1) -and [int](Read-TestState)[1] -gt 0 } 14000
 $extra=Start-Process -FilePath $exe -ArgumentList '--startup' -WorkingDirectory $testDir -WindowStyle Hidden -PassThru
 Require-State 'duplicate login instance exits' {$extra.HasExited -and $extra.ExitCode -eq 0}
 Invoke-TestPump 650
 Require-State 'duplicate login does not pop up existing panel' {
  !(Test-Path -LiteralPath (Join-Path $qa ("awake-"+$current.Id+".txt")))
 }
 Exit-TestProcess
 Require-State 'login shutdown restores icon layer' {Test-Visible $surf1}
 Start-TestProcess -Arrange
 Require-State 'resized and deleted categories saved by a running process' {(Read-Arrangement) -match '^5\|True\|[0-9]'}
 $arrangement=Read-Arrangement
 Require-State 'icon layer hidden' {!(Test-Visible $surf1) -and [int](Read-TestState)[1] -gt 0}
 $second=Start-Process -FilePath $exe -WorkingDirectory $testDir -WindowStyle Hidden -PassThru
 Require-State 'duplicate exits and signals original' {
  $second.HasExited -and (Test-Path -LiteralPath (Join-Path $qa ("awake-"+$current.Id+".txt")))
 }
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
