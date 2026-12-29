# Speech models

| Use | Model | Size, licence | Errors |
| --- | --- | --- | --- |
| Hebrew, live | zipformer2-66m-streaming-he int8 | 72 MB, CC-BY-4.0 | 22.7% on 100 hard clips |
| English, live | Nemotron speech streaming en 0.6B int8 (560 ms) | 662 MB, NVIDIA Open Model License | 12.1% on 30 clips |
| Hebrew, accurate | ivrit.ai turbo Q8 | 886 MB, Apache-2.0 | 15.0% on 40 clips |
| Language detection | Whisper tiny int8 | 103 MB | Right on 160 clips and both user recordings |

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

Memory: about 1.0 GB for the app with both live languages loaded.

## Why these

- Same 40 Hebrew clips: live 19.8%, Parakeet Hebrew 18.0%, turbo 15.0%. Turbo beats live by 2.0 to 7.8 points (95% range), so it is the default for voice notes.
- Parakeet Hebrew tied with the live model on the 100 clips (22.4%) and uses six times the memory: not used.
- Other live English models: Kroko 14.5% on the same 30 clips (13.4% on 60, 0.2 GB, but wrote "new role" for "new row"), NeMo fast-conformer 42%, Parakeet unified three times slower than real time.
- Graphics chip: crashes or wrong text with this engine: not used.

## Rules

- Threads: 2 for live speech, 4 for language detection and accurate Hebrew. Four on the fast cores was the best setting measured.
- Only one accurate model exists at a time, and it is freed right after use. Closing the box is instant, but the engine can take several seconds to stop.
