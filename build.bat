@echo off
chcp 65001 >nul
setlocal EnableExtensions

pushd "%~dp0"

:: ============================================================================
:: Project configuration (UTF-8 WITHOUT BOM + CRLF, keep echo text ASCII)
:: ============================================================================
set "APP_NAME=Markle"
set "APP_ID_NAME=Markle"
set "APP_VERSION=1.1.0"
set "SLN_PATH=Markle.sln"
set "CSPROJ_PATH=Markle.Windows\Markle.Windows.csproj"
set "EXE_NAME=Markle.exe"
set "ISS_PATH=installer\Markle.iss"
set "SELF_CONTAINED=true"

echo ========================================================
echo  %APP_NAME% Release Build and Packaging (777Labs)
echo ========================================================

:: [1/6] Verify icon assets
if exist "assets\icon.ico" (
    echo [1/6] Icon asset verified: assets\icon.ico
    goto :run_build
)
goto :missing_icon

:run_build
:: [2/6] Run Release build
echo [2/6] Running Release build...
dotnet build "%SLN_PATH%" -c Release
if errorlevel 1 goto :fail_step

:: [3/6] Clean publish\ and publish self-contained single-file win-x64
echo [3/6] Publishing Release win-x64 (self-contained=%SELF_CONTAINED%)...
if exist "publish" rmdir /s /q "publish"
dotnet publish "%CSPROJ_PATH%" -c Release -r win-x64 --self-contained %SELF_CONTAINED% -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o "publish"
if errorlevel 1 goto :fail_step

:: [4/6] Verify required publish outputs and release docs
echo [4/6] Verifying publish outputs and release docs...
if not exist "publish\%EXE_NAME%" goto :missing_output
if not exist "assets\icon.ico" goto :missing_output
set "README_FILE="
if exist "README.md" set "README_FILE=README.md"
if not defined README_FILE if exist "README.txt" set "README_FILE=README.txt"
if not defined README_FILE goto :missing_docs
set "LICENSE_FILE="
if exist "LICENSE" set "LICENSE_FILE=LICENSE"
if not defined LICENSE_FILE if exist "LICENSE.txt" set "LICENSE_FILE=LICENSE.txt"
if not defined LICENSE_FILE goto :missing_docs
echo Required files verified OK.

:: [5/6] Build Inno Setup installer (single-line checks avoid cmd (x86) parenthesis bug)
echo [5/6] Building Inno Setup installer...
set "ISCC_EXE="
set "INSTALLER_BUILT=0"
for /f "delims=" %%I in ('where iscc 2^>nul') do (
    if not defined ISCC_EXE set "ISCC_EXE=%%I"
)
if not defined ISCC_EXE if exist "C:\Program Files\Inno Setup 7\ISCC.exe" set "ISCC_EXE=C:\Program Files\Inno Setup 7\ISCC.exe"
if not defined ISCC_EXE if exist "C:\Program Files (x86)\Inno Setup 7\ISCC.exe" set "ISCC_EXE=C:\Program Files (x86)\Inno Setup 7\ISCC.exe"
if not defined ISCC_EXE if exist "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" set "ISCC_EXE=C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
if not defined ISCC_EXE if exist "C:\Program Files\Inno Setup 6\ISCC.exe" set "ISCC_EXE=C:\Program Files\Inno Setup 6\ISCC.exe"
if not defined ISCC_EXE if exist "%LOCALAPPDATA%\Programs\Inno Setup 7\ISCC.exe" set "ISCC_EXE=%LOCALAPPDATA%\Programs\Inno Setup 7\ISCC.exe"
if not defined ISCC_EXE if exist "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" set "ISCC_EXE=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"

if not defined ISCC_EXE (
    echo [INFO] Inno Setup ISCC.exe was not found. Skipping installer step.
    goto :build_portable
)

echo Using ISCC: "%ISCC_EXE%"
"%ISCC_EXE%" "%ISS_PATH%"
if errorlevel 1 goto :fail_step
set "INSTALLER_BUILT=1"

:build_portable
:: [6/6] Build Portable ZIP (EXE bundle + README + LICENSE, excluding *.pdb and createdump.exe)
echo [6/6] Building Portable ZIP...
if not exist "dist" mkdir "dist"
set "STAGE_DIR=dist\_portable_stage"
set "PORTABLE_ZIP=dist\%APP_ID_NAME%_Portable_v%APP_VERSION%.zip"

if exist "%STAGE_DIR%" rmdir /s /q "%STAGE_DIR%"
if exist "%PORTABLE_ZIP%" del /f /q "%PORTABLE_ZIP%"
mkdir "%STAGE_DIR%"

robocopy "publish" "%STAGE_DIR%" /E /XF *.pdb createdump.exe /NFL /NDL /NJH /NJS /NC /NS /NP >nul
if errorlevel 8 goto :fail_step

copy /Y "%README_FILE%" "%STAGE_DIR%\" >nul
if errorlevel 1 goto :fail_step
copy /Y "%LICENSE_FILE%" "%STAGE_DIR%\" >nul
if errorlevel 1 goto :fail_step

powershell -NoProfile -Command "Compress-Archive -Path '%STAGE_DIR%\*' -DestinationPath '%PORTABLE_ZIP%' -Force"
if errorlevel 1 goto :fail_step

:: Clean temporary staging and publish directories (keep only dist\ release artifacts)
rmdir /s /q "%STAGE_DIR%"
if exist "publish" rmdir /s /q "publish"

echo ========================================================
echo  Build and packaging succeeded!
if "%INSTALLER_BUILT%"=="1" echo  Installer: dist\%APP_ID_NAME%_Setup_v%APP_VERSION%.exe
echo  Portable : %PORTABLE_ZIP%
echo ========================================================

popd
exit /b 0

:missing_icon
echo [ERROR] assets\icon.ico is missing.
popd
exit /b 1

:missing_output
echo [ERROR] Required file is missing in publish\ or assets\.
popd
exit /b 1

:missing_docs
echo [ERROR] README.md (or README.txt) and LICENSE (or LICENSE.txt) are required in the project root.
popd
exit /b 1

:fail_step
if defined STAGE_DIR if exist "%STAGE_DIR%" rmdir /s /q "%STAGE_DIR%"
echo [ERROR] Build or packaging step failed.
popd
exit /b 1
