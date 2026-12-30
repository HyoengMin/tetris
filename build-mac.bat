@echo off
cd /d "%~dp0"
set "DOTNET_EXE=dotnet"
if exist "%USERPROFILE%\.dotnet\dotnet.exe" set "DOTNET_EXE=%USERPROFILE%\.dotnet\dotnet.exe"
"%DOTNET_EXE%" run mac\pack.cs
if errorlevel 1 (echo Build failed & exit /b 1)
echo Built mac\dist
