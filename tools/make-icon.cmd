@echo off
rem Regenerates src\app.ico from tools\MakeIcon.cs (and a 256px PNG preview into tools\).
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
set "ROOT=%~dp0..\"
"%CSC%" /nologo /codepage:65001 /target:exe /r:System.Drawing.dll /out:"%TEMP%\RdpSwitcherMakeIcon.exe" "%~dp0MakeIcon.cs" || exit /b 1
"%TEMP%\RdpSwitcherMakeIcon.exe" "%ROOT%src\app.ico" "%~dp0icon-preview.png"
del "%TEMP%\RdpSwitcherMakeIcon.exe"
