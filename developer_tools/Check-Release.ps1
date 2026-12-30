# Looks inside a built app: are the Hebrew speech files in it, and is it free of everything that belongs to test builds? Changes nothing. Exit code 0 means good.
param([Parameter(Mandatory)][string]$Apk)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$wrong = @()
$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path $Apk).ProviderPath)
try {
    foreach ($name in "encoder.int8.onnx", "decoder.int8.onnx", "joiner.int8.onnx", "tokens.txt") {
        $entry = $zip.GetEntry("assets/he/$name")
        if (-not $entry -or $entry.Length -eq 0) { $wrong += "missing speech file: $name"; continue }
        # On the computer that built it, the file must be the same size.
        $source = Join-Path (Split-Path $PSScriptRoot) "OfflineDictation.Android/Assets/he/$name"
        if ((Test-Path $source) -and (Get-Item $source).Length -ne $entry.Length) { $wrong += "wrong size: $name" }
    }
    # The key click is the only sound of the app.
    $sounds = @($zip.Entries | Where-Object { $_.FullName -match "\.(wav|ogg|opus|m4a|mp3|aac|flac)$" })
    foreach ($sound in $sounds) { if ($sound.FullName -ne "res/raw/click.wav" -or $sound.Length -gt 20KB) { $wrong += "sound that does not belong: $($sound.FullName)" } }
    foreach ($name in "AndroidManifest.xml", "classes.dex") {
        $entry = $zip.GetEntry($name)
        if (-not $entry) { $wrong += "missing: $name"; continue }
        $memory = New-Object IO.MemoryStream; $stream = $entry.Open(); $stream.CopyTo($memory); $stream.Dispose()
        # Names are stored with one or two bytes for each letter.
        $text = [Text.Encoding]::GetEncoding(28591).GetString($memory.ToArray()) -replace "\0", ""
        if ($text -match "(?i)testshare") { $wrong += "test-only part in $name" }
    }
}
finally { $zip.Dispose() }
if ($wrong.Count) { $wrong | ForEach-Object { "WRONG: $_" }; exit 1 }
"Release is good: speech files inside, nothing of a test build."
exit 0
