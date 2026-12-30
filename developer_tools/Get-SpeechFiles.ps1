# Downloads the speech files that git does not hold, each from its own publisher, and checks every one. About 1.6 GB.
# Their licences: THIRD-PARTY-NOTICES.md. Files that are already right are left alone.
# Not "Stop": Windows PowerShell would end the script at the first progress line of curl. Exit codes and checksums decide.
$ErrorActionPreference = "Continue"
$root = Split-Path $PSScriptRoot
$parts = Join-Path $root "_bench/speech-downloads"
$hebrew = "https://huggingface.co/thewh1teagle/zipformer2-66m-streaming-he/resolve/main/sherpa-onnx"
$sherpa = "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models"
$nemotron = "sherpa-onnx-nemotron-speech-streaming-en-0.6b-560ms-int8-2026-04-25"
$whisper = "sherpa-onnx-whisper-tiny"
$he = "OfflineDictation.Android/Assets/he"
# Place, SHA-256, address, and for a packed file its name inside.
$files = @(
    @("$he/encoder.int8.onnx", "6c6febcb74a09435315a1d872a6539f6e7fc2c333533f14c74edc0e85c49ffcd", "$hebrew/encoder.int8.onnx"),
    @("$he/decoder.int8.onnx", "feb03e7c8aa761593a9284a6fa1e91259be3702de75f630062256c1a59c5a906", "$hebrew/decoder.int8.onnx"),
    @("$he/joiner.int8.onnx", "1d2c6d8e6dabc5eb52de52e95718e9bdfbffbfe7ead3808fb5ffd74e83bd9cae", "$hebrew/joiner.int8.onnx"),
    @("speech-files/en-1/encoder.int8.onnx", "7d932213491ad355c6e5576705dc3494731a52af87d7a1b954559340147909d8", "$sherpa/$nemotron.tar.bz2", "encoder.int8.onnx"),
    @("speech-files/en-1/decoder.int8.onnx", "0be9702c2f427a2b6bb241d298e0d3836a558de1f5b9fd3018f1cce6e2b3fa98", "$sherpa/$nemotron.tar.bz2", "decoder.int8.onnx"),
    @("speech-files/en-1/joiner.int8.onnx", "a35eac38a22ebceb04d230ed7afe0d68f446ba6914a036b97f14fece95967e23", "$sherpa/$nemotron.tar.bz2", "joiner.int8.onnx"),
    @("speech-files/en-1/tokens.txt", "dc0b4584ab2e4ddbf888425c076c61b736e7356a015250db7d307e6f1a8188ff", "$sherpa/$nemotron.tar.bz2", "tokens.txt"),
    @("speech-files/lang-1/encoder.int8.onnx", "d24fb083ae3b1041fc24e97971d60e280c9342201fbb67b0ab428a8b4a51a434", "$sherpa/$whisper.tar.bz2", "tiny-encoder.int8.onnx"),
    @("speech-files/lang-1/decoder.int8.onnx", "d2fece8dd42771f1df975c6c0445770d0c292bf7547c2cae04a6c0cc57540925", "$sherpa/$whisper.tar.bz2", "tiny-decoder.int8.onnx"),
    @("speech-files/he-accurate-1/model.gguf", "da1f765ce2cfc495459fb3cc5deb2aaa2fa741eec79bff259b3da0481c4533ac", "https://huggingface.co/vladkens/ivrit-whisper-large-v3-turbo-gguf/resolve/main/ivrit-whisper-large-v3-turbo-Q8_0.gguf")
)
# Not Get-FileHash: Windows PowerShell does not find it when it is started from PowerShell 7.
function Test-Sum([string]$path, [string]$sum) {
    if (-not (Test-Path $path)) { return $false }
    $stream = [IO.File]::OpenRead((Convert-Path $path)); $sha = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($sha.ComputeHash($stream)).Replace("-", "") -eq $sum } finally { $stream.Dispose(); $sha.Dispose() }
}

foreach ($file in $files) {
    $place, $sum, $address, $inside = $file
    $target = Join-Path $root $place
    if (Test-Sum $target $sum) { "Already there: $place"; continue }
    if (Test-Path $target) { throw "$place has other content than expected. Look at it and move it away, then run this again." }
    $null = New-Item -ErrorAction Stop -ItemType Directory -Force $parts, (Split-Path $target)
    $name = "$sum.part"
    if ($inside) { $name = Split-Path $address -Leaf }
    $download = Join-Path $parts $name
    if (-not (Test-Path "$download.done")) {
        "Downloading: $address"
        & curl.exe -fL --retry 5 -C - -sS -o $download $address
        if ($LASTEXITCODE -ne 0) { throw "Download failed: $address" }
        $null = New-Item -ErrorAction Stop -ItemType File -Force "$download.done"
    }
    if ($inside) {
        # Windows' own tar: another one in the PATH may take "C:" for the name of a computer.
        & "$env:SystemRoot\System32\tar.exe" -xf $download -C $parts "$($name -replace '\.tar\.bz2$')/$inside"
        if ($LASTEXITCODE -ne 0) { throw "Could not unpack $inside from $name" }
        $download = Join-Path $parts "$($name -replace '\.tar\.bz2$')/$inside"
    }
    if (-not (Test-Sum $download $sum)) { throw "$place is not the file this app was tested with. Nothing was put in place." }
    Copy-Item -ErrorAction Stop $download $target
    "Ready: $place"
}
"Done. All speech files are in place. _bench/speech-downloads can be deleted."
