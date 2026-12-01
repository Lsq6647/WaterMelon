$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
& $compiler /nologo /target:winexe /codepage:65001 "/win32icon:$PSScriptRoot\WaterMelon.ico" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Runtime.Serialization.dll /r:System.Xml.dll "/out:$PSScriptRoot\WaterTracker.exe" "$PSScriptRoot\WaterTracker.cs"
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }

& $compiler /nologo /target:winexe /codepage:65001 "/win32icon:$PSScriptRoot\WaterMelon.ico" /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll "/resource:$PSScriptRoot\WaterTracker.exe,WaterTracker.exe" "/out:$PSScriptRoot\WaterTrackerSetup.exe" "$PSScriptRoot\Setup.cs"
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }

