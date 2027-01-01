using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace Droid15.Launcher;

public partial class MainWindow : Window
{
    private readonly string _sdk = Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT")
        ?? Environment.GetEnvironmentVariable("ANDROID_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk");
    private Process? _emulator;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await RefreshRuntimeAsync();
    }

    private string EmulatorExe => Path.Combine(_sdk, "emulator", OperatingSystem.IsWindows() ? "emulator.exe" : "emulator");
    private string AdbExe => Path.Combine(_sdk, "platform-tools", OperatingSystem.IsWindows() ? "adb.exe" : "adb");

    private async Task RefreshRuntimeAsync()
    {
        SdkPathText.Text = _sdk;
        if (!File.Exists(EmulatorExe))
        {
            RuntimeStatus.Text = "Android Emulator not found";
            LaunchStatus.Text = "Install Android 15 runtime using scripts/Install-Android15.ps1";
            return;
        }

        RuntimeStatus.Text = "Android SDK detected";
        try
        {
            var output = await RunCaptureAsync(EmulatorExe, "-list-avds");
            var avds = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            AvdSelector.ItemsSource = avds;
            if (avds.Length > 0) AvdSelector.SelectedIndex = 0;
            LaunchStatus.Text = avds.Length == 0 ? "No AVD found. Run the setup script to create Droid15." : $"{avds.Length} virtual device(s) found";
        }
        catch (Exception ex) { LaunchStatus.Text = $"Could not read AVD list: {ex.Message}"; }
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(EmulatorExe)) { MessageBox.Show("Android Emulator was not found. Run the Android 15 setup script first.", "Droid 15"); return; }
        if (AvdSelector.SelectedItem is not string avd) { MessageBox.Show("No virtual device is selected. Create an AVD first.", "Droid 15"); return; }
        if (_emulator is { HasExited: false }) { LaunchStatus.Text = "An emulator session is already running."; return; }

        var width = ResolutionBox.SelectedIndex switch { 0 => 1280, 1 => 1600, 2 => 1920, _ => 2560 };
        var height = ResolutionBox.SelectedIndex switch { 0 => 720, 1 => 900, 2 => 1080, _ => 1440 };
        var ram = new[] { 2048, 4096, 6144, 8192 }[Math.Clamp(RamBox.SelectedIndex, 0, 3)];
        var gpu = GpuBox.SelectedIndex == 1 ? "swiftshader_indirect" : "host";
        var args = $"-avd \"{avd}\" -gpu {gpu} -memory {ram} -no-boot-anim -window-size {width}x{height}";
        try
        {
            _emulator = Process.Start(new ProcessStartInfo(EmulatorExe, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(EmulatorExe)! });
            LaunchStatus.Text = _emulator is null ? "Could not start emulator." : $"Starting {avd} · {width}×{height} · {ram} MB";
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Emulator launch failed"); }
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
        using var process = new Process { StartInfo = new ProcessStartInfo(file, args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true } };
        process.Start();
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return output;
    }

    private void Overview_Click(object sender, RoutedEventArgs e) => LaunchStatus.Text = "Overview selected.";
    private void Emulator_Click(object sender, RoutedEventArgs e) => LaunchStatus.Text = "Select an AVD and press START ANDROID.";
    private void Performance_Click(object sender, RoutedEventArgs e) => LaunchStatus.Text = "Performance settings are applied when starting an AVD.";
    private void Controls_Click(object sender, RoutedEventArgs e) => LaunchStatus.Text = "Advanced input profiles are planned.";
    private void Appearance_Click(object sender, RoutedEventArgs e) => LaunchStatus.Text = "Dark theme is active.";
}
