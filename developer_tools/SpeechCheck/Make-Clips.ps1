# Makes the English test clips with the voices of Windows, so no person's recording is needed. Audio is never put in git.
#   powershell -File developer_tools/SpeechCheck/Make-Clips.ps1      result: _bench/speech-check/commands
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Speech
$to = Join-Path (Split-Path (Split-Path $PSScriptRoot)) "_bench/speech-check/commands"
$null = New-Item -ItemType Directory -Force $to
$format = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(16000, [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)
$pairs = @(@("I will be home at seven", "we can eat together"), @("The meeting moved to Monday", "bring your laptop"), @("Can you buy some bread", "I forgot it again"), @("My brother is sick today", "he will stay in bed"))
$commands = [ordered]@{ line = @("new line", "`n"); comma = @("comma", ", "); period = @("period", ". "); question = @("question mark", "? ") }
$expected = [ordered]@{}
foreach ($voice in "David", "Zira") {
    $speaker = New-Object System.Speech.Synthesis.SpeechSynthesizer
    function Speak([string]$name, [string]$words, [string]$text) {
        $file = "$name-$voice.wav"; $expected[$file] = $text
        $speaker.SetOutputToWaveFile((Join-Path $to $file), $format)
        $speaker.SpeakSsml("<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='en-US'><voice name='Microsoft $voice Desktop'>$words</voice></speak>")
    }
    for ($i = 0; $i -lt $pairs.Count; $i++) {
        $a, $b = $pairs[$i]
        foreach ($name in $commands.Keys) {
            $say, $mark = $commands[$name]
            foreach ($ms in 0, 300, 600, 900, 1600, 3000) { $gap = if ($ms) { "<break time='${ms}ms'/>" } else { " " }; Speak "$name-$ms-$i" "$a$gap$say$gap$b" "$a$mark$b" }
            # The command is the last thing before the end of the sound.
            foreach ($ms in 300, 700, 1200) { Speak "end_$name-$ms-$i" "$a<break time='${ms}ms'/>$say" "$a$($mark.TrimEnd(' '))" }
        }
        # No command at all: nothing may appear.
        Speak "none-900-$i" "$a<break time='900ms'/>$b" "$a $b"
    }
    $speaker.Dispose()
}
[IO.File]::WriteAllText((Join-Path $to "expected.json"), ($expected | ConvertTo-Json))
"$($expected.Count) clips in $to"
