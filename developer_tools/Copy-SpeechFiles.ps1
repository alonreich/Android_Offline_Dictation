# Copies the big speech files to the phone. Run it after a first install or a reinstall, with the phone connected by USB.
param([string]$Adb = (Join-Path (Split-Path $PSScriptRoot) "_tools/android-sdk/platform-tools/adb.exe"))
$ErrorActionPreference = "Stop"
$from = Join-Path (Split-Path $PSScriptRoot) "speech-files"
$to = "/sdcard/Android/data/com.offlinedictation.app/files"
if (-not (& $Adb shell pm path com.offlinedictation.app)) { throw "Install the app on the phone first." }
foreach ($file in Get-ChildItem $from -Recurse -File) {
    $folder = $file.Directory.Name
    $target = "$to/$folder/$($file.Name)"
    $size = & $Adb shell "stat -c %s $target 2>/dev/null"
    if ("$size".Trim() -eq "$($file.Length)") { "Already there: $folder/$($file.Name)"; continue }
    # 755 lets the app read a folder that was made over USB.
    & $Adb shell "mkdir -p $to/$folder && chmod 755 $to/$folder"
    & $Adb push $file.FullName $target
    if ($LASTEXITCODE -ne 0) { throw "Copy failed: $($file.Name)" }
}
"Done. Open Offline Dictation to check."
