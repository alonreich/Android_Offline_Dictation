# Lets the app restart its own bubble after the phone killed it. Run once after a first install, with the phone connected by USB.
# An update keeps this. Uninstalling the app removes it. Undo: adb shell pm revoke com.offlinedictation.app android.permission.WRITE_SECURE_SETTINGS
param([string]$Adb = (Join-Path (Split-Path $PSScriptRoot) "_tools/android-sdk/platform-tools/adb.exe"))
$ErrorActionPreference = "Stop"
& $Adb shell pm grant com.offlinedictation.app android.permission.WRITE_SECURE_SETTINGS
if ($LASTEXITCODE -ne 0) { throw "Not allowed. On Xiaomi, switch on 'USB debugging (Security settings)' in Developer options first." }
"Done. The bubble now repairs itself."
