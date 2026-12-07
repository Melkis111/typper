@echo off
setlocal
cd /d "%~dp0"

dotnet publish -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
  -o dist
if errorlevel 1 (
  echo.
  echo Build failed.
  exit /b 1
)

copy /y README.md dist\ >nul
echo.
echo Done: dist\typper.exe
