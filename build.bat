@echo off
cd /d "%~dp0"
set N=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
"%N%\csc.exe" /nologo /codepage:65001 /optimize /target:winexe /win32icon:app.ico /lib:"%N%\WPF" /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:System.Net.Http.dll /r:System.Security.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /resource:app.ico,app.ico /resource:pet.png,pet.png /out:ask-screen.exe src\*.cs
if errorlevel 1 (echo Build failed.) else (echo Done: ask-screen.exe)
