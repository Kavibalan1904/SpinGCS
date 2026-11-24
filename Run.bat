@echo off
setlocal
cd /d "%~dp0"

set "APP_EXE=%~dp0src\SpinGCS.App\bin\Debug\net8.0-windows\SpinGCS.App.exe"

if exist "%APP_EXE%" (
    start "" "%APP_EXE%"
    exit /b 0
)

echo SpinGCS executable not found. Running one-time build...
set "PATH=%USERPROFILE%\.dotnet;%PATH%"
set "DOTNET_ROOT=%USERPROFILE%\.dotnet"
set "DOTNET_CLI_HOME=%~dp0.dotnet_home"
set "DOTNET_NOLOGO=1"
dotnet build src\SpinGCS.App\SpinGCS.App.csproj -c Debug
if %ERRORLEVEL% EQU 0 (
    start "" "%APP_EXE%"
) else (
    echo Build failed. Press any key to continue...
    pause
)
