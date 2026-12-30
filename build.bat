@echo off
setlocal
cd /d "%~dp0"
echo Building UltraPlus Mod Manager...

py .\update_version.py
if errorlevel 1 exit /b 1
py .\scripts\build_game_data.py
if errorlevel 1 exit /b 1

dotnet clean UltraPlusModManager.csproj -c Release -p:Platform=x64
if errorlevel 1 exit /b 1

set "PUBLISH_DIR=bin\x64\Release\net8.0-windows10.0.19041.0\win-x64\publish"
if exist "%PUBLISH_DIR%" rmdir /s /q "%PUBLISH_DIR%"
if exist "%PUBLISH_DIR%" (
    echo Error: Could not remove "%PUBLISH_DIR%". Close any running UltraPlusManager.exe and try again.
    exit /b 1
)

dotnet publish UltraPlusModManager.csproj -c Release -p:Platform=x64 -r win-x64 --self-contained true
if errorlevel 1 exit /b 1

if not exist "%PUBLISH_DIR%\UltraPlusManager.exe" (
    echo Error: Expected output "%PUBLISH_DIR%\UltraPlusManager.exe" was not produced.
    exit /b 1
)

echo Build complete. Output in %PUBLISH_DIR%\

if exist "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" (
    echo Creating installer...
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer.iss
    if errorlevel 1 (
        echo Error: Installer build failed.
        exit /b 1
    )
    echo Installer created in installer\ folder
) else (
    echo Inno Setup not found. Install from https://jrsoftware.org/isinfo.php to create installer
)

pause