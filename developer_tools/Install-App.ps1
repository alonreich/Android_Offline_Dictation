# Installs Offline Dictation on the USB phone and sets everything up by itself: finds the phone, picks its profile, installs, copies the speech files,
# allows everything, tests that the bubble survives a kill, and asks the app itself whether it is ready.
# What cannot be done over USB is tapped by itself where the app's own arrow points. Only what is left becomes a walkthrough that watches the phone and goes on by itself.
#
#   People: double-click Install.cmd
#   AI agents: powershell -File developer_tools/Install-App.ps1 -Agent      never waits for a person; read _bench/install/report.json afterwards (docs/install.md)
param(
    [string]$Adb, [string]$Serial, [string]$Apk,
    [switch]$Agent,          # no waiting: a step that needs a person is reported and skipped
    [switch]$ProbeOnly,      # only look: which phone, which profile, what changed since the last good installation
    [switch]$NoVoiceNotes,   # do not allow the WhatsApp voice note folder
    [switch]$NoTap,          # the person taps, this script only watches
    [int]$GuideMinutes = 20  # how long one walkthrough step waits for the person
)
$ErrorActionPreference = "Continue"
$root = Split-Path $PSScriptRoot
$app = "com.offlinedictation.app"; $service = "$app/$app.DictationService"; $tag = "OfflineDictation"
$out = Join-Path $root "_bench/install"; $null = New-Item -ItemType Directory -Force $out
$noTaps = [bool]$NoTap
$steps = New-Object System.Collections.ArrayList; $profile_ = $null; $phone = [ordered]@{}; $changes = @()
$agentMode = $Agent -or $env:AGENT

# ---------- small helpers ----------
function Say([string]$text, [string]$colour = "Gray") { Write-Host $text -ForegroundColor $colour }
function Phone([string]$command) { ((& $script:Adb shell $command 2>&1 | ForEach-Object { "$_" }) -join "`n").Trim() }
function Done([string]$name, [bool]$ok, [string]$how) {
    $null = $steps.Add([ordered]@{ step = $name; ok = $ok; how = $how })
    if ($ok) { Say "  OK    $name  ($how)" "Green" } else { Say "  TODO  $name  ($how)" "Yellow" }
}
function Picture([string]$name) {
    $null = Phone "screencap -p /data/local/tmp/install.png"
    $null = & $script:Adb pull /data/local/tmp/install.png (Join-Path $out "$name.png") 2>&1
    $null = Phone "rm -f /data/local/tmp/install.png"
}
function Locked { (Phone "dumpsys window policy 2>/dev/null | grep -m1 -oE 'showing=[a-z]+'") -eq "showing=true" }

