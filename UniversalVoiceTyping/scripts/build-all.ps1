param(
    [ValidateSet("x64", "x86")]
    [string]$Arch = "x64",
    [ValidateSet("Release", "Debug")]
    [string]$Configuration = "Release",
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path "$PSScriptRoot\.."
$EngineSrc = Join-Path $RepoRoot "src\UniversalVoiceTyping.Engine"
$AppProj = Join-Path $RepoRoot "src\UniversalVoiceTyping.App\UniversalVoiceTyping.App.csproj"
$TestProj = Join-Path $RepoRoot "src\UniversalVoiceTyping.Tests\UniversalVoiceTyping.Tests.csproj"
$OutAppDir = Join-Path $RepoRoot "dist\$Arch\$Configuration\App"

& "$PSScriptRoot\fetch-whisper-cpp.ps1"

$CMakeArch = if ($Arch -eq "x64") { "x64" } else { "Win32" }

foreach ($Simd in @("sse2", "avx2")) {
    $BuildDir = Join-Path $RepoRoot "build\engine-$Arch-$Simd"
    $EnableAvx2 = if ($Simd -eq "avx2") { "ON" } else { "OFF" }

    Write-Host "=== Configuring C++ Engine ($Arch / $Simd) ==="
    cmake -S $EngineSrc -B $BuildDir -G "Visual Studio 17 2022" -A $CMakeArch `
        -DUVT_ENABLE_AVX2=$EnableAvx2 `
        -DUVT_FETCH_WHISPER=OFF `
        -DWHISPER_CPP_DIR="$RepoRoot\third_party\whisper.cpp"
    if ($LASTEXITCODE -ne 0) { throw "CMake configure failed for $Arch-$Simd" }

    Write-Host "=== Building C++ Engine ($Arch / $Simd) ==="
    cmake --build $BuildDir --config $Configuration --parallel
    if ($LASTEXITCODE -ne 0) { throw "CMake build failed for $Arch-$Simd" }
}

Write-Host "=== Building C# WPF Application ($Arch / $Configuration) ==="
New-Item -ItemType Directory -Force -Path $OutAppDir | Out-Null
dotnet restore $AppProj -p:Platform=$Arch
if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed" }

dotnet build $AppProj -c $Configuration -p:Platform=$Arch -o $OutAppDir --no-restore
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }

# Copy both native DLLs (SSE2 fallback + AVX2 accelerated) alongside UniversalVoiceTyping.exe
foreach ($Simd in @("sse2", "avx2")) {
    $DllPath = Join-Path $RepoRoot "build\engine-$Arch-$Simd\$Configuration\UniversalVoiceTyping.Engine.$Simd.dll"
    if (-not (Test-Path $DllPath)) {
        throw "Expected native DLL missing: $DllPath"
    }
    Copy-Item $DllPath $OutAppDir -Force
}

if (-not $SkipTests) {
    Write-Host "=== Running C# Unit Tests ($Arch / $Configuration) ==="
    dotnet test $TestProj -c $Configuration -p:Platform=$Arch
    if ($LASTEXITCODE -ne 0) { throw "Unit tests failed" }
}

Write-Host "Build completed successfully. Output: $OutAppDir"
