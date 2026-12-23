@echo off
cd /d "%~dp0"
setlocal EnableDelayedExpansion
set P=
for %%f in (..\skin\pet\*.png) do set P=!P! /resource:%%f,pet/%%~nxf
set N=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist out mkdir out
"%N%\csc.exe" /nologo /codepage:65001 /optimize /main:Test /target:exe /lib:"%N%\WPF" /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:System.Net.Http.dll /r:System.Security.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /resource:..\app.ico,app.ico /resource:..\pet.png,pet.png !P! /out:out\test.exe ..\src\*.cs Test.cs
if errorlevel 1 exit /b 99
copy /y screen.png out >nul
out\test.exe
set E=%ERRORLEVEL%
type out\result.txt
exit /b %E%
