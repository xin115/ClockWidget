@echo off
setlocal

set "DOTNET_EXE=dotnet"
if exist "E:\coding\repo\winSDK\dotnet\dotnet.exe" set "DOTNET_EXE=E:\coding\repo\winSDK\dotnet\dotnet.exe"

"%DOTNET_EXE%" publish "%~dp0ClockWinUI.csproj" -c Release -r win-x64 --self-contained true -o "%~dp0publish"
if errorlevel 1 exit /b %errorlevel%

echo Published to %~dp0publish
endlocal
