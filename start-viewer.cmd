@echo off
setlocal
cd /d "%~dp0"

set "REL=src\D365SpecViewer.App\bin\Release\net10.0-windows\D365SpecViewer.App.exe"
set "DBG=src\D365SpecViewer.App\bin\Debug\net10.0-windows\D365SpecViewer.App.exe"

if exist "%REL%" (
  start "" "%REL%" %*
  exit /b
)

if exist "%DBG%" (
  start "" "%DBG%" %*
  exit /b
)

echo ビルドされていないため、dotnet build を実行します。
dotnet build D365SpecViewer.slnx -c Debug
if errorlevel 1 exit /b 1
start "" "%DBG%" %*
