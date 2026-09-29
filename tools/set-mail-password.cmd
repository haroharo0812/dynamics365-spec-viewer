@echo off
rem SMTP のパスワード（Gmail の場合はアプリ パスワード）を登録し、そのままテスト送信する
rem 入力した値は画面に表示されず、Windows の資格情報マネージャーに保存される
setlocal
cd /d "%~dp0.."
set "EXE=src\D365SpecViewer.Cli\bin\Release\net10.0\d365speccheck.exe"
if not exist "%EXE%" set "EXE=src\D365SpecViewer.Cli\bin\Debug\net10.0\d365speccheck.exe"
if not exist "%EXE%" (
  echo d365speccheck.exe が見つかりません。先に dotnet build D365SpecViewer.slnx -c Release を実行してください。
  exit /b 1
)
"%EXE%" --mail-password
pause
