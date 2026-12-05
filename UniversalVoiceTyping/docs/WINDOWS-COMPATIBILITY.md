# Windows Operating System Compatibility Report

**Project:** Universal Voice Typing  
**Author:** Maulana Mahmudul Hasan Arman (মাওলানা মাহমুদুল হাসান আরমান)  
**Target Operating Systems:** Windows 7 SP1, Windows 8, Windows 8.1, Windows 10, Windows 11  

---

## 1. Executive Feasibility Summary

Supporting **Windows 7 SP1 through Windows 11** in a single, genuinely offline speech-to-text application imposes strict constraints on both the managed UI framework and the native C++ inference engine. Rather than falsely claiming compatibility with modern `.NET 8` / `WinUI 3` (which dropped Windows 7 and 8.1), Universal Voice Typing uses:

1. **Managed Desktop Layer:** `.NET Framework 4.8` (`net48`) with **WPF (Windows Presentation Foundation)** and `System.Windows.Forms.NotifyIcon`.
2. **Native C++ Inference & Audio Layer:** **MSVC `v143` (VS 2022) / `v142`** compiling against Windows SDK targeting **`_WIN32_WINNT=0x0601` (Windows 7 SP1)** with **static CRT (`/MT`)** and `_DISABLE_CONSTEXPR_MUTEX_CONSTRUCTOR`.
3. **Speech Recognition Engine:** **`whisper.cpp` pinned at `v1.6.2`** for the Windows 7–11 compatible baseline (classic `ggml.c` + `whisper.cpp` without Windows 10-only `ggml` backend dependencies), compiled in **two CPU instruction variants**:
   - `UniversalVoiceTyping.Engine.avx2.dll` (AVX + AVX2 + FMA + F16C for CPUs ~2013+)
   - `UniversalVoiceTyping.Engine.sse2.dll` (Portable SSE2 baseline for legacy Windows 7/8 CPUs without AVX/AVX2)
4. **Audio Capture:** **WASAPI** (`IMMDeviceEnumerator`, `IAudioClient`, `IAudioCaptureClient`, Vista/Win7+) with **WinMM (`waveInOpen`)** automatic fallback if WASAPI initialization fails on legacy Windows 7 audio drivers.
5. **Installer:** **Inno Setup 6.x** (`MinVersion=6.1sp1`, per-user `PrivilegesRequired=lowest` by default).

---

## 2. Compatibility Matrix

| OS Version | Architecture | .NET 4.8 WPF | Native Engine (`v1.6.2`, `/MT`, `0x0601`) | Audio Capture (WASAPI / WinMM) | Verification Status |
|---|---|---|---|---|---|
| **Windows 7 SP1** | x64 / x86 | Supported (requires KB4474419 SHA-2 + .NET 4.8) | Supported (SSE2 fallback prevents `0xC000001D` on Core 2 / Nehalem) | WASAPI Shared + WinMM fallback | **Not tested** (requires real Win7 SP1 VM/hardware; CI uses `windows-latest`) |
| **Windows 8** | x64 / x86 | Supported (.NET 4.8; TLS 1.2 explicitly enabled in `App.xaml.cs`) | Supported | WASAPI Shared + WinMM fallback | **Not tested** (no GitHub-hosted Win8 runner) |
| **Windows 8.1** | x64 / x86 | Supported (.NET 4.8) | Supported | WASAPI Shared + WinMM fallback | **Not tested** (no GitHub-hosted Win8.1 runner) |
| **Windows 10 (1809–22H2)** | x64 / x86 | Supported (.NET 4.8 built-in) | Supported (AVX2 on modern CPUs, SSE2 fallback on older) | WASAPI Shared | **Targeted in GitHub Actions `windows-latest`** |
| **Windows 11 (22H2–24H2)** | x64 | Supported (.NET 4.8 built-in; optional DWM rounded corners guarded by OS check) | Supported (AVX2) | WASAPI Shared | **Targeted in GitHub Actions `windows-2022` / `windows-latest`** |

> **Honesty Rule:** GitHub-hosted `windows-latest` runners execute on Windows Server 2022 (Windows 10/11 kernel generation). Passing CI on `windows-latest` verifies compilation, packaging, and unit tests on Windows Server 2022, **not** runtime execution on physical Windows 7 SP1, Windows 8, or Windows 8.1 machines. Real-device testing on Windows 7 SP1 (with KB4474419 + .NET 4.8) must be performed on a self-hosted runner or local VM before claiming runtime certification for Windows 7.

---

## 3. Build Toolchain & Runtime Dependencies

