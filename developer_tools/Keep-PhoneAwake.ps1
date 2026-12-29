# Keeps the USB phone from locking. Start it BEFORE any phone work, in the background, and LEAVE IT RUNNING, also between tasks and after your last answer.
#   powershell -File developer_tools/Keep-PhoneAwake.ps1          start (never ends by itself)
#   powershell -File developer_tools/Keep-PhoneAwake.ps1 -Stop    put the phone's own setting back. Only when the user says the phone work is over.
# Two protections: the phone's own "stay awake while charging" setting, which goes on working when this script or the session dies,
# and every 10 seconds a wake key plus an empty key (the wake key alone does not stop the lock timer). It never taps or types.
param(
    [string]$Adb = (Join-Path (Split-Path $PSScriptRoot) "_tools/android-sdk/platform-tools/adb.exe"),
    [int]$Seconds = 10,
    [switch]$Stop
)
$folder = Join-Path (Split-Path $PSScriptRoot) "_bench"
$null = New-Item -ItemType Directory -Force $folder
$kept = Join-Path $folder "stay-awake-original.txt"
if ($Stop) {
    $old = if (Test-Path $kept) { "$(Get-Content $kept)".Trim() } else { "0" }
    & $Adb shell settings put global stay_on_while_plugged_in $old
    if ($LASTEXITCODE -ne 0) { throw "The phone is not connected, so its setting was not put back." }
    if (Test-Path $kept) { Remove-Item $kept }
    "The phone may lock again (setting put back to $old)."
    return
}
$was = ""
while ($true) {
    # 7 = on any charger. Written again each time it was changed, for example after a phone restart.
    $state = "$(& $Adb shell 'settings get global stay_on_while_plugged_in; input keyevent KEYCODE_WAKEUP; input keyevent 0; dumpsys window policy 2>/dev/null | grep -m1 -oE showing=[a-z]+' 2>&1)".Trim()
    if ($state -match '^(\d+|null)\b' -and $Matches[1] -ne "7") {
        if (-not (Test-Path $kept)) { ($Matches[1] -replace "null", "0") | Set-Content $kept }
        $null = & $Adb shell settings put global stay_on_while_plugged_in 7 2>&1
    }
    $now = switch -Wildcard ($state) { "*showing=true*" { "LOCKED: ask the user to unlock the phone once" } "*showing=false*" { "awake" } default { "NO PHONE: check the USB cable. $state" } }
    if ($now -ne $was) { "$(Get-Date -Format HH:mm:ss) $now"; $was = $now }
    Start-Sleep -Seconds $Seconds
}
