# Speech models

| Use | Model | Size, licence | Errors |
| --- | --- | --- | --- |
| Hebrew, live | zipformer2-66m-streaming-he int8 | 72 MB, CC-BY-4.0 | 22.7% on 100 hard clips |
| English, live | Nemotron speech streaming en 0.6B int8 (560 ms) | 662 MB, NVIDIA Open Model License | 12.1% on 30 clips |
| Hebrew, accurate | ivrit.ai turbo Q8 | 886 MB, Apache-2.0 | 15.0% on 40 clips |
| Language detection | Whisper tiny int8 | 103 MB, Apache-2.0 | Right on 160 clips and both user recordings |

Makers and licences: [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md).

Live engine: sherpa-onnx 2.0.4. Accurate engine: transcribe.cpp (MIT, commit fcdf11c) in `libaccurate.so`, wrapped by `Native/accurate.c`.

## Speed on the phone

| What | Time | Recording and conditions |
| --- | --- | --- |
| Live Hebrew | first words at 1.6 s | 0.2 GB of memory |
| Live English | first words at about 2 s | 0.31 s of work per second of speech |
| Quick Hebrew text of a voice note | 2.4 to 5 s | the user's Hebrew test recording |
| Whole English voice note | 11.5 s | the user's English test recording |
| Accurate Hebrew | about 20 s per clip | benchmark; clip length not recorded |
| Accurate Hebrew | 23 to 41 s per clip | 40 clips in one long run; clip length not recorded; battery reached 39 C |
| Accurate Hebrew | 57 s | a 34 s recording, same long run |
| Accurate Hebrew | 49 s | the user's Hebrew test recording; length not recorded |
| Accurate Hebrew | done after 27 s, quick text included | a real WhatsApp note; length not recorded |

On a Galaxy S25 Ultra: quick Hebrew text 2 to 3 s, accurate Hebrew about 18 s per piece of a test recording, and 33 and 56 s for two real WhatsApp notes (lengths not recorded).

A third pass was considered on 2026-12-30 and left out (user decision): the same model gives the same text again, and a text model that never hears the recording can turn a misheard name or time into a sentence that only looks right.

Memory: about 1.0 GB for the app with both live languages loaded.

## Pauses and spoken marks

Measured on the computer on 2026-12-30 with `developer_tools/SpeechCheck`: the app's own models and Core code, before and after `CarefulSpeech`.

| Sound | What is counted | Before | After |
| --- | --- | --- | --- |
| 296 made-up clips | clips with the right marks | 181 | 294 |
| The same | word errors | 2.0% | 0.2% |
| The same, noise 20 dB below the voice | clips with the right marks | 181 | 291 |
| The same, noise 20 dB below the voice | word errors | 3.5% | 1.7% |
| Real English, pauses of 1.7 s | word errors | 14.4% | 13.4% |
| Real English, almost no pause (0.15 s) | word errors | 11.5% | 11.0% |
| Real English, as a voice note | word errors | 11.3% | 9.5% |
| Real English, noise 10 dB below the voice | word errors | 73.2% | 72.4% |
| Real Hebrew | word errors | 26.2% | 26.2% |

- Made-up clips: the Windows voices David and Zira, from `Make-Clips.ps1`. They are cleaner than a live voice.
- Real speech: the public Google FLEURS recordings (`en_us`, `he_il`, CC-BY-4.0), joined with pauses.
- Loud noise defeats the English model itself. No setting here helps.
- Never ending a piece was tried and rejected: 19.8% errors against 14.7%.

To run it again (sound stays in `_bench/`, never in git):

```
powershell -File developer_tools/SpeechCheck/Make-Clips.ps1
dotnet build developer_tools/SpeechCheck -c Release -o _bench/speech-check/bin
_bench/speech-check/bin/SpeechCheck.exe _bench/speech-check/commands en
```

Add `old` for the engine alone, `note` for voice notes, `noise=20` for noise. The first lines of `Program.cs` list the rest.

## Why these

- Same 40 Hebrew clips: live 19.8%, Parakeet Hebrew 18.0%, turbo 15.0%. Turbo beats live by 2.0 to 7.8 points (95% range), so it is the default for voice notes.
- Parakeet Hebrew tied with the live model on the 100 clips (22.4%) and uses six times the memory: not used.
- Other live English models: Kroko 14.5% on the same 30 clips (13.4% on 60, 0.2 GB, but wrote "new role" for "new row"), NeMo fast-conformer 42%, Parakeet unified three times slower than real time.
- Graphics chip: crashes or wrong text with this engine: not used.

## Rules

- Threads: 2 for live speech, 4 for language detection and accurate Hebrew. Four on the fast cores was the best setting measured.
- Only one accurate model exists at a time, and it is freed right after use. Closing the box is instant, but the engine can take several seconds to stop.
