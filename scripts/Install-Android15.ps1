[CmdletBinding()]
param(
    [switch]$PlayStoreImage,
    [string]$AvdName = "Droid15",
    [string]$Device = "pixel_6"
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

function Find-SdkTool([string]$SdkRoot, [string]$ToolName) {
    $base = Join-Path $SdkRoot "cmdline-tools"
    $candidates = @()
    $latestTool = Join-Path $base "latest\bin\$ToolName"
    if (Test-Path $latestTool) {
        $candidates += $latestTool
    }
    if (Test-Path $base) {
        $versioned = @(Get-ChildItem -Path $base -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -ne "latest" } |
            Sort-Object -Property Name -Descending |
            ForEach-Object { Join-Path $_.FullName "bin\$ToolName" })
        $candidates += $versioned
    }
    foreach ($candidate in $candidates) {
        if (Test-Path $candidate) { return $candidate }
    }
    return $null
}

$sdk = $env:ANDROID_SDK_ROOT
if ([string]::IsNullOrWhiteSpace($sdk)) { $sdk = $env:ANDROID_HOME }
if ([string]::IsNullOrWhiteSpace($sdk)) { $sdk = Join-Path $env:LOCALAPPDATA "Android\Sdk" }
$sdk = [IO.Path]::GetFullPath($sdk)
$sdkManager = Find-SdkTool $sdk "sdkmanager.bat"
$avdManager = Find-SdkTool $sdk "avdmanager.bat"

if (!$sdkManager -or !$avdManager) {
    throw @"
Android SDK command-line tools were not found in:
  $sdk\cmdline-tools
Install Google's official Android command-line tools, extract them into cmdline-tools\latest, and run this installer again.
"@
}

$image = if ($PlayStoreImage) {
    "system-images;android-35;google_apis_playstore;x86_64"
} else {
    "system-images;android-35;google_apis;x86_64"
}

Write-Host "Droid 15 · Android 15 runtime setup" -ForegroundColor Cyan
Write-Host "SDK root: $sdk"
Write-Host "System image: $image"
Write-Host ""
Write-Host "First, review and accept the official Android SDK licenses." -ForegroundColor Yellow
& $sdkManager "--sdk_root=$sdk" "--licenses"
if ($LASTEXITCODE -ne 0) {
    throw "Android SDK license acceptance did not complete successfully. Accept the required licenses and run the installer again."
}

Write-Host "Installing Android 15 platform, emulator, platform-tools and system image..." -ForegroundColor Cyan
& $sdkManager "--sdk_root=$sdk" "platform-tools" "emulator" "platforms;android-35" $image
if ($LASTEXITCODE -ne 0) {
    throw "sdkmanager failed with exit code $LASTEXITCODE. Check network access, SDK licenses and available disk space."
}

$env:ANDROID_SDK_ROOT = $sdk
$env:ANDROID_HOME = $sdk
$env:Path = "$(Join-Path $sdk 'platform-tools');$(Join-Path $sdk 'emulator');$env:Path"

$existing = & $avdManager list avd
if ($LASTEXITCODE -ne 0) { throw "Could not query existing Android Virtual Devices." }
if (($existing -join "`n") -match "(?m)^Name:\s+$([regex]::Escape($AvdName))\s*$") {
    Write-Host "AVD '$AvdName' already exists; preserving its current data." -ForegroundColor Yellow
} else {
    Write-Host "Creating AVD '$AvdName'..." -ForegroundColor Cyan
    "no" | & $avdManager create avd --name $AvdName --package $image --device $Device
    if ($LASTEXITCODE -ne 0) { throw "Could not create AVD '$AvdName'. Check the available device definitions with avdmanager list device." }
}

Write-Host ""
Write-Host "Droid 15 Android 15 runtime setup complete." -ForegroundColor Green
Write-Host "AVD: $AvdName"
Write-Host "Start Droid15.exe and select this virtual device."
