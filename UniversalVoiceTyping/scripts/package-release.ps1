param(
    [ValidateSet("x64", "x86")]
    [string]$Arch = "x64",
    [string]$Version = "1.0.0",
    [switch]$RequireInstaller
)

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path "$PSScriptRoot\.."
$AppOut = Join-Path $RepoRoot "dist\$Arch\Release\App"
$PackageOut = Join-Path $RepoRoot "dist\packages"
New-Item -ItemType Directory -Force -Path $PackageOut | Out-Null

if (-not (Test-Path "$AppOut\UniversalVoiceTyping.exe")) {
    throw "Build output not found at $AppOut. Run scripts/build-all.ps1 first."
}

# 1. Portable ZIP package (no model weights bundled)
$ZipPath = Join-Path $PackageOut "UniversalVoiceTyping-$Version-win-$Arch-portable.zip"
if (Test-Path $ZipPath) { Remove-Item $ZipPath -Force }
Compress-Archive -Path "$AppOut\*" -DestinationPath $ZipPath -CompressionLevel Optimal
Write-Host "Created Portable ZIP: $ZipPath"

# 2. Inno Setup 6 Installer (.exe)
$Iscc = $null
$IsccCmd = Get-Command iscc.exe -ErrorAction SilentlyContinue
if ($IsccCmd) {
    $Iscc = $IsccCmd.Source
} else {
    $IsccCandidates = @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles}\Inno Setup 6\ISCC.exe",
        "C:\ProgramData\chocolatey\bin\ISCC.exe"
    )
    $Iscc = $IsccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}

if ($Iscc) {
    $IssFile = Join-Path $RepoRoot "installer\UniversalVoiceTyping.iss"
    Write-Host "Compiling installer with $Iscc..."
    & $Iscc "/DMyAppVersion=$Version" "/DMyArch=$Arch" "/DMySourceDir=$AppOut" "/O$PackageOut" $IssFile
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed" }
} elseif ($RequireInstaller) {
    throw "Inno Setup 6 (ISCC.exe) was not found, and -RequireInstaller was specified."
} else {
    Write-Warning "Inno Setup 6 (ISCC.exe) not found; skipping .exe installer generation."
}

# 3. Generate SHA256SUMS
$SumFile = Join-Path $PackageOut "SHA256SUMS-$Arch.txt"
Get-ChildItem $PackageOut -File | Where-Object { $_.Name -like "*$Arch*" -and $_.Extension -in @(".zip", ".exe") } | ForEach-Object {
    $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $($_.Name)"
} | Set-Content -Path $SumFile -Encoding UTF8

Write-Host "Packaging completed in $PackageOut"
