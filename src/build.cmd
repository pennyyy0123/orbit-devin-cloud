@echo off
setlocal
pushd "%~dp0.."
set "CC=%windir%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
"%CC%" /nologo /nowarn:0649 /codepage:65001 /utf8output /platform:x64 /target:winexe /optimize+ /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Security.dll /r:System.Web.Extensions.dll /win32icon:src\App.ico /out:Orbit.exe src\Native.cs src\Dialogs.cs src\Relay.cs src\DevinBridge.cs src\Tray.cs src\Providers.cs src\Hub.cs src\Runner.cs
set result=%errorlevel%
popd
exit /b %result%

