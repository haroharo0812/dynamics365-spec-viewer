@echo off
rem Dynamics 365 調査結果の更新チェックを Windows タスクスケジューラへ登録する
rem 使い方:
rem   register-auto-check.cmd                 毎日 09:00
rem   register-auto-check.cmd DAILY 18:30     毎日 18:30
rem   register-auto-check.cmd MON 09:00       毎週月曜 09:00（MON..SUN）
setlocal
cd /d "%~dp0.."

set "WHEN=%~1"
set "AT=%~2"
if "%WHEN%"=="" set "WHEN=DAILY"
if "%AT%"=="" set "AT=09:00"

set "EXE=src\D365SpecViewer.Cli\bin\Release\net10.0\d365speccheck.exe"
if not exist "%EXE%" set "EXE=src\D365SpecViewer.Cli\bin\Debug\net10.0\d365speccheck.exe"
if not exist "%EXE%" (
  echo d365speccheck.exe が見つかりません。先に dotnet build D365SpecViewer.slnx -c Release を実行してください。
  exit /b 1
)

for %%I in ("%EXE%") do set "EXE=%%~fI"
set "TASK=D365SpecViewer 更新チェック"

if /I "%WHEN%"=="DAILY" (
  schtasks /Create /F /TN "%TASK%" /TR "\"%EXE%\" --quiet" /SC DAILY /ST %AT%
  set "PLAN=毎日 %AT%"
) else (
  schtasks /Create /F /TN "%TASK%" /TR "\"%EXE%\" --quiet" /SC WEEKLY /D %WHEN% /ST %AT%
  set "PLAN=毎週 %WHEN% %AT%"
)
if errorlevel 1 exit /b 1

echo.
setlocal enabledelayedexpansion
echo 登録しました: %TASK%（!PLAN!）
endlocal
echo 報告書の出力先: %APPDATA%\D365SpecViewer\learn-snapshots\reports
