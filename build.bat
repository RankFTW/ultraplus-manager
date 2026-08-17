@echo off
echo Building UltraPlus Mod Manager...

py .\update_version.py
py .\scripts\build_game_data.py
dotnet clean -c Release -p:Platform=x64
dotnet publish -c Release -p:Platform=x64

echo Build complete. Output in bin\Release\net8.0-windows\

if exist "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" (
    echo Creating installer...
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer.iss
    echo Installer created in installer\ folder
) else (
    echo Inno Setup not found. Install from https://jrsoftware.org/isinfo.php to create installer
)

pause