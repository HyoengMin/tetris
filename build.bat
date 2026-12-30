@echo off
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /optimize /target:winexe /out:Tetris.exe Tetris.cs Game.cs Sound.cs
if errorlevel 1 (echo Build failed & pause & exit /b 1)
echo Built Tetris.exe
