# Package ModDeck Rust + GPUI into a single-file Windows x86_64 Inno Setup .exe installer.
param(
    [string]$Version = "",
    [string]$OutDir = ""
)

$ErrorActionPreference = "Stop"

$Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
if ([string]::IsNullOrWhiteSpace($Version)) {
    $line = (Get-Content (Join-Path $Root "Cargo.toml") | Where-Object { $_ -match '^version\s*=' } | Select-Object -First 1)
    $Version = ($line -split '"')[1]
}
if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path $Root "dist"
}
$TargetDir = if ($env:CARGO_TARGET_DIR) { $env:CARGO_TARGET_DIR } else { Join-Path $Root "target" }
$ReleaseDir = Join-Path $TargetDir "release"
$Bin = Join-Path $ReleaseDir "moddeck.exe"

if (-not (Test-Path $Bin)) {
    throw "Release binary not found at $Bin (run cargo build --workspace --release first)"
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$OutDir = (Resolve-Path $OutDir).Path

# Generate a clean .ico from assets/moddeck-mark.png when ImageMagick is available.
$IconPath = Join-Path $OutDir "moddeck.ico"
$PngPath = Join-Path $Root "assets\moddeck-mark.png"
$IconArg = @()
if (Get-Command magick -ErrorAction SilentlyContinue) {
    & magick $PngPath -define icon:auto-resize=256,128,64,48,32,16 $IconPath
    if (Test-Path $IconPath) {
        $IconArg = @("/DIconFile=$IconPath")
    }
}

# Locate Inno Setup compiler (preinstalled on GitHub windows-latest or via Chocolatey).
$Iscc = Get-Command iscc -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source
if (-not $Iscc) {
    $Candidates = @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles}\Inno Setup 6\ISCC.exe"
    )
    $Iscc = $Candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $Iscc) {
    throw "Inno Setup 6 (ISCC.exe) not found. Install via 'choco install innosetup -y'."
}

$IssPath = Join-Path $PSScriptRoot "moddeck.iss"
& $Iscc `
    "/DMyAppVersion=$Version" `
    "/DSourceDir=$ReleaseDir" `
    "/DRepoRoot=$Root" `
    "/DOutDir=$OutDir" `
    @IconArg `
    $IssPath
if ($LASTEXITCODE -ne 0) {
    throw "ISCC failed with exit code $LASTEXITCODE"
}

$SetupName = "ModDeck-$Version-windows-x86_64-setup.exe"
$SetupPath = Join-Path $OutDir $SetupName
if (-not (Test-Path $SetupPath)) {
    throw "Expected installer not found at $SetupPath"
}

$Hash = (Get-FileHash -Algorithm SHA256 -Path $SetupPath).Hash.ToLowerInvariant()
"$Hash  $SetupName" | Set-Content -Encoding Ascii (Join-Path $OutDir "$SetupName.sha256")
if (Test-Path $IconPath) { Remove-Item -Force $IconPath }

Write-Host "Packaged single-file Windows installer: $SetupPath"
Get-Item $SetupPath | Format-Table Name, Length
