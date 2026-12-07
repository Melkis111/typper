@echo off
setlocal
cd /d "%~dp0"
if exist "dist\typper.exe" (
  "dist\typper.exe" %*
) else if exist "bin\Debug\net9.0-windows10.0.19041.0\typper.exe" (
  "bin\Debug\net9.0-windows10.0.19041.0\typper.exe" %*
) else (
  dotnet run -- %*
)
if errorlevel 1 pause
