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

function Get-CMakeGeneratorArgs {
    $hasCl = $null -ne (Get-Command cl.exe -ErrorAction SilentlyContinue)
    $hasNinja = $null -ne (Get-Command ninja.exe -ErrorAction SilentlyContinue)
    if ($hasCl -and $hasNinja) {
        return @("-G", "Ninja", "-DCMAKE_BUILD_TYPE=$Configuration", "-DCMAKE_C_COMPILER=cl", "-DCMAKE_CXX_COMPILER=cl")
    }

    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    if (Test-Path $vswhere) {
        $vsVer = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationVersion 2>$null
        if ($vsVer) {
            $major = ($vsVer -split '\.')[0]
            switch ($major) {
                "18" { return @("-G", "Visual Studio 18 2026", "-A", $CMakeArch) }
                "17" { return @("-G", "Visual Studio 17 2022", "-A", $CMakeArch) }
                "16" { return @("-G", "Visual Studio 16 2019", "-A", $CMakeArch) }
            }
        }
    }

    return @("-A", $CMakeArch)
}

$GeneratorArgs = Get-CMakeGeneratorArgs
Write-Host "Using CMake generator args: $($GeneratorArgs -join ' ')"

foreach ($Simd in @("sse2", "avx2")) {
    $BuildDir = Join-Path $RepoRoot "build\engine-$Arch-$Simd"
    $EnableAvx2 = if ($Simd -eq "avx2") { "ON" } else { "OFF" }

    Write-Host "=== Configuring C++ Engine ($Arch / $Simd) ==="
    & cmake -S $EngineSrc -B $BuildDir @GeneratorArgs `
        "-DUVT_ENABLE_AVX2=$EnableAvx2" `
        "-DUVT_FETCH_WHISPER=OFF" `
        "-DWHISPER_CPP_DIR=$RepoRoot\third_party\whisper.cpp"
    if ($LASTEXITCODE -ne 0) { throw "CMake configure failed for $Arch-$Simd" }

    Write-Host "=== Building C++ Engine ($Arch / $Simd) ==="
    & cmake --build $BuildDir --config $Configuration --parallel
    if ($LASTEXITCODE -ne 0) { throw "CMake build failed for $Arch-$Simd" }
}

Write-Host "=== Building C# WPF Application ($Arch / $Configuration) ==="
New-Item -ItemType Directory -Force -Path $OutAppDir | Out-Null
dotnet restore $AppProj -p:Platform=$Arch
if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed" }

dotnet build $AppProj -c $Configuration -p:Platform=$Arch -o $OutAppDir --no-restore
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }

# Copy both native DLLs (SSE2 fallback + AVX2 accelerated) and any dependent native DLLs alongside UniversalVoiceTyping.exe
foreach ($Simd in @("sse2", "avx2")) {
    $DllName = "UniversalVoiceTyping.Engine.$Simd.dll"
    $MultiConfigDir = Join-Path $RepoRoot "build\engine-$Arch-$Simd\$Configuration"
    $SingleConfigDir = Join-Path $RepoRoot "build\engine-$Arch-$Simd"
    $MultiConfigDll = Join-Path $MultiConfigDir $DllName
    $SingleConfigDll = Join-Path $SingleConfigDir $DllName

    if (Test-Path $MultiConfigDll) {
        $SrcDir = $MultiConfigDir
    } elseif (Test-Path $SingleConfigDll) {
        $SrcDir = $SingleConfigDir
    } else {
        throw "Expected native DLL missing: checked $MultiConfigDll and $SingleConfigDll"
    }
    Get-ChildItem -Path $SrcDir -Filter "*.dll" -File | ForEach-Object {
        Copy-Item $_.FullName $OutAppDir -Force
    }
}

if (-not $SkipTests) {
    Write-Host "=== Running C# Unit Tests ($Arch / $Configuration) ==="
    dotnet test $TestProj -c $Configuration -p:Platform=$Arch
    if ($LASTEXITCODE -ne 0) { throw "Unit tests failed" }
}

Write-Host "Build completed successfully. Output: $OutAppDir"
