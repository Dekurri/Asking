@echo off
cd /d "%~dp0"
setlocal EnableDelayedExpansion
set S=
set P=
if exist skin\app.ico if exist skin\pet.png set S=skin\
if defined S for %%f in (skin\pet\*.png) do set P=!P! /resource:%%f,pet/%%~nxf
set N=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set M=%WINDIR%\System32\WinMetadata
"%N%\csc.exe" /nologo /codepage:65001 /optimize /target:winexe /win32icon:%S%app.ico /lib:"%N%\WPF" /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:System.Net.Http.dll /r:System.Security.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.Runtime.dll /r:System.Runtime.InteropServices.WindowsRuntime.dll /r:System.Runtime.WindowsRuntime.dll /r:"%M%\Windows.Foundation.winmd" /r:"%M%\Windows.Data.winmd" /r:"%M%\Windows.Storage.winmd" /resource:%S%app.ico,app.ico /resource:%S%pet.png,pet.png !P! /out:Asking.exe src\*.cs
if errorlevel 1 (echo Build failed.) else (echo Done: Asking.exe)
