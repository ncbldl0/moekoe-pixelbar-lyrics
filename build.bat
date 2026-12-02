@echo off
setlocal
cd /d "%~dp0"
if not exist build mkdir build
set FW=C:\Windows\Microsoft.NET\Framework64\v4.0.30319
build\csc.exe /nologo /target:exe /platform:x64 /optimize+ /r:%FW%\mscorlib.dll /r:%FW%\System.dll /r:%FW%\System.Core.dll /r:%FW%\System.Xml.dll /r:%FW%\System.IO.Compression.dll /r:%FW%\System.IO.Compression.FileSystem.dll /out:build\PixelBarHost.exe src\PixelBarHost.cs src\Brain.cs src\Updater.cs
