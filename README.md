# Android Offline Dictation

Dictate in Hebrew or English and transcribe WhatsApp voice notes or shared recordings. All speech processing runs on the phone. Requires Android 13 or newer on ARM64. Installed and tested on a Xiaomi Redmi Note 14 Pro+ 5G (HyperOS 3) and a Samsung Galaxy S25 Ultra (One UI 9); see [what was tested](docs/install.md#tested).

## Local speech models

| What you use | Model | File size | Included in the APK? |
| --- | --- | ---: | --- |
| Hebrew dictation and quick Hebrew transcripts | Zipformer2 66M streaming Hebrew (`zipformer2-66m-streaming-he`, INT8) | 72.3 MB | Yes |
| English dictation and English transcripts | NVIDIA Nemotron Speech Streaming English 0.6B (INT8, 560 ms) | 661.9 MB | No · `speech-files/en-1/` |
| More accurate Hebrew transcripts, automatic for short notes or via **Improve** for longer notes | ivrit.ai Turbo (Q8, GGUF) | 886.4 MB | No · `speech-files/he-accurate-1/` |
| Automatic Hebrew or English selection for recordings | Whisper Tiny (INT8) | 102.8 MB | No · `speech-files/lang-1/` |

The **version 0.6 APK is 78.1 MB**. The three separate models add **1.65 GB**. All four model sets total **1.72 GB**, counting each once. Sizes use decimal MB and GB and include token files where present. Actual storage use is higher because the app also unpacks the Hebrew model on first use.

## Install or update

**Full setup on Windows.** Connect the phone by USB with debugging enabled and run [Install.cmd](Install.cmd). It installs the app, copies the extra models, and helps set up permissions and bubble recovery. If you just cloned the repository, run [Get-SpeechFiles.ps1](developer_tools/Get-SpeechFiles.ps1) first: it downloads the speech models from their publishers.

**APK only.** Open the signed APK on the phone. If prompted, turn on **Allow from this source** for the app opening the APK, such as Files. You can turn it off after installing. Leave Google Play Protect on. Only install an APK you trust.

On a fresh install, open Offline Dictation and follow setup to enable the microphone and the **Offline Dictation** accessibility service. If Android blocks that service, see [Android's restricted settings guide](https://support.google.com/android/answer/12623953?hl=en). Allow notifications and follow the battery and auto-start prompts. For **T** buttons in WhatsApp, enable the icons and grant access to the voice note folder.

- **Available with the APK alone** — Hebrew dictation and quick Hebrew transcription. Recordings default to Hebrew.
- **Needs the separate files** — English dictation and transcription, automatic language detection, and the more accurate Hebrew pass. The app cannot download these files. Run [Copy-SpeechFiles.ps1](developer_tools/Copy-SpeechFiles.ps1) over USB to add them later.
- **Needs a separate USB grant** — automatic repair of the accessibility service. Without it, you may need to turn the service off and on yourself if the bubble stops. The full installer handles this grant.

**Updating an existing installation?** Install the same-signed APK over the existing app. This normally preserves settings, copied models, and the repair grant. Uninstalling first removes them.

See the [installation guide](docs/install.md), [model benchmarks](docs/models.md), and [project documentation](docs/README.md).

## Legal

- **Licence:** the code is under the [MIT licence](LICENSE): free to use, provided "as is", without any warranty, and the authors are not liable for damage from its use. The engines and speech models belong to others and have their own licences: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
- **Your responsibility:** use the app only for recordings you may use. Laws on recording, transcribing and sharing what other people say differ by country, and some need everyone's consent. You are responsible for obeying them, and the terms of the apps you use it with.
- **Mistakes happen:** speech recognition gets words wrong. Read the text before you send it or rely on it. Do not use it where a mistake could cause harm, such as medical, legal or emergency use.
- **Accessibility access:** the app needs Android's accessibility service to see text fields and insert text. It has no internet permission. Install it only on a phone you own or may manage.
- **Not affiliated** with or approved by WhatsApp, Meta, Google, Xiaomi, Samsung, NVIDIA, OpenAI or ivrit.ai. The names belong to their owners.
