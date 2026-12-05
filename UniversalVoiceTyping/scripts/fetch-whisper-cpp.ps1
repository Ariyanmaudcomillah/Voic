param(
    [string]$Tag = "v1.6.2",
    [string]$Destination = "$PSScriptRoot\..\third_party\whisper.cpp"
)

$ErrorActionPreference = "Stop"

if (Test-Path "$Destination\CMakeLists.txt") {
    Write-Host "whisper.cpp already present at $Destination"
    exit 0
}

New-Item -ItemType Directory -Force -Path (Split-Path $Destination -Parent) | Out-Null
Write-Host "Cloning whisper.cpp ($Tag)..."
git clone --depth 1 --branch $Tag https://github.com/ggml-org/whisper.cpp.git $Destination
if ($LASTEXITCODE -ne 0) {
    throw "Failed to clone whisper.cpp tag $Tag"
}
Write-Host "whisper.cpp ($Tag) ready at $Destination"
