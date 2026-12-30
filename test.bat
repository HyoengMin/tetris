@echo off
cd /d "%~dp0"
if not exist tests\bin mkdir tests\bin
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /main:Tests /out:tests\bin\Tests.exe Tetris.cs Game.cs Sound.cs tests\Tests.cs
if errorlevel 1 (echo Build failed & exit /b 1)
tests\bin\Tests.exe %*
exit /b %errorlevel%
