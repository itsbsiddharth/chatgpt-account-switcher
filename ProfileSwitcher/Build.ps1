$ErrorActionPreference = "Stop"
Push-Location -LiteralPath $PSScriptRoot
try {
$fx=Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
$options=@("/nologo", "/optimize+", "/platform:x64","/r:System.Core.dll","/r:System.Drawing.dll","/r:System.Windows.Forms.dll","/r:$fx\WPF\UIAutomationClient.dll","/r:$fx\WPF\UIAutomationTypes.dll","/r:System.Security.dll","/r:System.Web.Extensions.dll","/r:System.Xaml.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll","/r:$fx\WPF\WindowsBase.dll")
if(Test-Path -LiteralPath 'NOTICES.txt') {$options+='/resource:NOTICES.txt,AccountDesk.NOTICES'}
if(Test-Path -LiteralPath 'Desk.ico') {$options+='/win32icon:Desk.ico'}
if(Test-Path -LiteralPath 'App.manifest') {$options+='/win32manifest:App.manifest'}
if($args -contains "lab"){$options+=@("/define:TEST,LAB","/target:exe","/main:AccountDesk.Lab","/out:Lab.exe")}elseif($args -contains "read-only"){$options+=@("/define:TEST,LIVE","/target:exe","/main:AccountDesk.LiveValidation","/out:Verify.exe")}elseif($args -contains "test") {$options+=@("/define:TEST","/target:exe","/out:Diagnostics.exe")}else{$options+=@("/target:winexe","/out:ChatGPT Account Switcher.exe")}
& "$fx\csc.exe" @options *.cs
if($LASTEXITCODE -ne 0){throw "Compilation failed."}
} finally { Pop-Location }
