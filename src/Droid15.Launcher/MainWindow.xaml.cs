using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Droid15.Launcher;

public partial class MainWindow : Window
{
    private readonly string _sdk = Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT")
        ?? Environment.GetEnvironmentVariable("ANDROID_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk");
    private readonly string _settingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Droid15", "settings.json");
    private Process? _emulator;
    private bool _bootCheckRunning;
    private List<string> _allApps = new();

    private sealed record LauncherSettings(string? Avd, int Resolution, int Ram, int Renderer, int Dpi, int Cpu = 1);

    public MainWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            LoadSettings();
            await RefreshRuntimeAsync();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F11)
            {
                WindowStyle = WindowStyle == System.Windows.WindowStyle.None ? System.Windows.WindowStyle.SingleBorderWindow : System.Windows.WindowStyle.None;
                WindowState = WindowState == System.Windows.WindowState.Maximized ? System.Windows.WindowState.Normal : System.Windows.WindowState.Maximized;
                e.Handled = true;
            }
        };
        Closing += (_, _) => SaveSettings();
    }

    private string EmulatorExe => Path.Combine(_sdk, "emulator", "emulator.exe");
    private string AdbExe => Path.Combine(_sdk, "platform-tools", "adb.exe");

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(_settingsPath)) return;
            var saved = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(_settingsPath));
            if (saved is null) return;
            ResolutionBox.SelectedIndex = Math.Clamp(saved.Resolution, 0, 4);
            RamBox.SelectedIndex = Math.Clamp(saved.Ram, 0, 3);
            GpuBox.SelectedIndex = Math.Clamp(saved.Renderer, 0, 1);
            DpiBox.SelectedIndex = Math.Clamp(saved.Dpi, 0, 3);
            CpuBox.SelectedIndex = Math.Clamp(saved.Cpu - 1, 0, 3);
        }
        catch { /* Corrupt preferences must not prevent the launcher from opening. */ }
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
            var settings = new LauncherSettings(AvdSelector.SelectedItem as string,
                ResolutionBox.SelectedIndex, RamBox.SelectedIndex, GpuBox.SelectedIndex, DpiBox.SelectedIndex, CpuBox.SelectedIndex + 1);
            File.WriteAllText(_settingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { LaunchStatus.Text = $"Could not save preferences: {ex.Message}"; }
    }

    private async Task RefreshRuntimeAsync()
    {
        if (!File.Exists(EmulatorExe))
        {
            RuntimeStatus.Text = "Android Emulator не найден";\n            TopStatus.Text = "● SDK не найден";
            LaunchStatus.Text = "Install SDK tools and Android 15 with the setup script.";
            return;
        }

        RuntimeStatus.Text = File.Exists(AdbExe) ? "Android SDK и ADB обнаружены" : "Эмулятор найден · ADB отсутствует";\n        TopStatus.Text = "● Android готов к запуску";
        try
        {
            var output = await RunCaptureAsync(EmulatorExe, "-list-avds");
            var avds = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            AvdSelector.ItemsSource = avds;
            var saved = ReadSavedAvd();
            if (saved is not null && avds.Contains(saved)) AvdSelector.SelectedItem = saved;
            else if (avds.Length > 0) AvdSelector.SelectedIndex = 0;
            LaunchStatus.Text = avds.Length == 0 ? "No AVD found. Run the Android 15 setup script." : $"{avds.Length} virtual device(s) found";
        }
        catch (Exception ex) { LaunchStatus.Text = $"Could not read AVD list: {ex.Message}"; }
    }

    private string? ReadSavedAvd()
    {
        try { return File.Exists(_settingsPath) ? JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(_settingsPath))?.Avd : null; }
        catch { return null; }
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(EmulatorExe)) { MessageBox.Show("Android Emulator was not found. Run the Android 15 setup script first.", "Droid 15"); return; }
        if (AvdSelector.SelectedItem is not string avd) { MessageBox.Show("No virtual device is selected. Create an AVD first.", "Droid 15"); return; }
        if (_emulator is { HasExited: false }) { LaunchStatus.Text = "An emulator session is already running."; return; }

        SaveSettings();
        var (width, height) = ResolutionBox.SelectedIndex switch
        {
            0 => (1280, 720), 1 => (1600, 900), 2 => (1920, 1080), _ => (2560, 1440)
        };
        var ram = new[] { 2048, 4096, 6144, 8192 }[Math.Clamp(RamBox.SelectedIndex, 0, 3)];
        var gpu = GpuBox.SelectedIndex == 1 ? "swiftshader_indirect" : "host";
        var args = $"-avd \"{avd}\" -gpu {gpu} -memory {ram} -no-boot-anim -window-size {width}x{height}";
        try
        {
            _emulator = Process.Start(new ProcessStartInfo(EmulatorExe, args)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(EmulatorExe)!
            });
            LaunchStatus.Text = _emulator is null ? "Could not start emulator." : $"Starting {avd} · {width}×{height} · {ram} MB";
            if (_emulator is not null) _ = WaitForBootAndApplyAsync(width, height);
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Emulator launch failed"); }
    }

    private async Task WaitForBootAndApplyAsync(int width, int height)
    {
        if (_bootCheckRunning) return;
        _bootCheckRunning = true;
        try
        {
            if (!File.Exists(AdbExe)) { LaunchStatus.Text = "Emulator started; ADB tools are not installed."; return; }
            for (var i = 0; i < 90; i++)
            {
                if (_emulator is null || _emulator.HasExited) return;
                try
                {
                    var state = await RunCaptureAsync(AdbExe, "-e shell getprop sys.boot_completed");
                    if (state.Trim() == "1")
                    {
                        var dpi = new[] { 120, 160, 240, 320 }[Math.Clamp(DpiBox.SelectedIndex, 0, 3)];
                        await RunCaptureAsync(AdbExe, $"-e shell wm size {width}x{height}");
                        await RunCaptureAsync(AdbExe, $"-e shell wm density {dpi}");
                        LaunchStatus.Text = $"Android is ready · {width}×{height} · {dpi} DPI";
                        return;
                    }
                }
                catch { /* ADB may not be ready during boot. */ }
                await Task.Delay(2000);
            }
            LaunchStatus.Text = "Emulator is still booting. Check its window before retrying.";
        }
        finally { _bootCheckRunning = false; }
    }

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_emulator is { HasExited: false }) _emulator.Kill(entireProcessTree: true);
            LaunchStatus.Text = "Stop requested.";
        }
        catch (Exception ex) { LaunchStatus.Text = $"Could not stop session: {ex.Message}"; }
    }

    private async Task<string> RunCaptureAsync(string file, string args)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(file, args)
            {
                UseShellExecute = false, RedirectStandardOutput = true,
                RedirectStandardError = true, CreateNoWindow = true
            }
        };
        process.Start();
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var output = await outputTask;
        if (process.ExitCode != 0)
        {
            var error = await errorTask;
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(error) ? $"Process exited with code {process.ExitCode}." : error.Trim());
        }
        return output;
    }

    private void Install_Click(object sender, RoutedEventArgs e)
    {
        var script = Path.Combine(AppContext.BaseDirectory, "scripts", "Install-Android15.ps1");
        if (!File.Exists(script))
        {
            MessageBox.Show("The Android setup script was not found beside Droid 15. Download the complete release package, including the scripts folder.", "Droid 15 setup");
            return;
        }

        var wantsPlayStore = MessageBox.Show(
            "Install the Google Play Store system image? This uses Google's official SDK package and requires accepting its SDK license. Choose No for the Google APIs image.",
            "Android 15 image", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (wantsPlayStore == MessageBoxResult.Cancel) return;

        try
        {
            var startInfo = new ProcessStartInfo("powershell.exe") { UseShellExecute = true };
            startInfo.ArgumentList.Add("-NoExit");
            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-ExecutionPolicy");
            startInfo.ArgumentList.Add("Bypass");
            startInfo.ArgumentList.Add("-File");
            startInfo.ArgumentList.Add(script);
            if (wantsPlayStore == MessageBoxResult.Yes) startInfo.ArgumentList.Add("-PlayStoreImage");
            Process.Start(startInfo);
            LaunchStatus.Text = "Android 15 setup opened in PowerShell. Follow the SDK license prompts.";
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Could not start setup"); }
    }

    private bool AdbAvailable()
    {
        if (File.Exists(AdbExe)) return true;
        MessageBox.Show("Android Debug Bridge was not found. Install platform-tools using the Android runtime installer.", "Droid 15");
        return false;
    }

    private async Task<string> RunAdbAsync(params string[] args)
    {
        var startInfo = new ProcessStartInfo(AdbExe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var arg in args) startInfo.ArgumentList.Add(arg);
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start ADB.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var output = await outputTask;
        var error = await errorTask;
        if (process.ExitCode != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(error) ? $"ADB exited with code {process.ExitCode}." : error.Trim());
        return output;
    }

    private async void InstallApk_Click(object sender, RoutedEventArgs e)
    {
        if (!AdbAvailable()) return;
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose Android APK",
            Filter = "Android package (*.apk)|*.apk",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            LaunchStatus.Text = "Installing APK…";
            await RunAdbAsync("-e", "install", "-r", dialog.FileName);
            LaunchStatus.Text = $"Installed {Path.GetFileName(dialog.FileName)}";
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "APK installation failed"); LaunchStatus.Text = "APK installation failed."; }
    }

    private async void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        if (!AdbAvailable()) return;
        try
        {
            await RunAdbAsync("-e", "shell", "am", "start", "-a", "android.settings.SETTINGS");
            LaunchStatus.Text = "Opened Android Settings.";
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Could not open Android Settings"); }
    }

    private async void Screenshot_Click(object sender, RoutedEventArgs e)
    {
        if (!AdbAvailable()) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save Android screenshot",
            Filter = "PNG image (*.png)|*.png",
            FileName = $"Droid15-{DateTime.Now:yyyyMMdd-HHmmss}.png",
            AddExtension = true
        };
        if (dialog.ShowDialog(this) != true) return;
        var remote = $"/sdcard/droid15-{Guid.NewGuid():N}.png";
        try
        {
            LaunchStatus.Text = "Capturing Android screen…";
            await RunAdbAsync("-e", "shell", "screencap", "-p", remote);
            await RunAdbAsync("-e", "pull", remote, dialog.FileName);
            await RunAdbAsync("-e", "shell", "rm", remote);
            LaunchStatus.Text = $"Screenshot saved: {dialog.FileName}";
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Screenshot failed"); LaunchStatus.Text = "Screenshot failed."; }
    }

    private async void LowAnimations_Click(object sender, RoutedEventArgs e)
    {
        if (!AdbAvailable()) return;
        try
        {
            LaunchStatus.Text = "Applying responsive UI settings…";
            await RunAdbAsync("-e", "shell", "settings", "put", "global", "window_animation_scale", "0");
            await RunAdbAsync("-e", "shell", "settings", "put", "global", "transition_animation_scale", "0");
            await RunAdbAsync("-e", "shell", "settings", "put", "global", "animator_duration_scale", "0");
            LaunchStatus.Text = "System animations disabled. This changes UI animation only, not game FPS.";
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Could not apply responsive settings"); LaunchStatus.Text = "Could not apply responsive settings."; }
    }

    private async void RestoreAnimations_Click(object sender, RoutedEventArgs e)
    {
        if (!AdbAvailable()) return;
        try
        {
            LaunchStatus.Text = "Restoring Android animation settings…";
            await RunAdbAsync("-e", "shell", "settings", "put", "global", "window_animation_scale", "1");
            await RunAdbAsync("-e", "shell", "settings", "put", "global", "transition_animation_scale", "1");
            await RunAdbAsync("-e", "shell", "settings", "put", "global", "animator_duration_scale", "1");
            LaunchStatus.Text = "Default Android animation settings restored.";
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Could not restore animation settings"); LaunchStatus.Text = "Could not restore animation settings."; }
    }

    private async void GooglePlay_Click(object sender, RoutedEventArgs e)
    {
        if (!AdbAvailable()) return;
        try
        {
            await RunAdbAsync("-e", "shell", "monkey", "-p", "com.android.vending", "1");
            LaunchStatus.Text = "Opening Google Play Store…";
        }
        catch (Exception ex)
        {
            MessageBox.Show("Google Play Store could not be opened. Make sure the AVD was created with the official Google Play system image and completed its first boot.\n\n" + ex.Message,
                "Google Play is unavailable", MessageBoxButton.OK, MessageBoxImage.Information);
            LaunchStatus.Text = "Google Play is not available on this Android image.";
        }
    }

    private async void Reboot_Click(object sender, RoutedEventArgs e)
    {
        if (!AdbAvailable()) return;
        var confirm = MessageBox.Show("Restart the running Android virtual device?", "Restart Android", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;
        try
        {
            await RunAdbAsync("-e", "reboot");
            LaunchStatus.Text = "Android is restarting…";
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Could not restart Android"); LaunchStatus.Text = "Restart failed."; }
    }

    private async void Diagnostics_Click(object sender, RoutedEventArgs e)
    {
        var report = new System.Text.StringBuilder();
        report.AppendLine("DROID 15 · SYSTEM DIAGNOSTICS");
        report.AppendLine($"Windows: {Environment.OSVersion.VersionString}");
        report.AppendLine($"SDK path: {_sdk}");
        report.AppendLine($"Emulator binary: {(File.Exists(EmulatorExe) ? "found" : "missing")}");
        report.AppendLine($"ADB binary: {(File.Exists(AdbExe) ? "found" : "missing")}");
        if (File.Exists(EmulatorExe))
        {
            try
            {
                var accel = await RunCaptureAsync(EmulatorExe, "-accel-check");
                report.AppendLine();
                report.AppendLine("VIRTUALIZATION:");
                report.AppendLine(accel.Trim());
            }
            catch (Exception ex) { report.AppendLine($"Virtualization check: {ex.Message}"); }
            try
            {
                var devices = await RunCaptureAsync(EmulatorExe, "-list-avds");
                report.AppendLine();
                report.AppendLine("CONFIGURED VIRTUAL DEVICES:");
                report.AppendLine(string.IsNullOrWhiteSpace(devices) ? "No AVDs found." : devices.Trim());
            }
            catch (Exception ex) { report.AppendLine($"AVD check: {ex.Message}"); }
        }
        if (File.Exists(AdbExe))
        {
            try
            {
                var devices = await RunAdbAsync("devices", "-l");
                report.AppendLine();
                report.AppendLine("CONNECTED ANDROID DEVICES:");
                report.AppendLine(devices.Trim());
            }
            catch (Exception ex) { report.AppendLine($"ADB check: {ex.Message}"); }
        }
        var text = report.ToString();
        LaunchStatus.Text = "System diagnostics completed.";
        MessageBox.Show(text, "Droid 15 · System diagnostics", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ShowPage(StackPanel page)
    {
        foreach (var p in new[] { LibraryPage, PerformancePage, GraphicsPage, DevicePage, ControlsPage, ProfilesPage, AppearancePage })
            p.Visibility = p == page ? Visibility.Visible : Visibility.Collapsed;
    }
    private void Library_Click(object sender, RoutedEventArgs e) => ShowPage(LibraryPage);
    private void Overview_Click(object sender, RoutedEventArgs e) => ShowPage(LibraryPage);
    private void Emulator_Click(object sender, RoutedEventArgs e) => ShowPage(DevicePage);
    private void Performance_Click(object sender, RoutedEventArgs e) => ShowPage(PerformancePage);
    private void Graphics_Click(object sender, RoutedEventArgs e) => ShowPage(GraphicsPage);
    private void Device_Click(object sender, RoutedEventArgs e) => ShowPage(DevicePage);
    private void Controls_Click(object sender, RoutedEventArgs e) => ShowPage(ControlsPage);
    private void Profiles_Click(object sender, RoutedEventArgs e) => ShowPage(ProfilesPage);
    private void Appearance_Click(object sender, RoutedEventArgs e) => ShowPage(AppearancePage);
    private void Exit_Click(object sender, RoutedEventArgs e) => Close();
    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void SaveConfig_Click(object sender, RoutedEventArgs e)
    {
        SaveSettings();
        LaunchStatus.Text = "Настройки сохранены. Они применятся при следующем запуске Android.";
        MessageBox.Show("Настройки сохранены.", "Droid 15", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ApplyProfile_Click(object sender, RoutedEventArgs e)
    {
        var index = PresetBox.SelectedIndex;
        CpuBox.SelectedIndex = index switch { 0 => 2, 1 => 1, _ => 0 };
        RamBox.SelectedIndex = index switch { 0 => 2, 1 => 1, _ => 0 };
        ProfileBox.SelectedIndex = index;
        SaveSettings();
        LaunchStatus.Text = "Профиль ресурсов применён и сохранён.";
    }

    private void AppSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (AppsList is null) return;
        var q = AppSearch.Text.Trim();
        AppsList.ItemsSource = _allApps.Where(a => a.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private async void RefreshApps_Click(object sender, RoutedEventArgs e)
    {
        if (!AdbAvailable()) return;
        try
        {
            var output = await RunAdbAsync("-e", "shell", "pm", "list", "packages", "-3");
            var apps = output.Split(new[] { '\\r', '\\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Replace("package:", "").Trim()).Where(s => s.Length > 0).OrderBy(s => s).ToList();
            _allApps = apps;
            AppsList.ItemsSource = _allApps.Where(a => a.Contains(AppSearch.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            AppsHint.Text = $"Найдено пользовательских приложений: {apps.Count}";
        }
        catch (Exception ex) { AppsHint.Text = "Не удалось получить список приложений: " + ex.Message; }
    }

    private void ApplyTheme(string color)
    {
        if (Resources["Accent"] is System.Windows.Media.SolidColorBrush brush)
            brush.Color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(color);
        foreach (var key in new[] { "Accent" })
            if (Application.Current.Resources[key] is System.Windows.Media.SolidColorBrush appBrush)
                appBrush.Color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(color);
    }
    private void RoseTheme_Click(object sender, RoutedEventArgs e) => ApplyTheme("#E98DB0");
    private void LilacTheme_Click(object sender, RoutedEventArgs e) => ApplyTheme("#B99AF4");
    private void IceTheme_Click(object sender, RoutedEventArgs e) => ApplyTheme("#82C8F2");
    private void MintTheme_Click(object sender, RoutedEventArgs e) => ApplyTheme("#7ED9B8");
    private void PeachTheme_Click(object sender, RoutedEventArgs e) => ApplyTheme("#FFB184");
    private void MonoTheme_Click(object sender, RoutedEventArgs e) => ApplyTheme("#D8D8E2");

}
