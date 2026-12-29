@echo off
rem Double-click me. Connect the phone by USB first.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0developer_tools\Install-App.ps1" %*
if not defined AGENT timeout /t 60
