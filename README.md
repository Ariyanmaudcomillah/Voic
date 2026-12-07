# Universal Voice Typing

**Bangla Offline Voice Typing • Speak • Type** — Dedicated Offline Bangla (বাংলা) Voice Typing for Windows (Windows 7 SP1, Windows 8, Windows 8.1, Windows 10, Windows 11).

- **Supported Language:** বাংলা (Bangla / `bn` — Unicode & Bijoy `SutonnyMJ`, Post-Speech Recognition)
- **Developer:** মাওলানা মাহমুদুল হাসান আরমান (Maulana Mahmudul Hasan Arman)
- **License:** MIT (`UniversalVoiceTyping/LICENSE`)

## Download Windows App (.exe)

Anyone can download the latest Windows Setup Installer (`.exe`) and Portable `.zip` permanently without logging in from **GitHub Releases**:

- 👉 **[Download Latest Release (.exe & Portable ZIP)](https://github.com/Ariyanmaudcomillah/Voic/releases/latest)**

Choose:
- `UniversalVoiceTyping-1.0.0-win-x64-Setup.exe` — Recommended for 64-bit Windows PCs
- `UniversalVoiceTyping-1.0.0-win-x86-Setup.exe` — For 32-bit Windows PCs
- `UniversalVoiceTyping-1.0.0-win-x64-portable.zip` / `x86-portable.zip` — Portable no-install packages

## Project Structure

- `.github/workflows/` — Automated Windows `.exe` builds (`build-windows.yml`), unit tests (`test.yml`), and versioned releases (`release.yml`)
- `UniversalVoiceTyping/` — Native C# (.NET Framework 4.8 WPF/XAML) + C++17 (`whisper.cpp v1.7.6` SSE2/AVX2 + WASAPI/WinMM) desktop application source, Inno Setup 6 installer script, and documentation
