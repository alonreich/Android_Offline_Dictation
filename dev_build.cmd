@echo off
rem Builds the app for the phone. No questions, no phone needed. Result: _bench\real\com.offlinedictation.app-Signed.apk
setlocal
cd /d "%~dp0"
dotnet build OfflineDictation.Android\OfflineDictation.Android.csproj -c Release -o _bench\real -t:Rebuild || exit /b 1
powershell -NoProfile -ExecutionPolicy Bypass -File developer_tools\Check-Release.ps1 -Apk _bench\real\com.offlinedictation.app-Signed.apk
exit /b %ERRORLEVEL%
