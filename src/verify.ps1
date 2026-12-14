$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$wd=Get-Location
New-Item -ItemType Directory harness -Force | Out-Null
Copy-Item App.cs,build.ps1,logo.ico harness
$code=Get-Content Desk.cs -Raw
$start=$code.IndexOf('public static IntPtr List()')
$end=$code.IndexOf('public static void Restore')
$code.Substring(0,$start)+'public static IntPtr List(){return new IntPtr(long.Parse(Environment.GetEnvironmentVariable("QYTEST")));}'+$code.Substring($end) | Set-Content harness/Desk.cs -Encoding utf8
Set-Location harness
./build.ps1
$form=New-Object Windows.Forms.Form
$form.ShowInTaskbar=$false
$form.StartPosition='Manual'
$form.Location=New-Object Drawing.Point(-2000,-2000)
$form.Show()
$env:QYTEST=$form.Handle.ToInt64()
Add-Type -Path .\Desk.cs
function Check-Visible([bool]$v){
 for($i=0;$i -lt 150;$i++){
 [Windows.Forms.Application]::DoEvents()
 if([Desk]::IsWindowVisible($form.Handle) -eq $v){return}
 Start-Sleep -Milliseconds 20}
 throw "expected visible=$v"
}
try{
foreach($mode in 'normal','crash'){
 $id='Local\'+[guid]::NewGuid().ToString('N')
 $signal=[Threading.EventWaitHandle]::new($false,'ManualReset',$id)
 $proc=Start-Process "$env:windir\System32\WindowsPowerShell\v1.0\powershell.exe" -ArgumentList '-NoProfile -Command "Start-Sleep -Seconds 12"' -WindowStyle Hidden -PassThru
 $helper=Start-Process .\Qiyu.exe -ArgumentList "--guard $($proc.Id) $env:QYTEST $id" -WindowStyle Hidden -PassThru
 Check-Visible $false
 if($mode -eq 'normal'){$signal.Set()|Out-Null}else{$proc.Kill()}
 Check-Visible $true
 if(!$proc.HasExited){$proc.Kill()}
 if(!$helper.WaitForExit(3000)){throw 'helper still alive'}
 $signal.Dispose()
 Write-Output "$mode OK"
}
}finally{$form.Close();$form.Dispose();Set-Location $wd}
