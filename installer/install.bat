@echo off
setlocal EnableDelayedExpansion
title FullScreenShots - Install

REM /Y flag = non-interactive: disables Snipping Tool on PrtScn, no pauses.
set "AUTO="
if /I "%~1"=="/Y" set "AUTO=1"
set "APP_VERSION=1.0.0"

echo.
echo  ============================================
echo   FullScreenShots v%APP_VERSION% - Install
echo   Press PrintScreen -^> full-screen PNG in
echo   your Pictures\Screenshots folder
echo  ============================================
echo.

REM ---------- 1. Locate the .NET Framework compiler (built into Windows) ----
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo [ERROR] .NET Framework 4.x compiler not found.
    echo         FullScreenShots needs the .NET Framework that ships with
    echo         Windows 10/11. On supported systems this never happens.
    goto :fail
)
echo [1/5] Found .NET compiler: %CSC%

REM ---------- 1b. Stop any previously installed copy BEFORE recompiling ------
REM (also pause the keep-alive task so it cannot revive the old exe mid-swap)
schtasks /Change /TN "PrtScn_KeepAlive" /DISABLE >nul 2>&1
taskkill /IM FullScreenShots.exe /F >nul 2>&1
ping -n 2 127.0.0.1 >nul

REM ---------- 2. Compile the app into a per-user folder ---------------------
set "APPDIR=%LOCALAPPDATA%\FullScreenShots"
if not exist "%APPDIR%" mkdir "%APPDIR%"

copy /y "%~dp0..\src\FullScreenShots.cs" "%APPDIR%\FullScreenShots.cs" >nul
if errorlevel 1 ( echo [ERROR] Cannot read source file. & goto :fail )
copy /y "%~dp0..\src\Shutter.cs" "%APPDIR%\Shutter.cs" >nul
if errorlevel 1 ( echo [ERROR] Cannot read Shutter.cs. & goto :fail )
copy /y "%~dp0..\assets\shutter.wav" "%APPDIR%\shutter.wav" >nul
if errorlevel 1 ( echo [ERROR] Cannot read shutter.wav. & goto :fail )

if not exist "%APPDIR%\FullScreenShots.cs" (
    echo [ERROR] Source file missing after copy.
    goto :fail
)
if not exist "%APPDIR%\Shutter.cs" (
    echo [ERROR] Shutter.cs missing after copy.
    goto :fail
)
if not exist "%APPDIR%\shutter.wav" (
    echo [ERROR] shutter.wav missing after copy.
    goto :fail
)

"%CSC%" /nologo /target:winexe /platform:AnyCPU /out:"%APPDIR%\FullScreenShots.exe" ^
    /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
    /res:"%APPDIR%\shutter.wav",FullScreenShots.shutter.wav ^
    "%APPDIR%\FullScreenShots.cs" "%APPDIR%\Shutter.cs"
if errorlevel 1 ( echo [ERROR] Compilation failed. & goto :fail )
echo [2/5] Compiled: %APPDIR%\FullScreenShots.exe

REM ---------- 3. Launch the fresh build and verify it stays alive ------------
start "" "%APPDIR%\FullScreenShots.exe"
ping -n 3 127.0.0.1 >nul
tasklist | findstr /I "FullScreenShots" >nul
if errorlevel 1 ( echo [ERROR] App did not stay running after launch. & goto :fail )
echo [3/5] App is running - PrintScreen is live right now

REM ---------- 4. Startup shortcut (launch at login) --------------------------
set "STARTUP=%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup"
powershell -NoProfile -Command ^
  "$ws = New-Object -ComObject WScript.Shell;" ^
  "$lnk = $ws.CreateShortcut('%STARTUP%\FullScreenShots.lnk');" ^
  "$lnk.TargetPath = '%APPDIR%\FullScreenShots.exe';" ^
  "$lnk.WorkingDirectory = '%APPDIR%';" ^
  "$lnk.Description = 'PrintScreen saves full-screen PNG to Pictures\Screenshots';" ^
  "$lnk.Save()"
if errorlevel 1 ( echo [WARN ] Could not create Startup shortcut - app still works until reboot ) else (
    echo [4/5] Startup shortcut created - runs at every login )

REM ---------- 5. Keep-alive task (self-heal every 60 s) ----------------------
set "VBS=%APPDIR%\watchdog-launcher.vbs"
set "PS1=%APPDIR%\watchdog.ps1"

> "%PS1%" echo $exe = "$env:LOCALAPPDATA\FullScreenShots\FullScreenShots.exe"
>>"%PS1%" echo if (-not (Get-Process FullScreenShots -ErrorAction SilentlyContinue)) ^{
>>"%PS1%" echo     if (Test-Path $exe) { Start-Process -FilePath $exe }
>>"%PS1%" echo ^}

> "%VBS%" echo CreateObject("WScript.Shell"^).Run "powershell.exe -NoProfile -ExecutionPolicy Bypass -File ""%PS1%""", 0, False

schtasks /Create /F /SC MINUTE /MO 1 /TN "PrtScn_KeepAlive" /TR "wscript.exe \"%VBS%\"" >nul 2>&1
if errorlevel 1 (
    echo [WARN ] Could not create keep-alive task - app will still run,
    echo         it just will not auto-revive if something kills it.
) else (
    echo [5/5] Keep-alive task created - self-heals within 60 s )

REM ---------- Optional: stop PrtScn from ALSO opening Snipping Tool ----------
if defined AUTO (
    reg add "HKCU\Control Panel\Keyboard" /v PrintScreenKeyForSnippingEnabled /t REG_DWORD /d 0 /f >nul
    echo        [/Y] Registry updated - PrtScn belongs to FullScreenShots only.
    goto :done
)
choice /C YN /N /T 15 /D N /M "Also disable Snipping Tool on PrtScn so ONLY this app handles the key? [Y/N] "
if errorlevel 2 goto :skipreg
reg add "HKCU\Control Panel\Keyboard" /v PrintScreenKeyForSnippingEnabled /t REG_DWORD /d 0 /f >nul
echo        Registry updated - PrtScn belongs to FullScreenShots only.
goto :done
:skipreg
echo        Keeping Windows default as well - you can press either way.

:done
schtasks /Change /TN "PrtScn_KeepAlive" /ENABLE >nul 2>&1
echo.
echo  ============================================
echo   DONE - try it: press PrintScreen now.
echo   Files land in: %USERPROFILE%\Pictures\Screenshots
echo  ============================================
if not defined AUTO pause
exit /b 0

:fail
schtasks /Change /TN "PrtScn_KeepAlive" /ENABLE >nul 2>&1
echo.
echo  Installation FAILED - see messages above.
if not defined AUTO pause
exit /b 1
