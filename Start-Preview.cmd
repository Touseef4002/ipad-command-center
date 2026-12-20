@echo off
setlocal
if exist "%~dp0.local\dotnet\dotnet.exe" set "DOTNET_ROOT_X64=%~dp0.local\dotnet"
if not exist "%~dp0artifacts\portable\CommandCenter.exe" (
  echo Publish the Windows preview first. See Build and check in README.md.
  pause
  exit /b 1
)
start "" "%~dp0artifacts\portable\CommandCenter.exe"
