[CmdletBinding()]
param(
    [switch]$PlayStoreImage,
    [string]$AvdName = "Droid15",
    [string]$Device = "pixel_6"
)
$ErrorActionPreference = "Stop"
$sdk = $env:ANDROID_SDK_ROOT
if ([string]::IsNullOrWhiteSpace($sdk)) { $sdk = $env:ANDROID_HOME }
if ([string]::IsNullOrWhiteSpace($sdk)) { $sdk = Join-Path $env:LOCALAPPDATA "Android\Sdk" }
$sdkManager = Join-Path $sdk "cmdline-tools\latest\bin\sdkmanager.bat"
$avdManager = Join-Path $sdk "cmdline-tools\latest\bin\avdmanager.bat"
if (!(Test-Path $sdkManager)) {
    throw "Android SDK command-line tools not found at $sdkManager. Install the official Android command-line tools and set ANDROID_SDK_ROOT."
}
$image = if ($PlayStoreImage) { "system-images;android-35;google_apis_playstore;x86_64" } else { "system-images;android-35;google_apis;x86_64" }
Write-Host "Installing Android 15 SDK components into $sdk" -ForegroundColor Cyan
& $sdkManager "--sdk_root=$sdk" "platform-tools" "emulator" "platforms;android-35" $image
if ($LASTEXITCODE -ne 0) { throw "sdkmanager failed with exit code $LASTEXITCODE. Review and accept the Android SDK licenses, then retry." }
if (!(Test-Path $avdManager)) { throw "avdmanager not found: $avdManager" }
$existing = & $avdManager list avd
if ($existing -match [regex]::Escape($AvdName)) {
    Write-Host "AVD '$AvdName' already exists; leaving it unchanged." -ForegroundColor Yellow
} else {
    "no" | & $avdManager create avd --name $AvdName --package $image --device $Device
    if ($LASTEXITCODE -ne 0) { throw "Could not create AVD '$AvdName'." }
}
Write-Host "Droid 15 runtime setup complete. Launch Droid15.exe and select '$AvdName'." -ForegroundColor Green
