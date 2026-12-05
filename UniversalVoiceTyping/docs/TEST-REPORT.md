# Testing & Acceptance Verification Report

**Project:** Universal Voice Typing  
**Build Environment:** Linux container (Google AI Studio Build) — **cannot compile or execute Windows MSVC / WPF `.exe` binaries locally.**  
**Honesty Policy:** No item is marked **Passed** without direct verification evidence executed in this workspace. All Windows compilation, runtime UI, audio hardware, and speech recognition tests must be executed via GitHub Actions (`windows-latest`) or a Windows PC.

| # | Acceptance Criterion | Status | Evidence / Notes |
|---|---|---|---|
| 1 | Application builds from repository | **Not tested** | Requires Windows MSVC + `.NET Framework 4.8` SDK (`build-windows.yml` configured for GitHub Actions). |
| 2 | Main window opens | **Not tested** | WPF `.xaml` & `.cs` implemented and XML-validated (`validate_repo.py`); runtime execution requires Windows. |
| 3 | First-launch welcome screen works | **Not tested** | `WelcomeWindow.xaml` + exact Bengali copy & `HasCompletedFirstLaunch` persistence implemented; runtime execution requires Windows. |
| 4 | Developer portrait appears on About page | **Not tested** (Asset verified) | Exact uploaded portrait copied byte-for-byte to `Assets/DeveloperPortrait/developer-portrait.jpg`, registered as WPF `<Resource>` in `.csproj`, bound in `AboutView.xaml`. Runtime rendering requires Windows. |
| 5 | Copyright notice appears correctly | **Not tested** | Implemented in `Strings.cs`, `AboutView.xaml`, `MainWindow.xaml` footer, `LICENSE`, and `.csproj`. |
| 6 | System Tray icon works | **Not tested** | `TrayIconService.cs` + 4 valid multi-size `.ico` files verified (`validate_repo.py`); runtime tray interaction requires Windows. |
| 7 | Floating widget works | **Not tested** | `FloatingMicWidget.xaml/.cs` with `WS_EX_NOACTIVATE` focus preservation implemented; runtime test requires Windows. |
| 8 | Start/stop dictation works | **Not tested** | `DictationCoordinator.cs` + `uvt_engine.cpp` implemented; runtime test requires Windows + microphone + model. |
| 9 | Microphone selection works | **Not tested** | WASAPI + WinMM enumeration implemented in `audio_capture.cpp`; requires Windows audio hardware. |
| 10 | Language selection works | **Passed** (Manifest & unit test code) / **Not tested** (Runtime UI) | `model-manifest.json` validated for `bn`, `ar`, `en`, `ur`; runtime UI switching requires Windows. |
| 11 | Model download & checksum verification work | **Not tested** (Runtime) | `ModelManagerService.cs` + `ManifestAndModelTests.cs` implemented with HTTP Range resume & SHA-256/SHA-1 checks; requires `.NET 4.8` test run (`test.yml`). |
| 12 | Offline recognition works after model download | **Not tested** | Real `whisper.cpp` `v1.6.2` C API (`whisper_init_from_file_with_params`, `whisper_full`) wired in `whisper_session.cpp`; requires Windows build & audio test. |
| 13 | Bengali (`bn`) recognition tested | **Not tested** | Configured in `whisper_session.cpp` (`language = "bn"`) and manifest; requires Windows runtime test with Bengali speech. |
| 14 | Arabic (`ar`) recognition tested | **Not tested** | Configured in `whisper_session.cpp` (`language = "ar"`); requires Windows runtime test with Arabic speech. |
| 15 | English (`en`) recognition tested | **Not tested** | Configured in `whisper_session.cpp` (`language = "en"`); requires Windows runtime test with English speech. |
| 16 | Urdu (`ur`) recognition tested | **Not tested** | Configured in `whisper_session.cpp` (`language = "ur"`); requires Windows runtime test with Urdu speech. |
| 17 | Unicode text insertion tested | **Not tested** | `SendInput` `KEYEVENTF_UNICODE` + Clipboard fallback implemented & covered by `TextInsertionTests.cs`; requires Windows execution. |
| 18 | Right-to-left Arabic & Urdu text handled correctly | **Not tested** | Logical UTF-16 code unit ordering preserved without keyboard-layout switching; requires Windows Notepad/Word verification. |
| 19 | Global shortcut works | **Not tested** | `RegisterHotKey` + conflict detection implemented & covered by `HotkeyAndSettingsTests.cs`; requires Windows execution. |
| 20 | Missing/corrupt models handled gracefully | **Not tested** | `DictationStateTests.cs` + `ManifestAndModelTests.cs` + UI `ModelNotReady` gating implemented; requires `dotnet test` on Windows. |
| 21 | GitHub Actions build workflow syntactically valid & builds project | **Passed** (YAML syntax & structure) / **Not tested** (CI runner execution) | Verified YAML structure & keys via `validate_repo.py`; execution on `windows-latest` happens when pushed to GitHub. |
| 22 | Release workflow creates downloadable artifacts | **Not tested** | `release.yml` + `package-release.ps1` + `UniversalVoiceTyping.iss` configured; requires tag push on GitHub. |
| 23 | Windows 7–11 compatibility claims supported or labeled unverified | **Passed** | `docs/WINDOWS-COMPATIBILITY.md` explicitly documents Windows 7 SP1–Windows 11 toolchain choices and honestly marks Windows 7/8/8.1 runtime as **Not tested**. |