# Shows short steps and looks again every 2 seconds. It goes on by itself the moment the phone is right.
function Guide([string]$title, [string[]]$say, [scriptblock]$right, [scriptblock]$open, [switch]$Tap) {
    if ($noTaps) { $Tap = $false }
    if (& $right) { return $true }
    if ($open) { $script:since = Phone "date '+%m-%d %H:%M:%S.000'"; & $open }
    $limit = (Get-Date).AddSeconds($(if ($agentMode) { if ($Tap) { 45 } else { 0 } } else { 60 * $GuideMinutes }))
    $quiet = (Get-Date).AddSeconds($(if ($Tap) { 25 } else { 0 })); $told = $false; $again = (Get-Date).AddSeconds(60)
    $last = ""; $taps = 0; $tapped = Get-Date
    while ($true) {
        if (& $right) { if ($told) { Say "  Great!" "Green" }; return $true }
        $now = Get-Date
        if ($Tap -and $taps -lt 12) {
            # Only while our own guide is on the phone, only where its arrow points, and only when the arrow has stood still.
            $line = Arrow
            if ($line -match "guide at (\d+) (\d+)" -and ($line -ne $last -or ($now - $tapped).TotalSeconds -gt 5)) {
                $x, $y = $Matches[1], $Matches[2]
                Start-Sleep -Milliseconds 700
                if ((Arrow) -eq $line -and -not (& $right)) { $null = Phone "input tap $x $y"; $last = $line; $taps++; $tapped = Get-Date }
            }
        }
        if ($now -gt $limit) { Picture ($title -replace "[^A-Za-z0-9]+", "-"); return $false }
        if (-not $agentMode -and -not $told -and $now -gt $quiet) {
            $told = $true
            Say ""; Say "  LOOK AT THE PHONE: $title" "Cyan"
            $n = 0; foreach ($line_ in $say) { $n++; Say "    $n. $line_" "White" }
            Say "  I am watching. This goes on by itself." "DarkGray"
            [Console]::Beep(880, 200)
        }
        if ($told -and $open -and $now -gt $again) { $again = $now.AddSeconds(60); [Console]::Beep(660, 150); if (-not (Locked)) { & $open } }
        $null = Phone "input keyevent 0"
        Start-Sleep -Seconds 2
    }
}
function Arrow { "$((Phone "logcat -d -s ${tag}:I -T '$script:since' 2>/dev/null | grep -E 'guide( at|:)'") -split "`n" | Select-Object -Last 1)" }

# ---------- 1. the phone ----------
Say "Offline Dictation: installation" "Cyan"
if (-not $Adb) {
    $Adb = @((Join-Path $root "_tools/android-sdk/platform-tools/adb.exe"), "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe", (Get-Command adb -ErrorAction SilentlyContinue).Source) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}
if (-not $Adb) { Say "adb is missing. Put Android platform-tools in _tools/android-sdk/platform-tools." "Red"; exit 2 }
$book = Get-Content (Join-Path $PSScriptRoot "phone-profiles.json") -Raw | ConvertFrom-Json
$null = & $Adb start-server 2>&1

function PhoneState {
    $lines = @(& $Adb devices 2>$null | Select-Object -Skip 1 | Where-Object { $_ -match "\S+\s+\S+" })
    if ($Serial) { $lines = @($lines | Where-Object { ($_ -split "\s+")[0] -eq $Serial }) }
    if ($lines.Count -eq 0) { return "none" }
    if ($lines.Count -gt 1) { return "many" }
    $parts = $lines[0] -split "\s+"; $env:ANDROID_SERIAL = $parts[0]; $parts[1]
}
# Even with USB debugging off, Windows tells who made the plugged phone.
function PluggedProfile {
    $ids = @(Get-CimInstance Win32_PnPEntity -Filter "DeviceID LIKE 'USB\\VID_%'" -ErrorAction SilentlyContinue | ForEach-Object { if ($_.DeviceID -match "VID_([0-9A-F]{4})") { $Matches[1] } })
    $book.profiles | Where-Object { @($_.usb | Where-Object { $ids -contains $_ }).Count } | Select-Object -First 1
}
$told = ""; $limit = (Get-Date).AddMinutes($(if ($agentMode) { 0 } else { $GuideMinutes }))
while (($state = PhoneState) -ne "device") {
    $say = switch ($state) {
        "none" { $seen = PluggedProfile; if ($seen) { $(if ($seen.id -eq "standard") { "I see a phone. Now on the phone:" } else { "I see a phone: $($seen.name). Now on the phone:" }); $seen.debugging } else { "Connect the phone with a USB cable that can carry data." } }
        "unauthorized" { "On the phone: tick 'Always allow from this computer', then tap Allow." }
        "many" { "More than one phone is connected. Leave only one (or use -Serial)." }
        default { "The phone answers '$state'. Pull the cable out and put it back." }
    }
    if ("$say" -ne $told) { $told = "$say"; Say ""; $say | ForEach-Object { Say "  $_" "White" } }
    if ((Get-Date) -gt $limit) { Say "No phone to work on ($state)." "Red"; exit 2 }
    Start-Sleep -Seconds 2
}
function Prop([string]$name) { Phone "getprop $name" }
$maker = "$(Prop ro.product.manufacturer) $(Prop ro.product.brand)"
$profile_ = $book.profiles | Where-Object { $maker -match "(?i)$($_.maker)" } | Select-Object -First 1
$variant = @($profile_.variants | Where-Object { $_ -and (Prop $_.property) -match $_.like }) | Select-Object -First 1
$tested = $profile_.tested; if ($variant -and $null -ne $variant.tested) { $tested = $variant.tested }
$phone.name = if (Prop ro.product.marketname) { Prop ro.product.marketname } else { "$(Prop ro.product.manufacturer) $(Prop ro.product.model)" }
$phone.device = Prop ro.product.device
$phone.profile = $profile_.id; $phone.variant = "$($variant.name)"
$phone.android = [int](Prop ro.build.version.sdk)
$phone.build = Prop ro.build.version.incremental
$watch = @("com.android.settings", "com.google.android.permissioncontroller", "com.google.android.documentsui", "com.whatsapp") + @($profile_.watch)
$phone.versions = [ordered]@{}
foreach ($p in $watch) { $v = Phone "dumpsys package $p 2>/dev/null | grep -m1 versionName | cut -d= -f2"; if ($v) { $phone.versions[$p] = $v } }
Say "  Phone: $($phone.name), Android $(Prop ro.build.version.release)$(if ($variant) { ', ' + $variant.name })" "White"
Say "  Profile: $($profile_.name)$(if (-not $tested) { ' (never tried on a real phone yet)' })" "White"

# What changed since the last good installation on this model: menus may have moved.
$knownFile = Join-Path $PSScriptRoot "known-phones.json"
$known = if (Test-Path $knownFile) { Get-Content $knownFile -Raw | ConvertFrom-Json } else { [pscustomobject]@{} }
$before = $known.($phone.device)
if (-not $before) { $changes += "first installation on this model" }
else {
    foreach ($k in "android", "build") { if ("$($before.$k)" -ne "$($phone.$k)") { $changes += "${k}: $($before.$k) -> $($phone.$k)" } }
    foreach ($p in $phone.versions.Keys) { if ("$($before.versions.$p)" -ne "$($phone.versions[$p])") { $changes += "${p}: $($before.versions.$p) -> $($phone.versions[$p])" } }
}
$startPage = $null
foreach ($page in @($profile_.startPages)) {
    if (-not $page) { continue }
    if ((Phone "cmd package resolve-activity --brief $page 2>/dev/null | tail -1") -match "/") { $startPage = $page; break }
}
if (@($profile_.startPages).Count -and -not $startPage) { $changes += "no known auto-start page exists on this phone: find the new one and add it to phone-profiles.json" }
foreach ($c in $changes) { Say "  CHANGED: $c" "Yellow" }

# The version of this app that is on the phone now. Empty when there is none.
function AppVersion { $about = Phone "dumpsys package $app 2>/dev/null | grep -m2 -E 'version(Code|Name)='"; if ($about -match "versionCode=(\d+)") { $code_ = $Matches[1]; if ($about -match "versionName=(\S+)") { "$($Matches[1]) ($code_)" } } }
function Report([int]$code) {
    [ordered]@{ time = (Get-Date -Format s); app = "$(AppVersion)"; phone = $phone; profileTested = [bool]$tested; changed = @($changes); startPage = $startPage; steps = @($steps); ready = ($code -eq 0) } |
        ConvertTo-Json -Depth 6 | Set-Content (Join-Path $out "report.json") -Encoding UTF8
}
if ($ProbeOnly) { Report 1; Say "Only looked. Report: _bench/install/report.json"; exit 0 }
if ($phone.android -lt 33 -or (Prop ro.product.cpu.abilist) -notmatch "arm64-v8a") { Done "Phone can run the app" $false "needs Android 13 and arm64"; Report 1; exit 1 }

# ---------- 2. keep it awake ----------
$stay = Phone "settings get global stay_on_while_plugged_in"
if ($stay -ne "7") { $null = Phone "settings put global stay_on_while_plugged_in 7" }
$null = Phone "input keyevent KEYCODE_WAKEUP; input keyevent 0"
try {
    if (-not (Guide "Unlock the phone once" @("Unlock the phone. It stays on until the end.") { -not (Locked) })) { Done "Phone unlocked" $false "the user must unlock it once"; Report 1; exit 1 }
    Done "Phone stays awake" $true "while on USB"

    # ---------- 3. the app ----------
    $openDeveloper = { $null = Phone "am start -a android.settings.APPLICATION_DEVELOPMENT_SETTINGS" }
    $built = Join-Path $root "_bench/real/com.offlinedictation.app-Signed.apk"
    if (-not $Apk) {
        $Apk = $built
        $newest = Get-ChildItem (Join-Path $root "OfflineDictation.Core"), (Join-Path $root "OfflineDictation.Android") -Recurse -File -Include *.cs, *.xml, *.csproj, *.targets, *.txt, *.onnx -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -notmatch "\\(bin|obj)\\" } | Sort-Object LastWriteTime | Select-Object -Last 1
        if ((Get-Command dotnet -ErrorAction SilentlyContinue) -and $newest -and (-not (Test-Path $Apk) -or $newest.LastWriteTime -gt (Get-Item $Apk).LastWriteTime)) {
            Say "  Building the app (about half a minute)..."
            & dotnet build (Join-Path $root "OfflineDictation.Android/OfflineDictation.Android.csproj") -c Release -o (Join-Path $root "_bench/real") -t:Rebuild 2>&1 | Set-Content (Join-Path $out "build.log")
            if ($LASTEXITCODE -ne 0) { Done "App built" $false "see _bench/install/build.log"; Report 1; exit 1 }
        }
    }
    if (-not (Test-Path $Apk)) { Done "App built" $false "no $Apk and no .NET SDK to build it"; Report 1; exit 1 }
    $look = (& (Join-Path $PSScriptRoot "Check-Release.ps1") -Apk $Apk) -join "; "
    if ($LASTEXITCODE -ne 0) { Done "App is complete" $false $look; Report 1; exit 1 }
    $script:answer = ""
    $install = { $script:answer = (& $Adb install -r $Apk 2>&1 | ForEach-Object { "$_" }) -join " "; $script:answer -match "Success" }
    $installed = & $install
    if (-not $installed) {
        if ($script:answer -match "UPDATE_INCOMPATIBLE|SIGNATURES") {
            # Uninstalling would delete the speech files and settings, so only a person may decide that.
            Done "App installed" $false "another copy of the app, signed differently, is on the phone. Uninstall it by hand, then run this again"; Report 1; exit 1
        }
        if ($script:answer -match "INSUFFICIENT_STORAGE") { Done "App installed" $false "the phone is full: free 3 GB"; Report 1; exit 1 }
        $installed = Guide "Allow installing over USB" (@($profile_.blocked) + "If the phone asks to install, tap Install") $install $openDeveloper
    }
    Done "App installed" $installed $(if ($installed) { "over USB" } else { $script:answer })
    if (-not $installed) { Report 1; exit 1 }

    Say "  Speech files (1.6 GB the first time)..."
    # Each line is shown the moment it comes, and kept for the check below.
    $lines = New-Object System.Collections.ArrayList
    try { & (Join-Path $PSScriptRoot "Copy-SpeechFiles.ps1") -Adb $Adb 2>&1 | ForEach-Object { $null = $lines.Add("$_"); Say "    $_" "DarkGray" } }
    catch { $null = $lines.Add("$_") }
    $copied = $lines -join "`n"
    Done "Speech files on the phone" ($copied -match "Done\.") $(if ($copied -match "Done\.") { "checked by size" } else { ($copied -split "`n")[-1] })

    # ---------- 4. everything the app needs ----------
    function Granted([string]$permission) { (Phone "dumpsys package $app | grep -c '$permission`: granted=true'") -match "^[1-9]" }
    # Some makers refuse these commands until one more switch in Developer options is on.
    $may = { $null = Phone "pm grant $app android.permission.WRITE_SECURE_SETTINGS"; Granted "android.permission.WRITE_SECURE_SETTINGS" }
    Done "Bubble may repair itself" (Guide "One switch in Developer options" @($profile_.blocked) $may $openDeveloper) "permission over USB"
    foreach ($p in "RECORD_AUDIO", "POST_NOTIFICATIONS") {
        $null = Phone "pm grant $app android.permission.$p"
        Done "Permission $p" (Granted "android.permission.$p") "over USB"
    }
    $null = Phone "cmd deviceidle whitelist +$app; appops set $app RUN_ANY_IN_BACKGROUND allow; appops set $app ACCESS_RESTRICTED_SETTINGS allow; am set-standby-bucket $app active"
    foreach ($op in @($profile_.extraOps)) { if ($op) { $null = Phone "appops set $app $op allow" } }
    $battery = { (Phone "cmd deviceidle whitelist") -match [regex]::Escape(",$app,") }
    Done "Battery: no restrictions" (& $battery) "over USB"

    # Android 17 and newer: this mode stops every app like this one. It protects the user, so only the user may switch it off.
    if ((Phone "settings get secure advanced_protection_mode") -eq "1") {
        $free = Guide "Advanced Protection blocks the bubble" @("Settings > Security and privacy > Advanced Protection", "Turn it off only if you accept less protection") { (Phone "settings get secure advanced_protection_mode") -ne "1" } { $null = Phone "am start -a android.settings.SECURITY_SETTINGS" }
        Done "Advanced Protection off" $free "the user decides"
    }

    # The other apps' services in this list are kept exactly as they are.
    $listName = "settings get secure enabled_accessibility_services"
    function Services { @((Phone $listName) -split ":" | Where-Object { $_ -and $_ -ne "null" }) }
    function WriteServices([string[]]$names) { $null = Phone "settings put secure enabled_accessibility_services '$($names -join ":")'; settings put secure accessibility_enabled 1" }
    function Bound { (Phone "dumpsys accessibility 2>/dev/null | sed -n '/Bound services/,/Enabled services/p' | grep -c 'label=Offline Dictation'") -match "^[1-9]" }
    function WaitBound([int]$seconds) { for ($i = 0; $i -lt $seconds; $i++) { if (Bound) { return $true }; Start-Sleep -Seconds 1 }; Bound }
    $others = @(Services | Where-Object { $_ -notlike "$app/*" })
    function StartBubble([int]$wait) {
        if (WaitBound $wait) { return $true }
        # Also cures a service that Android marked as crashed: out, 4 seconds, in.
        if (@(Services | Where-Object { $_ -like "$app/*" }).Count) { WriteServices @(Services | Where-Object { $_ -notlike "$app/*" }); Start-Sleep -Seconds 4 }
        WriteServices (@(Services | Where-Object { $_ -notlike "$app/*" }) + $service)
        WaitBound 15
    }
    $bubble = StartBubble 6
    if (-not $bubble) {
        $bubble = Guide "Turn on the blue bubble" @("Tap Downloaded apps (or Installed apps)", "Tap Offline Dictation", "Turn it on and accept") { Bound } { $null = Phone "am start -a android.settings.ACCESSIBILITY_SETTINGS" }
    }
    Done "Blue bubble switched on" $bubble "accessibility service runs"
    $lost = @($others | Where-Object { (Services) -notcontains $_ })
    if ($lost.Count) { Done "Other accessibility apps untouched" $false ($lost -join " ") }

    # The app leads through the phone's own page and this script taps where its arrow points.
    # Xiaomi removes the bubble when its auto-start is switched off, so it is looked at each time.
    $openFix = { $null = StartBubble 2; $null = Phone "am start -n $app/.MainActivity --ez fixNow true" }
    if ($profile_.autostartOp) {
        $read = { (Phone "appops get $app $($profile_.autostartOp)") -match "\($($profile_.autostartOp)\): allow" }
        # The page says On while Android says no: only Android's half is missing, and that can be set over USB.
        $auto = { if (& $read) { return $true }; if ($script:since -and (Arrow) -match "already on") { $null = Phone "appops set $app $($profile_.autostartOp) allow" }; & $read }
        $script:since = $null
        $was = & $read
        $ok = Guide "Turn on auto-start" @("Follow the green arrow", "Turn on the switch beside Offline Dictation") $auto $openFix -Tap
        # Last way: over USB. The phone may forget this one, so it is not the first choice.
        if (-not $ok) { $null = Phone "appops set $app $($profile_.autostartOp) allow"; $ok = & $read }
        Done "Starts by itself (auto-start)" $ok $(if ($was) { "already on" } else { "switched on, read back from the phone" })
    }

    # ---------- 5. WhatsApp voice notes ----------
    function AppSays {
        $script:since = Phone "date '+%m-%d %H:%M:%S.000'"
        $null = Phone "input keyevent 3; sleep 1; am start -n $app/.MainActivity"
        for ($i = 0; $i -lt 10; $i++) {
            Start-Sleep -Seconds 1
            $line = "$((Phone "logcat -d -s ${tag}:I -T '$script:since' 2>/dev/null | grep 'setup problems'") -split "`n" | Select-Object -Last 1)"
            if ($line) { return $line }
        }
        "the app did not answer"
    }
    $said = AppSays
    if (-not $NoVoiceNotes -and $phone.versions["com.whatsapp"] -and $said -notmatch "on=\[.*VoiceNoteFolder") {
        if ((Phone "ls -d '/sdcard/Android/media/com.whatsapp/WhatsApp/Media/WhatsApp Voice Notes' 2>/dev/null") -eq "") { Done "WhatsApp voice notes" $true "no voice notes on this phone yet; the T icon asks later" }
        else {
            $folder = { (Phone "dumpsys activity permissions 2>/dev/null | grep -A1 'tree/.*Voice%20Notes .user 0. .prefix' | grep -c 'targetPkg=$app'") -match "^[1-9]" }
            $ok = Guide "Allow the voice note folder" @("Follow the green arrow", "Tap USE THIS FOLDER", "Tap ALLOW") $folder { $null = Phone "am start -n $app/.MainActivity --ez askFolder true" } -Tap
            Done "WhatsApp voice notes" $ok "one folder only"
        }
    }

    # ---------- 6. proof ----------
    # Kills the app the way a phone does, then waits for the bubble to come back without any help.
    function SurvivesKill {
        $old = Phone "pidof $app"
        $null = Phone "input keyevent 3; pm revoke $app android.permission.RECORD_AUDIO; pm grant $app android.permission.RECORD_AUDIO"
        $clock = [Diagnostics.Stopwatch]::StartNew()
        while ($clock.Elapsed.TotalSeconds -lt 40) {
            Start-Sleep -Seconds 1
            $new = Phone "pidof $app"
            if ($new -and $new -ne $old -and (Bound)) { return [int]$clock.Elapsed.TotalSeconds }
        }
        -1
    }
    $back = SurvivesKill
    if ($back -lt 0 -and $startPage) {
        $null = Guide "Let the app start by itself" @($profile_.startSay) { $script:back = SurvivesKill; $script:back -ge 0 } { $null = Phone "am start $startPage" }
        $back = [Math]::Max($back, [int]$script:back)
    }
    if ($back -lt 0) { $null = StartBubble 0 }
    Done "Bubble comes back after a kill" ($back -ge 0) $(if ($back -ge 0) { "in $back s" } else { "not within 40 s; the app looks again every 15 minutes" })

    $said = AppSays
    Done "The app says it is ready" ($said -match "problems=\[\]") $(if ($said -match "problems=\[(.*?)\]") { if ($Matches[1]) { "still: " + $Matches[1] } else { "no problems left" } } else { $said })
    Picture "last-screen"
}
finally {
    if ($stay -ne "7") { $null = Phone "settings put global stay_on_while_plugged_in $(($stay -replace 'null', '0'))" }
}

$left = @($steps | Where-Object { -not $_.ok })
Report $(if ($left.Count) { 1 } else { 0 })
if ($left.Count) {
    Say ""; Say "Not finished: $($left.Count) left. Run this again after fixing them." "Yellow"
    $left | ForEach-Object { Say "  - $($_.step): $($_.how)" "Yellow" }
    exit 1
}
# Remember these versions, so that the next run tells what changed.
$all = [ordered]@{}; $known.PSObject.Properties | ForEach-Object { $all[$_.Name] = $_.Value }
$all[$phone.device] = [ordered]@{ name = $phone.name; profile = $phone.profile; variant = $phone.variant; android = $phone.android; build = $phone.build; versions = $phone.versions; startPage = $startPage; lastGood = (Get-Date -Format yyyy-MM-dd) }
$all | ConvertTo-Json -Depth 6 | Set-Content $knownFile -Encoding UTF8
Say ""; Say "READY. Tap a text field on the phone, then the blue bubble." "Green"
exit 0
