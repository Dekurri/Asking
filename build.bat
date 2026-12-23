@echo off
cd /d "%~dp0"
setlocal EnableDelayedExpansion
set S=
set P=
if exist skin\app.ico if exist skin\pet.png set S=skin\
if defined S for %%f in (skin\pet\*.png) do set P=!P! /resource:%%f,pet/%%~nxf
set N=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
"%N%\csc.exe" /nologo /codepage:65001 /optimize /target:winexe /win32icon:%S%app.ico /lib:"%N%\WPF" /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:System.Net.Http.dll /r:System.Security.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /resource:%S%app.ico,app.ico /resource:%S%pet.png,pet.png !P! /out:Asking.exe src\*.cs
if errorlevel 1 (echo Build failed.) else (echo Done: Asking.exe)
