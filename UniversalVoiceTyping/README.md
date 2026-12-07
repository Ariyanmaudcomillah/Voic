# Universal Voice Typing

**Bangla Offline Voice Typing • Speak • Type**  
A native Windows desktop application dedicated to **offline Bangla (বাংলা) speech-to-text** and **system-wide voice typing** in **Unicode** and **Bijoy (`SutonnyMJ`)**.

> **Developed by মাওলানা মাহমুদুল হাসান আরমান (Maulana Mahmudul Hasan Arman)**  
> **Copyright:** © 2026 Maulana Mahmudul Hasan Arman. All Rights Reserved.

---

## 1. Overview & Privacy Guarantee

Universal Voice Typing runs quietly in the Windows System Tray with an optional always-on-top Floating Microphone Widget. Place your cursor inside Microsoft Word, Notepad, a web browser, an email editor, or a messaging app, press **`Ctrl + Shift + V`** (or click the mic button), speak your full Bengali sentence clearly, then tap stop (or pause 3 seconds). The complete sentence is transcribed cleanly after speech and pasted into your active window as well as backed up in the in-app **Quick Bangla Pad**.

- **100% Offline Recognition:** After a one-time speech model download, all audio capture, resampling, and Whisper speech recognition run locally on your CPU. No audio is ever uploaded to any cloud server.
- **Zero Telemetry:** No analytics, tracking, or background cloud requests.

---

## 2. Bangla-Only Offline Model Architecture

| Language | Native Script | Code | Output Formats | Default Model |
|---|---|---|---|---|
| Bangla | বাংলা | `bn` | Unicode & Bijoy (`SutonnyMJ`) | **Bangla Pro Q4** (`ggml-bengali-medium-q4_0.bin`) |

Supported Bengali-capable offline models in `models/model-manifest.json`:
- **Bangla Pro Q4 (`ggml-bengali-medium-q4_0.bin`)** — ★ Recommended default fine-tuned Bangla model
- **Medium Q5 (`ggml-medium-q5_0.bin`)** — Standard Bengali multilingual Whisper model
- **Large v3 Turbo Q5 (`ggml-large-v3-turbo-q5_0.bin`)** — High-capacity Bengali model for 6+ GB RAM systems
- **Small (`ggml-small.bin`)** — Lighter Bengali backup model

All downloads are verified with expected byte sizes and SHA-256 / SHA-1 checksums before marking Bangla **Offline Ready**. Tiny and Base models are intentionally excluded because they emit corrupted symbols instead of Bengali script.

---

## 3. Architecture

- **Desktop UI & Shell (`src/UniversalVoiceTyping.App`):** C# + **WPF/XAML** targeting **`.NET Framework 4.8`** (`net48`) for broad Windows 7 SP1–Windows 11 support, `System.Windows.Forms.NotifyIcon` for System Tray, `WS_EX_NOACTIVATE` floating microphone widget, Win32 `RegisterHotKey` global shortcuts, Unicode-to-Bijoy (`SutonnyMJ`) converter, `ClipboardPastePreserve` default text insertion (keeping prior clipboard intact while reliably pasting Bengali conjuncts), and always-on **Quick Bangla Pad** backup.
- **Native Audio & Speech Engine (`src/UniversalVoiceTyping.Engine`):** C++17 DLL (`UniversalVoiceTyping.Engine.avx2.dll` and `UniversalVoiceTyping.Engine.sse2.dll`) wrapping **`whisper.cpp` `v1.7.6`** on CPU, **WASAPI** audio capture with **WinMM** fallback, real-time 16 kHz mono float32 resampling, sensitive microphone RMS/peak detection with automatic quiet-mic gain normalization, post-speech full-utterance decoding (`bn`), and runtime `CPUID` + `XGETBV` dispatch.
- **Automated Tests (`src/UniversalVoiceTyping.Tests`):** MSTest suite verifying Bangla-only manifest rules, SHA-256 verification, Unicode normalization, hotkey validation, post-speech audio tracking, and schema v4 settings recovery.

---

## 4. Windows Compatibility Matrix

See [`docs/WINDOWS-COMPATIBILITY.md`](docs/WINDOWS-COMPATIBILITY.md) for full details.

| OS | Status | Notes |
|---|---|---|
| **Windows 7 SP1** | Supported target (**Not tested in CI**) | Requires KB4474419 + .NET Framework 4.8; SSE2 DLL prevents `0xC000001D` on older CPUs. |
| **Windows 8 / 8.1** | Supported target (**Not tested in CI**) | TLS 1.2 explicitly enabled at startup for model downloads. |
| **Windows 10** | Supported & targeted in CI | Builds and runs natively on `x64` and `x86`. |
| **Windows 11** | Supported & targeted in CI | Uses OS-guarded `DwmSetWindowAttribute` rounded corners when build >= 22000. |

---

## 5. Building Locally on Windows

See [`docs/BUILD.md`](docs/BUILD.md) for prerequisites.

```powershell
.\scripts\build-all.ps1 -Arch x64 -Configuration Release
.\scripts\package-release.ps1 -Arch x64 -Version 1.0.0
```

Run tests:

```powershell
dotnet test .\src\UniversalVoiceTyping.Tests\UniversalVoiceTyping.Tests.csproj -c Release -p:Platform=x64
```

---

## 6. User Installation & Usage

1. Download `UniversalVoiceTyping-1.0.0-win-x64-Setup.exe` (or the portable `.zip`) from GitHub Releases.
2. Run the installer (works per-user without requiring Administrator rights).
3. Launch **Universal Voice Typing**, read the Bengali welcome screen, and click **Continue**.
4. Open **Bangla Models**, download **Bangla Pro Q4** (or **Medium Q5** / **Large v3 Turbo Q5** / **Small**).
5. Choose **Unicode** or **Bijoy (SutonnyMJ)**, focus any text box (Word, Notepad, Chrome, etc.), press **`Ctrl + Shift + V`** (or tap the mic), speak your full Bengali sentence, and tap stop (or pause 3 seconds) to paste the recognized text.

For a simple Bengali guide, see [`docs/USER-GUIDE-BN.md`](docs/USER-GUIDE-BN.md).

---

## 7. Known Limitations & Licenses

- Elevated Administrator target windows block standard automated pasting due to Windows UIPI (the app keeps recognized text in **Quick Bangla Pad** so you can copy it anytime).
- Protected password fields and UAC Secure Desktop prompts block automated text insertion by OS design.
- **Model & Third-Party Licenses:** See [`docs/MODEL-LICENSES.md`](docs/MODEL-LICENSES.md) and [`docs/THIRD-PARTY-NOTICES.md`](docs/THIRD-PARTY-NOTICES.md).
- **Honest Test Report:** See [`docs/TEST-REPORT.md`](docs/TEST-REPORT.md).