- **C# / WPF Compiler:** MSBuild 17.x / Visual Studio 2022 (`net48` target framework + `Microsoft.NETFramework.ReferenceAssemblies.net48` NuGet for clean CI builds).
- **C++ Compiler:** MSVC `v143` (VS 2022) with CMake 3.24+ and Windows 10/11 SDK constrained via `_WIN32_WINNT=0x0601`, `WINVER=0x0601`, `NTDDI_VERSION=0x06010000`.
- **CRT Linking:** Static `/MT` linking in `UniversalVoiceTyping.Engine.*.dll` eliminates external `vcruntime140.dll` / `msvcp140.dll` version conflicts on fresh Windows 7/8 systems.
- **TLS 1.2 on Windows 7 / 8:** `.NET Framework 4.8` on Windows 7/8 may default Schannel to TLS 1.0 unless `ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls` is set at startup. `App.xaml.cs` enforces TLS 1.2 so Hugging Face model downloads succeed on Windows 7/8.
- **OS-Guarded APIs:**
  - `DwmSetWindowAttribute` (`DWMWA_WINDOW_CORNER_PREFERENCE = 33`): Called **only** when `OsVersionHelper.IsWindows11OrGreater()` returns `true` (build >= 22000). On Windows 7–10, WPF `Border CornerRadius` handles rounded styling cleanly.
  - `RegisterHotKey` (`MOD_NOREPEAT = 0x4000`): Supported on Windows 7+; if rejected on unexpected environments, automatically retries without `MOD_NOREPEAT`.
  - DPI Awareness: Declared in `app.manifest` with `<dpiAware>true/PM</dpiAware>` (Windows 7/8.1) and `<dpiAwareness>PerMonitorV2, PerMonitor</dpiAwareness>` (Windows 10/11).

---

## 4. Hardware, CPU, RAM & Storage Requirements

| Component | Minimum (Tiny / Base) | Recommended (Small) | High Accuracy (Large-v3-Turbo Q5) |
|---|---|---|---|
| **CPU** | 64-bit or 32-bit x86 with **SSE2** (Intel Core 2 / AMD Athlon 64+) | Dual/Quad-core x64 with **AVX2** (Intel 4th Gen+ / AMD Ryzen+) | 4+ core x64 with **AVX2** |
| **GPU** | **Not required** (100% CPU inference) | **Not required** | **Not required** |
| **Free RAM** | 1 GB (Tiny) / 1.5 GB (Base) | 2.5 GB+ | 4 GB+ |
| **Disk Space** | 150 MB app + 78 MB (Tiny) / 148 MB (Base) | 150 MB app + 488 MB (Small) | 150 MB app + 574 MB (Turbo Q5) |
| **Expected CPU Latency (5s utterance)** | ~0.8–1.8s (AVX2) / ~2–4s (SSE2) | ~2–4.5s (AVX2) / ~6–10s (SSE2) | ~3–7s (AVX2) |

---

## 5. Known Limitations & Unavoidable Constraints

1. **Windows 7 Prerequisites:** Windows 7 SP1 requires Microsoft's SHA-2 code-signing update (**KB4474419**) and **.NET Framework 4.8** (free Microsoft offline installer) before running the app.
2. **Latest `whisper.cpp` (v1.9.x) vs `v1.6.2`:** Newer `whisper.cpp` versions (`v1.7+` / `v1.9.x`) refactored `ggml` into modular backends with C++17 features and Windows 10-oriented assumptions. Pinning `v1.6.2` preserves Windows 7 SP1 compatibility. A modern-only `v1.7+` build profile is documented if future builds drop Win7.
3. **x86 (32-bit) Virtual Address Space Limit:** On 32-bit Windows (`x86`), a process is limited to 2 GB user virtual memory. Therefore, `ggml-large-v3-turbo-q5_0.bin` and `ggml-medium.bin` are **not recommended** on 32-bit builds; use `Tiny`, `Base`, or `Small` on x86.
4. **UIPI (Elevated Target Windows):** If the user places the cursor inside an Administrator-elevated window (e.g., elevated PowerShell or Task Manager) while Universal Voice Typing runs as a standard user (`asInvoker`), Windows security (UIPI) blocks `SendInput` and `Ctrl+V`. The app detects target elevation and notifies the user clearly.
5. **Protected / Secure Fields:** Password fields, UAC Secure Desktop prompts, and certain custom-rendered games block `SendInput` by OS design; Universal Voice Typing never attempts to bypass OS security boundaries.
6. **MSVC 17.10+ `std::mutex` Win7 Bug Mitigation:** `CMakeLists.txt` defines `_DISABLE_CONSTEXPR_MUTEX_CONSTRUCTOR` and links `/MT` so C++ `<mutex>` does not crash on Windows 7.
