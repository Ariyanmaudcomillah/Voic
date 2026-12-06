# Universal Voice Typing

**Speak • Type • Everywhere**  
A native Windows desktop application for **offline multilingual speech-to-text** and **system-wide voice typing** in **Bengali (বাংলা)**, **Arabic (العربية)**, **English**, and **Urdu (اردو)**.

> **Developed by মাওলানা মাহমুদুল হাসান আরমান (Maulana Mahmudul Hasan Arman)**  
> **Copyright:** © 2026 Maulana Mahmudul Hasan Arman. All Rights Reserved.

---

## 1. Overview & Privacy Guarantee

Universal Voice Typing runs quietly in the Windows System Tray with an optional always-on-top Floating Microphone Widget. Place your cursor inside Microsoft Word, Notepad, a web browser, an email editor, or a messaging app, press **`Ctrl + Shift + V`** (or click the mic button), speak in your chosen language, and the recognized text is typed directly into your active window.

- **100% Offline Recognition:** After a one-time speech model download, all audio capture, resampling, and Whisper speech recognition run locally on your CPU. No audio is ever uploaded to any cloud server.
- **Zero Telemetry:** No analytics, tracking, or background cloud requests.

---

## 2. Supported Languages & Shared Model Architecture

| Language | Native Script | Code | Script Direction | Model Architecture |
|---|---|---|---|---|
| Bengali | বাংলা | `bn` | Left-to-Right | Shared Multilingual Whisper.cpp |
| Arabic | العربية | `ar` | Right-to-Left | Shared Multilingual Whisper.cpp |
| English | English | `en` | Left-to-Right | Shared Multilingual Whisper.cpp |
| Urdu | اردو | `ur` | Right-to-Left | Shared Multilingual Whisper.cpp |

**One Download, Four Languages — plus Bangla Pro Q4:** Whisper multilingual models (`ggml-medium-q5_0.bin`, `ggml-large-v3-turbo-q5_0.bin`, `ggml-small.bin`, `ggml-base.bin`, `ggml-tiny.bin`) recognize all four languages from a single shared weight file, while **`ggml-bengali-medium-q4_0.bin` (Bangla Pro Q4)** provides fine-tuned Bengali recognition (`bn`). All downloads are verified with byte sizes and SHA-256 / SHA-1 checksums before marking any language **Offline Ready**.

---

## 3. Architecture

- **Desktop UI & Shell (`src/UniversalVoiceTyping.App`):** C# + **WPF/XAML** targeting **`.NET Framework 4.8`** (`net48`) for broad Windows 7 SP1–Windows 11 support, `System.Windows.Forms.NotifyIcon` for System Tray, `WS_EX_NOACTIVATE` floating microphone widget, Win32 `RegisterHotKey` global shortcuts, Unicode-to-Bijoy (`SutonnyMJ`) converter, and `SendInput` (`KEYEVENTF_UNICODE`) + clipboard-preserving fallback for system-wide Unicode & RTL text insertion.
- **Native Audio & Speech Engine (`src/UniversalVoiceTyping.Engine`):** C++17 DLL (`UniversalVoiceTyping.Engine.avx2.dll` and `UniversalVoiceTyping.Engine.sse2.dll`) wrapping **`whisper.cpp` `v1.7.6`** on CPU, **WASAPI** audio capture with **WinMM** fallback, real-time 16 kHz mono float32 resampling, 20ms frame VAD gating, and runtime `CPUID` + `XGETBV` dispatch.
- **Automated Tests (`src/UniversalVoiceTyping.Tests`):** MSTest suite verifying manifest rules, SHA-256 corruption detection, Bengali/Arabic/Urdu Unicode normalization, hotkey validation, and settings recovery.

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

## 6. Uploading to GitHub & Running GitHub Actions

1. Initialize Git inside `UniversalVoiceTyping/` and push to your GitHub repository:
   ```bash
   git init
   git add .
   git commit -m "Initial release of Universal Voice Typing"
   git branch -M main
   git remote add origin https://github.com/<your-username>/UniversalVoiceTyping.git
   git push -u origin main
   ```
2. **Automatic Builds & Tests:** Pushing to `main` automatically triggers `.github/workflows/build-windows.yml` and `.github/workflows/test.yml`.
3. **Download Build Artifacts:** Open the **Actions** tab on GitHub, click the latest workflow run, and download `UniversalVoiceTyping-x64` or `UniversalVoiceTyping-x86` under **Artifacts**.
4. **Create a Tagged Release:**
   ```bash
   git tag v1.0.0
   git push origin v1.0.0
   ```
   `.github/workflows/release.yml` will build both `x64` and `x86` installers and portable ZIPs, generate `SHA256SUMS.txt`, and publish them to **GitHub Releases**.

---

## 7. User Installation & Usage

1. Download `UniversalVoiceTyping-1.0.0-win-x64-Setup.exe` (or the portable `.zip`) from Releases.
2. Run the installer (works per-user without requiring Administrator rights).
3. Launch **Universal Voice Typing**, read the Bengali welcome screen, and click **Continue**.
4. Open **Language Manager**, download **Bangla Pro Q4** (for highest offline Bengali accuracy) or **Medium Q5** / **Large v3 Turbo Q5** (for all 4 languages).
5. Focus any text box (Word, Notepad, Chrome, etc.) and press **`Ctrl + Shift + V`** (or tap the floating mic) to speak and type live offline.

For a simple Bengali guide, see [`docs/USER-GUIDE-BN.md`](docs/USER-GUIDE-BN.md).

---

## 8. Known Limitations & Licenses

- Elevated Administrator target windows block standard `SendInput` due to Windows UIPI (the app warns you when this occurs).
- Protected password fields and UAC Secure Desktop prompts block automated text insertion by OS design.
- **Model & Third-Party Licenses:** See [`docs/MODEL-LICENSES.md`](docs/MODEL-LICENSES.md) and [`docs/THIRD-PARTY-NOTICES.md`](docs/THIRD-PARTY-NOTICES.md).
- **Honest Test Report:** See [`docs/TEST-REPORT.md`](docs/TEST-REPORT.md).
