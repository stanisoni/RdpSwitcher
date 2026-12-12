@echo off
rem Builds RdpSwitcher.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
rem Usage: build.cmd         - build the app into bin\
rem        build.cmd test    - also build and run the self-tests
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
set "ROOT=%~dp0"
set REFS=/r:System.dll /r:System.Core.dll /r:System.Xml.dll /r:System.Xml.Linq.dll /r:System.Security.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll
if not exist "%ROOT%bin" mkdir "%ROOT%bin"
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /win32manifest:"%ROOT%src\app.manifest" /win32icon:"%ROOT%src\app.ico" /resource:"%ROOT%src\app.ico",RdpSwitcher.app.ico %REFS% /out:"%ROOT%bin\RdpSwitcher.exe" "%ROOT%src\*.cs"
if errorlevel 1 (echo Build failed & exit /b 1)
echo Built: %ROOT%bin\RdpSwitcher.exe
if /i not "%1"=="test" exit /b 0
"%CSC%" /nologo /codepage:65001 /target:exe /main:RdpSwitcher.Tests.SelfTest /resource:"%ROOT%src\app.ico",RdpSwitcher.app.ico %REFS% /out:"%ROOT%bin\SelfTest.exe" "%ROOT%src\*.cs" "%ROOT%tests\SelfTest.cs"
if errorlevel 1 (echo Test build failed & exit /b 1)
"%ROOT%bin\SelfTest.exe" %2
