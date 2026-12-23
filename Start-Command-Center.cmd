@echo off
setlocal
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0scripts\CommandCenter.ps1" Start
if errorlevel 1 (
  pause
  exit /b 1
)
