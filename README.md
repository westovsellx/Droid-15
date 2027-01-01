# Droid 15

Droid 15 is a Windows launcher and management layer for an Android 15 virtual device.

## First milestone

- Полностью переработанный русскоязычный WPF-интерфейс с тёмной темой и розовым акцентом; русский язык включён по умолчанию.
- Detects Android SDK tools and lists configured Android Virtual Devices (AVDs).
- Starts and stops an AVD using the installed Android Emulator.
- Applies selected emulator RAM, CPU core count and graphics renderer at launch.\n- Includes separate Library, Performance, Graphics, Device, Controls, Profiles and Themes pages.\n- Provides six selectable accent themes and a searchable list of installed third-party Android apps.
- Applies display resolution and DPI through ADB after Android finishes booting.
- Installs APK files into the running Android device through ADB.
- Opens Android Settings and captures PNG screenshots from the selected running emulator.
- Runs diagnostics for SDK/ADB detection, configured AVDs, and emulator acceleration support.
- Provides quick Android actions to disable/restore system UI animation scales and reboot the running virtual device.
- Opens Google Play on AVDs created with the official Google Play system image; shows a clear explanation when Play Store is absent.
- Saves launcher preferences locally.
- Starts the bundled Android 15 setup script, with an optional official Google Play system image.
- Includes an Android 15 SDK bootstrap script.
- GitHub Actions publishes a self-contained Windows x64 launcher.

## Architecture and honest limitations

This milestone is a launcher/control plane, not a new hypervisor or a replacement Android runtime. Android runs in the official Android Emulator runtime. Performance depends on the PC, virtualization support, GPU drivers, system image, and application. No fixed FPS, zero-crash, or 8 kHz input guarantee is made.

Google Play images are distributed under Google's SDK terms. The setup script can request a Play Store image through the SDK manager after the user accepts the SDK licenses; this repository does not redistribute proprietary Google Mobile Services binaries.

## Build

Requirements: Windows and .NET 8 SDK.

```powershell
dotnet restore .\src\Droid15.Launcher\Droid15.Launcher.csproj
dotnet publish .\src\Droid15.Launcher\Droid15.Launcher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

## Android 15 runtime setup

Install Android SDK command-line tools from the official Android developer site, then run:

```powershell
.\scripts\Install-Android15.ps1
```

For a Play Store image:

```powershell
.\scripts\Install-Android15.ps1 -PlayStoreImage
```

The script uses the installed SDK manager and prompts for SDK license acceptance. It does not bypass licensing.

## Roadmap

The launcher is the foundation. Per-game input profiles, high-polling-rate mouse support, custom crosshair overlay, shader filters, audio processing, streaming controls, and advanced automation are not represented as finished features yet. The current build is a usable launcher milestone, not a fully featured gaming emulator product.
