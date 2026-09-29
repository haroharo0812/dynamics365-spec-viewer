@echo off
rem 更新チェックのタスク登録を解除する
setlocal
set "TASK=D365SpecViewer 更新チェック"
schtasks /Delete /F /TN "%TASK%"
if errorlevel 1 exit /b 1
echo 解除しました: %TASK%
