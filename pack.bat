@echo off
cd /d "%~dp0"
del Asking.exe 2>nul
call build.bat
if not exist Asking.exe exit /b 1
if not exist skin\app.ico echo NOTE: no skin folder, packing with the plain icon.
if not exist release mkdir release
set PS=powershell
where pwsh >nul 2>nul && set PS=pwsh
%PS% -NoProfile -Command "$v=(Get-Item Asking.exe).VersionInfo.FileVersion -replace '\.0$',''; Compress-Archive -Force -Path Asking.exe,LICENSE,pack\* -DestinationPath release\Asking-$v.zip; Write-Host Packed: Asking-$v.zip"
