#!/usr/bin/env bash
set -eu
cd "$(dirname "$0")"
mkdir -p dist
refs="${NET48_REFS:-$(brew --prefix mono)/lib/mono/4.8-api}"
test -f "$refs/mscorlib.dll" || { echo "Set NET48_REFS to .NET Framework 4.8 reference assemblies"; exit 1; }
common=(-nologo -noconfig -nostdlib+ -langversion:latest -codepage:65001 -optimize+ -deterministic -platform:x64)
for lib in mscorlib System System.Core System.Net.Http System.Web.Extensions System.Windows.Forms System.Drawing System.IO.Compression System.IO.Compression.FileSystem Microsoft.CSharp System.Xml System.Runtime.Serialization; do
  common+=("-r:$refs/$lib.dll")
done
gui=(-target:winexe -win32icon:windows/icon.ico -win32manifest:windows/app.manifest)
core=(windows/Audio.cs windows/Study.cs windows/Local.cs -resource:windows/course.json,course.json)
csc "${common[@]}" "${gui[@]}" "${core[@]}" windows/UI.cs windows/App.cs -out:dist/OralHelper.exe
csc "${common[@]}" "${core[@]}" tests/Smoke.cs -out:dist/Tests.exe
mono dist/Tests.exe
csc "${common[@]}" "${gui[@]}" "${core[@]}" windows/UI.cs windows/Setup.cs -resource:dist/OralHelper.exe,OralHelper.exe -out:dist/Setup.exe
mono dist/Setup.exe --verify
csc "${common[@]}" "${core[@]}" windows/UI.cs windows/Setup.cs tests/Integration.cs -main:Integration -resource:dist/OralHelper.exe,OralHelper.exe -out:dist/Integration.exe
csc "${common[@]}" "${core[@]}" windows/UI.cs windows/Setup.cs tests/GuiSmoke.cs -main:GuiSmoke -win32icon:windows/icon.ico -win32manifest:windows/app.manifest -out:dist/GuiSmoke.exe
