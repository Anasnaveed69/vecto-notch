# Builds dist\VectoNotch.exe with the C# compiler that ships inside Windows. Nothing to install.
# -Bench builds dist\VectoNotch.Bench.exe, which logs animation frame times to %TEMP%\vecto-bench.txt.
# -Preview renders the README pictures into docs\ with sample data, in an off-screen window.
param([switch]$Bench, [switch]$Preview, [string]$PreviewSource = "$PSScriptRoot\tools\Preview.cs")
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
if (-not (Test-Path "$fw\csc.exe")) { $fw = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319" }
$meta = "$env:WINDIR\System32\WinMetadata"
$gac = "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL"

$refs = @('System.dll', 'System.Core.dll', 'Microsoft.CSharp.dll', 'System.Xaml.dll', 'System.Xml.dll', 'System.Management.dll' | ForEach-Object { "$fw\$_" })
$refs += 'WindowsBase.dll', 'PresentationCore.dll', 'PresentationFramework.dll', 'UIAutomationTypes.dll', 'UIAutomationProvider.dll' | ForEach-Object { "$fw\WPF\$_" }
$refs += 'System.Runtime', 'System.Threading.Tasks', 'System.Runtime.InteropServices.WindowsRuntime' | ForEach-Object { (Get-ChildItem "$gac\$_" -Recurse -Filter '*.dll')[0].FullName }
$refs += 'Windows.Foundation.winmd', 'Windows.Devices.winmd', 'Windows.Media.winmd', 'Windows.Storage.winmd', 'Windows.System.winmd' | ForEach-Object { "$meta\$_" }

New-Item -ItemType Directory -Force "$root\dist" | Out-Null
$name = if ($Bench) { 'VectoNotch.Bench.exe' } elseif ($Preview) { 'VectoNotch.Preview.exe' } else { 'VectoNotch.exe' }
$main = if ($Preview) { 'VectoNotch.PreviewTool' } else { 'VectoNotch.Program' }
$rsp = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/unsafe+', '/warn:4', '/codepage:65001', "/main:$main"
    "/out:`"$root\dist\$name`"", "/win32icon:`"$root\assets\icon.ico`"", "/win32manifest:`"$root\assets\app.manifest`""
    "/resource:`"$root\src\UI\Theme.xaml`",Theme.xaml", "/resource:`"$root\assets\Glass.ps`",Glass.ps"
)
if ($Bench) { $rsp += '/define:BENCH' }
if ($Preview) { $rsp += "/reference:`"$fw\System.Drawing.dll`"", '/define:PREVIEW', "`"$PreviewSource`"" }
$rsp += $refs | ForEach-Object { "/reference:`"$_`"" }
$rsp += Get-ChildItem "$root\src" -Recurse -Filter *.cs | ForEach-Object { "`"$($_.FullName)`"" }
$file = [IO.Path]::GetTempFileName()
[IO.File]::WriteAllLines($file, $rsp)
& "$fw\csc.exe" /noconfig "@$file"
$code = $LASTEXITCODE
Remove-Item $file
if ($code -ne 0) { Write-Host 'Build failed.' -ForegroundColor Red; exit 1 }
$exe = Get-Item "$root\dist\$name"
Write-Host ("Built {0} ({1:N0} KB)" -f $exe.FullName, ($exe.Length / 1KB)) -ForegroundColor Green
if ($Preview) { New-Item -ItemType Directory -Force "$root\docs" | Out-Null; & $exe.FullName "$root\docs" | Out-Host }
