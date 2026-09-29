@echo off
rem Dynamics 365 調査結果の更新チェックを Windows タスクスケジューラへ登録する
rem 使い方: register-auto-check.cmd [曜日 (MON..SUN)] [時刻 (HH:MM)]
setlocal
cd /d "%~dp0.."

set "DAY=%~1"
set "TIME_=%~2"
if "%DAY%"=="" set "DAY=MON"
if "%TIME_%"=="" set "TIME_=09:00"

set "EXE=src\D365SpecViewer.Cli\bin\Release\net10.0\d365speccheck.exe"
if not exist "%EXE%" set "EXE=src\D365SpecViewer.Cli\bin\Debug\net10.0\d365speccheck.exe"
if not exist "%EXE%" (
  echo d365speccheck.exe が見つかりません。先に dotnet build D365SpecViewer.slnx を実行してください。
  exit /b 1
)

for %%I in ("%EXE%") do set "EXE=%%~fI"
set "TASK=D365SpecViewer 更新チェック"

schtasks /Create /F /TN "%TASK%" /TR "\"%EXE%\" --quiet" /SC WEEKLY /D %DAY% /ST %TIME_%
if errorlevel 1 exit /b 1
echo.
echo 登録しました: %TASK%（毎週 %DAY% %TIME_%）
echo 報告書の出力先: %APPDATA%\D365SpecViewer\learn-snapshots\reports
