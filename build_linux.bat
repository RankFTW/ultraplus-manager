@echo off
setlocal enabledelayedexpansion

echo ============================================
echo  Ultra+ Manager Linux Build Script
echo ============================================
echo.

:: Sync version into Linux .csproj from linux/Version.txt
py .\update_version.py --linux
if errorlevel 1 (
    echo ERROR: Version sync failed!
    exit /b 1
)

:: Read version from linux/Version.txt
set /p VERSION=<linux\Version.txt
echo Version: %VERSION%
echo.

:: Set paths
set PROJECT_PATH=linux\UltraPlusManager.Linux\UltraPlusManager.Linux.csproj
set OUTPUT_DIR=linux\UltraPlusManager.Linux\bin\Release\net8.0\linux-x64\publish
set PACKAGE_DIR=linux\package
set PACKAGE_NAME=UltraPlusManager-Linux-v%VERSION%

:: Clean previous builds
echo [1/5] Cleaning previous builds...
if exist "%OUTPUT_DIR%" rmdir /s /q "%OUTPUT_DIR%"
if exist "%PACKAGE_DIR%" rmdir /s /q "%PACKAGE_DIR%"
echo Done.
echo.

:: Run tests first
echo [2/5] Running tests...
dotnet test linux\UltraPlusManager.Linux.Tests\UltraPlusManager.Linux.Tests.csproj --configuration Release --verbosity minimal
if errorlevel 1 (
    echo.
    echo ERROR: Tests failed! Aborting build.
    exit /b 1
)
echo Done.
echo.

:: Build and publish for Linux x64 (standard publish, not single-file)
echo [3/5] Publishing for Linux x64...
dotnet publish "%PROJECT_PATH%" ^
    --configuration Release ^
    --runtime linux-x64 ^
    --self-contained true ^
    --output "%OUTPUT_DIR%"

if errorlevel 1 (
    echo.
    echo ERROR: Build failed!
    exit /b 1
)
echo Done.
echo.

:: Create package directory
echo [4/5] Creating package...
mkdir "%PACKAGE_DIR%\%PACKAGE_NAME%"

:: Copy all published files (DLLs, native libs, etc.)
xcopy "%OUTPUT_DIR%\*" "%PACKAGE_DIR%\%PACKAGE_NAME%\" /E /I /Q /Y

:: Copy gamedata.json
copy /Y "gamedata.json" "%PACKAGE_DIR%\%PACKAGE_NAME%\"

:: Copy Assets (thumbnails)
xcopy "Assets" "%PACKAGE_DIR%\%PACKAGE_NAME%\Assets\" /E /I /Q /Y

:: Create README for Linux users
echo # Ultra+ Manager for Linux > "%PACKAGE_DIR%\%PACKAGE_NAME%\README.txt"
echo. >> "%PACKAGE_DIR%\%PACKAGE_NAME%\README.txt"
echo Version: %VERSION% >> "%PACKAGE_DIR%\%PACKAGE_NAME%\README.txt"
echo. >> "%PACKAGE_DIR%\%PACKAGE_NAME%\README.txt"
echo ## Installation >> "%PACKAGE_DIR%\%PACKAGE_NAME%\README.txt"
echo. >> "%PACKAGE_DIR%\%PACKAGE_NAME%\README.txt"
echo 1. Extract this archive to your preferred location >> "%PACKAGE_DIR%\%PACKAGE_NAME%\README.txt"
echo 2. Make the executable runnable: chmod +x UltraPlusManager.Linux >> "%PACKAGE_DIR%\%PACKAGE_NAME%\README.txt"
echo 3. Run: ./UltraPlusManager.Linux >> "%PACKAGE_DIR%\%PACKAGE_NAME%\README.txt"
echo. >> "%PACKAGE_DIR%\%PACKAGE_NAME%\README.txt"

echo Done.
echo.

:: Create tar.gz archive (requires tar, available on Windows 10+)
echo [5/5] Creating archive...
cd "%PACKAGE_DIR%"
tar -czvf "%PACKAGE_NAME%.tar.gz" "%PACKAGE_NAME%"
cd ..\..

if exist "%PACKAGE_DIR%\%PACKAGE_NAME%.tar.gz" (
    echo.
    echo ============================================
    echo  Build Complete!
    echo ============================================
    echo.
    echo Package created: %PACKAGE_DIR%\%PACKAGE_NAME%.tar.gz
    echo.
    echo To publish this Linux release and update the stable download link:
    echo   py scripts\upload_linux_version_s3.py
    echo.
) else (
    echo.
    echo WARNING: tar.gz creation may have failed.
    echo Package folder available at: %PACKAGE_DIR%\%PACKAGE_NAME%
    echo.
)

endlocal
