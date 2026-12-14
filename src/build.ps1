param([switch]$Isolated)
Set-Location -LiteralPath $PSScriptRoot
$ErrorActionPreference='Stop'
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$variant=if($Isolated){'/define:QA_ISOLATED'}else{'/define:RELEASE'}
& "$fx\csc.exe" $variant /nologo /utf8output /target:winexe /platform:x64 /optimize+ /win32icon:logo.ico /out:Qiyu.exe /r:"$fx\WPF\PresentationFramework.dll" /r:"$fx\WPF\PresentationCore.dll" /r:"$fx\WPF\WindowsBase.dll" /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /resource:Theme.xaml,Theme.xaml Desk.cs App.cs Reliability.cs Visuals.cs Preferences.cs Diagnostics.cs Gestures.cs
if($LASTEXITCODE){throw 'Build failed'}
