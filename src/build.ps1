param([switch]$Isolated)
Set-Location -LiteralPath $PSScriptRoot
$ErrorActionPreference='Stop'
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$variant=if($Isolated){'/define:QA_ISOLATED'}else{'/define:RELEASE'}
& "$fx\csc.exe" $variant /nologo /utf8output /target:winexe /platform:x64 /optimize+ /win32icon:logo.ico /out:Qiyu.exe /r:"$fx\WPF\PresentationFramework.dll" /r:"$fx\WPF\PresentationCore.dll" /r:"$fx\WPF\WindowsBase.dll" /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:"$fx\System.Runtime.dll" /r:"$fx\System.Runtime.InteropServices.WindowsRuntime.dll" /r:"$fx\System.Runtime.WindowsRuntime.dll" /r:"$fx\System.Numerics.dll" /r:"$fx\System.Numerics.Vectors.dll" /r:"$env:windir\System32\WinMetadata\Windows.Foundation.winmd" /r:"$env:windir\System32\WinMetadata\Windows.UI.winmd" /r:"$env:windir\System32\WinMetadata\Windows.System.winmd" /r:"$env:windir\System32\WinMetadata\Windows.Graphics.winmd" /resource:Theme.xaml,Theme.xaml Desk.cs App.cs DesktopLaunch.cs Reliability.cs Visuals.cs Preferences.cs Diagnostics.cs Gestures.cs Layering.cs Feedback.cs Frost.cs ShellActions.cs ItemMenu.cs Sections.cs FreeLayout.cs ResizeGuides.cs ResizeGuideChecks.cs SectionMenu.cs LayoutChecks.cs Motion.cs MotionDetails.cs CardMotion.cs MotionChecks.cs TypographyChecks.cs
if($LASTEXITCODE){throw 'Build failed'}
