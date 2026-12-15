$ErrorActionPreference = 'Stop'
$bin = Join-Path $env:ProgramFiles 'Microsoft Office\root\Office16\ADDINS\Microsoft Power Query for Excel Integrated\bin'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $PSScriptRoot 'Wait.exe'
& $csc /nologo /codepage:65001 /target:exe /platform:x64 /optimize+ "/out:$exe" /r:System.Runtime.Serialization.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "/r:$bin\Microsoft.Web.WebView2.Core.dll" "/r:$bin\Microsoft.Web.WebView2.WinForms.dll" (Join-Path $PSScriptRoot 'Wait.cs') (Join-Path $PSScriptRoot 'Player.cs')
if ($LASTEXITCODE) { throw "Compilation failed: $LASTEXITCODE" }
& $exe check
if ($LASTEXITCODE) { throw 'WebView2 runtime check failed' }
