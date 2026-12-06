# Local Windows Build Guide

This guide explains how to compile **Universal Voice Typing** (both the native C++ `whisper.cpp` engine and the C# / WPF `.NET Framework 4.8` desktop application) on a Windows development PC.

---

## 1. Developer Prerequisites

1. **Windows 10 or Windows 11 (x64)** for building.
2. **Visual Studio 2022** (Community, Professional, or Enterprise) with workloads:
   - **.NET desktop development** (includes `.NET Framework 4.8` targeting)
   - **Desktop development with C++** (MSVC `v143` toolset, Windows 10/11 SDK, CMake tools)
3. **.NET 8 SDK** (or MSBuild 17+) for `dotnet build` / `dotnet test`.
4. **Git** (for cloning `whisper.cpp` `v1.7.6`).
5. **Inno Setup 6** (optional, only needed to build the `.exe` installer).

> **End users do NOT need Visual Studio, CMake, or Python.** End users only run the compiled `.exe` installer or portable `.zip`.

---

## 2. One-Command Build (PowerShell)

Open PowerShell in the `UniversalVoiceTyping` repository root:

```powershell
# Build x64 Release (fetches whisper.cpp v1.7.6, compiles SSE2 + AVX2 C++ DLLs, builds WPF app, runs unit tests)
.\scripts\build-all.ps1 -Arch x64 -Configuration Release

# Package Portable ZIP + Inno Setup Installer (if Inno Setup 6 is installed)
.\scripts\package-release.ps1 -Arch x64 -Version 1.0.0
```

To build the 32-bit `x86` target (for 32-bit Windows 7 / 8 / 10):

```powershell
.\scripts\build-all.ps1 -Arch x86 -Configuration Release
.\scripts\package-release.ps1 -Arch x86 -Version 1.0.0
```

---

## 3. Running Unit Tests Only

```powershell
dotnet test .\src\UniversalVoiceTyping.Tests\UniversalVoiceTyping.Tests.csproj -c Release -p:Platform=x64
```

---

## 4. Output Layout

After building `x64 Release`, `dist\x64\Release\App\` contains:
- `UniversalVoiceTyping.exe` (WPF `.NET Framework 4.8` desktop app)
- `UniversalVoiceTyping.Engine.avx2.dll` (Fast SIMD engine for AVX2 CPUs)
- `UniversalVoiceTyping.Engine.sse2.dll` (Portable fallback engine for legacy Windows 7/8 CPUs)
- `models\model-manifest.json`
- `Assets\Icons\tray-*.ico`
