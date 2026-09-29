@echo off
rem 更新チェックを今すぐ 1 回実行する（報告書をブラウザーで開く）
setlocal
cd /d "%~dp0.."
set "EXE=src\D365SpecViewer.Cli\bin\Release\net10.0\d365speccheck.exe"
if not exist "%EXE%" set "EXE=src\D365SpecViewer.Cli\bin\Debug\net10.0\d365speccheck.exe"
if not exist "%EXE%" (
  echo d365speccheck.exe が見つかりません。先に dotnet build D365SpecViewer.slnx を実行してください。
  exit /b 1
)
"%EXE%" --open %*
