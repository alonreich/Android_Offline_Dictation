# Copies the big speech files to the phone. Run it after a first install or a reinstall, with the phone connected by USB.
param([string]$Adb = (Join-Path (Split-Path $PSScriptRoot) "_tools/android-sdk/platform-tools/adb.exe"))
# Not "Stop": adb writes its normal messages where errors go, and Windows PowerShell would end the script at the first one. Exit codes and sizes decide.
$ErrorActionPreference = "Continue"
$from = Join-Path (Split-Path $PSScriptRoot) "speech-files"
$to = "/sdcard/Android/data/com.offlinedictation.app/files"
$files = @(Get-ChildItem $from -Recurse -File -ErrorAction SilentlyContinue)
if (-not $files.Count) { throw "The speech-files folder is missing or empty. Restore it first: docs/setup.md" }
if (-not (& $Adb shell pm path com.offlinedictation.app 2>$null)) { throw "Install the app on the phone first." }
function SizeOf([string]$path) { "$(& $Adb shell "stat -c %s $path 2>/dev/null" 2>$null)".Trim() }
foreach ($file in $files) {
    $folder = $file.Directory.Name
    $target = "$to/$folder/$($file.Name)"
    if ((SizeOf $target) -eq "$($file.Length)") { "Already there: $folder/$($file.Name)"; continue }
    # 755 lets the app read a folder that was made over USB.
    $null = & $Adb shell "mkdir -p $to/$folder && chmod 755 $to/$folder" 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Could not make the folder $folder on the phone." }
    "Copying: $folder/$($file.Name) ({0:N0} MB)" -f [Math]::Max(1, $file.Length / 1MB)
    # The app uses a file as soon as it has its real name, so it gets that name only when all of it has arrived.
    $answer = (& $Adb push $file.FullName "$target.part" 2>&1 | ForEach-Object { "$_" }) -join " "
    if ($LASTEXITCODE -ne 0) { throw "Copy failed: $($file.Name). $answer" }
    if ((SizeOf "$target.part") -ne "$($file.Length)") { throw "Copy failed: $($file.Name) did not arrive completely." }
    $null = & $Adb shell "mv -f $target.part $target" 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Copy failed: $($file.Name) could not get its name." }
}
"Done. Open Offline Dictation to check."
