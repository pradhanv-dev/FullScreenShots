@echo off
setlocal
title FullScreenShots - Uninstall

REM /Y flag = non-interactive, no pause at the end.
set "AUTO="
if /I "%~1"=="/Y" set "AUTO=1"

echo.
echo  ============================================
echo   FullScreenShots - Uninstall
echo  ============================================
echo.

echo [1/4] Pausing keep-alive task and stopping the app...
schtasks /Change /TN "PrtScn_KeepAlive" /DISABLE >nul 2>&1
taskkill /IM FullScreenShots.exe /F >nul 2>&1

echo [2/4] Removing keep-alive task...
schtasks /Delete /TN "PrtScn_KeepAlive" /F >nul 2>&1

echo [3/4] Removing Startup shortcut...
del "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\FullScreenShots.lnk" >nul 2>&1

echo [4/4] Restoring default PrintScreen behavior (Snipping Tool)...
reg delete "HKCU\Control Panel\Keyboard" /v PrintScreenKeyForSnippingEnabled /f >nul 2>&1

echo       Removing program files...
rd /s /q "%LOCALAPPDATA%\FullScreenShots" 2>nul

echo.
echo  Removed the app, task, shortcut, and registry override.
echo  Your pictures are untouched in Pictures\Screenshots
echo.
if not defined AUTO pause
exit /b 0
