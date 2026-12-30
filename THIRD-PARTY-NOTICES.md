# Third-party notices

The [MIT licence](LICENSE) covers only this project's own code. Everything below belongs to others and keeps its own licence.

## In this repository

| Part | From | Licence |
| --- | --- | --- |
| `libaccurate.so` | [transcribe.cpp](https://github.com/handy-computer/transcribe.cpp), commit `fcdf11c`, © 2026 The transcribe.cpp authors | MIT: [text](licenses/transcribe.cpp-LICENSE.txt), [its own third parties](licenses/transcribe.cpp-THIRD-PARTY-LICENSES.md) |
| `libaccurate.so` | ggml, © 2023-2026 The ggml authors | MIT: [text](licenses/ggml-LICENSE.txt) |
| `libaccurate.so` | LLVM libc++, from the Android NDK | Apache-2.0 with LLVM exceptions: [text](licenses/libcxx-LICENSE.txt) |
| `Assets/he/tokens.txt` | Hebrew live model, see below | CC-BY-4.0 |

## In a built app

| Part | From | Licence |
| --- | --- | --- |
| sherpa-onnx 2.0.4 | [k2-fsa](https://github.com/k2-fsa/sherpa-onnx), © 2019-2023 Xiaomi Corporation | Apache-2.0: [text](licenses/Apache-2.0.txt) |
| ONNX Runtime, inside sherpa-onnx | © Microsoft Corporation | MIT: [text](licenses/onnxruntime-LICENSE.txt) |
| .NET runtime and .NET for Android | © .NET Foundation and Contributors | MIT: [text](licenses/dotnet-LICENSE.txt) |
| Hebrew live model | See below | CC-BY-4.0 |

## Speech models

This repository does not hold the model weights. `developer_tools/Get-SpeechFiles.ps1` gets them from their publishers; whoever downloads them accepts their licences.

| Use | Model and maker | Licence |
| --- | --- | --- |
| Hebrew, live | [zipformer2-66m-streaming-he](https://huggingface.co/thewh1teagle/zipformer2-66m-streaming-he) by Yakov Kolani, trained on [ivrit.ai](https://www.ivrit.ai) audio. Used unchanged (its INT8 files) | [CC-BY-4.0](https://creativecommons.org/licenses/by/4.0/): [text](licenses/CC-BY-4.0.txt) |
| English, live | [Nemotron Speech Streaming English 0.6B](https://huggingface.co/nvidia/nemotron-speech-streaming-en-0.6b) by NVIDIA, converted to ONNX INT8 by k2-fsa | [NVIDIA Open Model License](https://www.nvidia.com/en-us/agreements/enterprise-software/nvidia-open-model-license/) |
| Hebrew, accurate | [whisper-large-v3-turbo](https://huggingface.co/ivrit-ai/whisper-large-v3-turbo) by ivrit.ai, based on OpenAI Whisper, [converted to GGUF Q8](https://huggingface.co/vladkens/ivrit-whisper-large-v3-turbo-gguf) by vladkens | Apache-2.0: [text](licenses/Apache-2.0.txt) |
| Language detection | [Whisper tiny](https://huggingface.co/openai/whisper-tiny) by OpenAI, converted to ONNX INT8 by k2-fsa | Apache-2.0: [text](licenses/Apache-2.0.txt) |

Licensed by NVIDIA Corporation under the NVIDIA Open Model License.

## If you share a built app or the models

Then you distribute other people's work. Pass on this file and the `licenses/` folder with it. With the English model also pass on a copy of the NVIDIA licence and the line above.

## Names

WhatsApp, Android, Xiaomi, Redmi, NVIDIA, Nemotron, OpenAI and Whisper are names or trademarks of their owners. They are used here only to say what the app works with. This project is not made, approved or supported by any of them.
