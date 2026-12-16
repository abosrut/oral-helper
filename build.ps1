$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
New-Item -Path dist -ItemType Directory -Force | Out-Null
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$csc = if (Test-Path $vswhere) { & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1 }
if (!$csc) { $csc = (Get-Command csc.exe -ErrorAction Stop).Source }
$refs = "${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
if (!(Test-Path "$refs\mscorlib.dll")) { throw 'Install .NET Framework 4.8 Developer Pack' }
$common = @('-nologo','-noconfig','-nostdlib+','-langversion:latest','-codepage:65001','-optimize+','-deterministic','-platform:x64')
foreach ($lib in 'mscorlib','System','System.Core','System.Net.Http','System.Web.Extensions','System.Windows.Forms','System.Drawing','System.IO.Compression','System.IO.Compression.FileSystem','Microsoft.CSharp','System.Xml','System.Runtime.Serialization') {
    $common += "-r:$refs\$lib.dll"
}
$gui = @('-target:winexe','-win32icon:windows/icon.ico','-win32manifest:windows/app.manifest')
$core = @('windows/Audio.cs','windows/Study.cs','windows/Local.cs','-resource:windows/course.json,course.json')
function Assert-Exit { if ($LASTEXITCODE -ne 0) { throw "Build/test failed ($LASTEXITCODE)" } }
& $csc @common @gui @core windows/UI.cs windows/App.cs '-out:dist/OralHelper.exe'
Assert-Exit
& $csc @common @core tests/Smoke.cs '-out:dist/Tests.exe'
Assert-Exit
& .\dist\Tests.exe
Assert-Exit
& $csc @common @gui @core windows/UI.cs windows/Setup.cs '-resource:dist/OralHelper.exe,OralHelper.exe' '-out:dist/Setup.exe'
Assert-Exit
$p = Start-Process -FilePath .\dist\Setup.exe -ArgumentList '--verify' -Wait -PassThru
if ($p.ExitCode -ne 0) { throw 'Invalid embedded application' }
& $csc @common @core windows/UI.cs windows/Setup.cs tests/Integration.cs '-main:Integration' '-resource:dist/OralHelper.exe,OralHelper.exe' '-out:dist/Integration.exe'
Assert-Exit
Get-FileHash .\dist\Setup.exe -Algorithm SHA256
& $csc @common @core windows/UI.cs windows/Setup.cs tests/GuiSmoke.cs '-main:GuiSmoke' '-win32icon:windows/icon.ico' '-win32manifest:windows/app.manifest' '-out:dist/GuiSmoke.exe'
Assert-Exit
