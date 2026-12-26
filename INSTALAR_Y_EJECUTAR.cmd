@echo off
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0INSTALAR.ps1"
if errorlevel 1 (
  echo.
  echo La instalacion encontro un error. Revise el mensaje anterior.
  pause
)
