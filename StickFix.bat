@echo off
rem Starts StickFix elevated (required for "Hide physical pad").
setlocal
set "EXE=%~dp0publish\StickFix.exe"
if not exist "%EXE%" set "EXE=%~dp0Gui\publish\StickFix.exe"
if not exist "%EXE%" (
  echo Build first: dotnet publish Gui\Gui.csproj -c Release -r win-x64 --self-contained false -o Gui\publish
  pause
  exit /b 1
)
powershell -NoProfile -Command "Start-Process -FilePath '%EXE%' -Verb RunAs"
