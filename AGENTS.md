# Offline Dictation: start here (every AI agent)

An Android app that types what you say, in Hebrew and English, and turns WhatsApp voice notes into text. Everything runs on the phone.

1. **Phone work? Keep the phone awake FIRST**, before any other `adb` command. In the background: `powershell -File developer_tools/Keep-PhoneAwake.ps1`. Leave it running, also after your last answer. The user must never have to unlock the phone again.
2. Read [docs/README.md](docs/README.md): the rules, and what is expected of you. Then only the page for your task.
3. How the parts work together: [docs/components.md](docs/components.md).
4. **This repository is public.** Before the first commit in a fresh clone: `git config core.hooksPath .githooks`. Never use `--no-verify` ([why](docs/setup.md#the-repository-is-public)).
5. Installing on a phone: [docs/install.md](docs/install.md).
