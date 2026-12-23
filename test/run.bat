@echo off
cd /d "%~dp0"
set N=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist out mkdir out
"%N%\csc.exe" /nologo /codepage:65001 /optimize /main:Test /target:exe /lib:"%N%\WPF" /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:System.Net.Http.dll /r:System.Security.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /resource:..\app.ico,app.ico /resource:..\pet.png,pet.png /out:out\test.exe ..\src\*.cs Test.cs
if errorlevel 1 exit /b 99
copy /y screen.png out >nul
out\test.exe
set E=%ERRORLEVEL%
type out\result.txt
exit /b %E%
