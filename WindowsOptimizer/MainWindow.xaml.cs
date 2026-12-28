using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using WindowsOptimizer.Core;

namespace WindowsOptimizer;

public partial class MainWindow : Window
{
    private readonly QuarantineManager _quarantine;
    private readonly string _appDataDirectory;
    private readonly string _auditPath;
    private List<CleanupCandidate> _cleanupCandidates = new List<CleanupCandidate>();

    public sealed class StartupEntry
    {
        public string Name { get; set; } = "";
        public string Command { get; set; } = "";
        public string Location { get; set; } = "";
        public string RegistryName { get; set; } = "";
        public bool IsDisabled { get; set; }
        public bool CanChange { get; set; }
        public string ActionLabel => IsDisabled ? "Re-enable" : "Disable";
    }

    public MainWindow()
    {
        InitializeComponent();
        _appDataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WindowsOptimizer");
        Directory.CreateDirectory(_appDataDirectory);
        _auditPath = Path.Combine(_appDataDirectory, "audit.log");
        _quarantine = new QuarantineManager(_appDataDirectory);
        RefreshOverview();
        RefreshStartupApps();
        RefreshPowerPlan();
    }

    private void RefreshOverview()
    {
        var drives = DriveInfo.GetDrives()
            .Where(d => d.IsReady)
            .Select(d => new DriveSnapshot
            {
                Name = d.Name,
                Label = d.VolumeLabel,
                Format = d.DriveFormat,
                TotalBytes = d.TotalSize,
                FreeBytes = d.AvailableFreeSpace
            })
            .ToList();

        var storage = drives.FirstOrDefault(d => d.Name.StartsWith(Environment.SystemDirectory[..3], StringComparison.OrdinalIgnoreCase));
        if (storage != null)
            StorageText.Text = FormatBytes(storage.FreeBytes) + " free";

        MemoryText.Text = FormatBytes(GetTotalPhysicalMemory());
        ProcessorText.Text = Environment.ProcessorCount + " logical CPUs";
        SystemText.Text =
            "Device: " + Environment.MachineName + "\n" +
            "OS: " + RuntimeInformation.OSDescription + "\n" +
            "Processor: " + (Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "Unknown") + "\n" +
            "Drives:\n" +
            string.Join("\n", drives.Select(d =>
                "  " + d.Name + "  " + FormatBytes(d.FreeBytes) + " free of " + FormatBytes(d.TotalBytes)));
    }

    private void ShowPanel(UIElement panel)
    {
        OverviewPanel.Visibility = panel == OverviewPanel ? Visibility.Visible : Visibility.Collapsed;
        CleanupPanel.Visibility = panel == CleanupPanel ? Visibility.Visible : Visibility.Collapsed;
        StartupPanel.Visibility = panel == StartupPanel ? Visibility.Visible : Visibility.Collapsed;
        SystemToolsPanel.Visibility = panel == SystemToolsPanel ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Overview_Click(object sender, RoutedEventArgs e)
    {
        PageTitle.Text = "System overview";
        ShowPanel(OverviewPanel);
    }

    private void Cleanup_Click(object sender, RoutedEventArgs e)
    {
        PageTitle.Text = "Cleanup";
        ShowPanel(CleanupPanel);
    }

    private void Startup_Click(object sender, RoutedEventArgs e)
    {
        PageTitle.Text = "Startup applications";
        ShowPanel(StartupPanel);
    }

    private void SystemTools_Click(object sender, RoutedEventArgs e)
    {
        PageTitle.Text = "System tools";
        ShowPanel(SystemToolsPanel);
    }

    private void ScanCleanup_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var tempDirectory = Path.GetTempPath();
            var cutoff = DateTime.UtcNow.AddDays(-7);
            var candidates = new List<CleanupCandidate>();

            foreach (var file in EnumerateFilesSafely(tempDirectory))
            {
                try
                {
                    var info = new FileInfo(file);
                    if (info.LastWriteTimeUtc < cutoff)
                        candidates.Add(new CleanupCandidate
                        {
                            SourcePath = file,
                            LengthBytes = info.Length,
                            LastWriteTimeUtc = info.LastWriteTimeUtc
                        });
                    if (candidates.Count >= 5000)
                        break;
                }
                catch
                {
                }
            }

            _cleanupCandidates = candidates;
            CleanupGrid.ItemsSource = _cleanupCandidates;
            var total = candidates.Sum(c => c.LengthBytes);
            CleanupText.Text = candidates.Count == 0
                ? "No old temporary files found."
                : candidates.Count + " files totaling " + FormatBytes(total) + " can be moved.";
            CleanButton.IsEnabled = candidates.Count > 0;
            Audit("cleanup.scan", candidates.Count + " candidates");
        }
        catch (Exception ex)
        {
            CleanupText.Text = "Scan failed: " + ex.Message;
        }
    }

    private void Clean_Click(object sender, RoutedEventArgs e)
    {
        var selected = _cleanupCandidates.Where(candidate => candidate.IsSelected).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show("Check the specific files you want to move to quarantine.",
                "No files selected", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show(
            "Move the " + selected.Count + " checked files to quarantine? You can restore them later.",
            "Confirm cleanup",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes)
            return;

        var cleanup = _quarantine.Quarantine(selected);
        CleanupText.Text =
            cleanup.MovedFiles + " files moved (" + FormatBytes(cleanup.MovedBytes) + "). " +
            (cleanup.Errors.Count > 0 ? cleanup.Errors.Count + " files could not be moved." : "You can undo this action.");
        CleanButton.IsEnabled = false;
        _cleanupCandidates.Clear();
        CleanupGrid.ItemsSource = null;
        Audit("cleanup.apply", cleanup.MovedFiles + " moved, " + cleanup.Errors.Count + " errors");
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        var restored = _quarantine.Undo();
        CleanupText.Text = restored + " files restored.";
        Audit("cleanup.undo", restored + " restored");
    }

    private void RefreshStartupApps()
    {
        var entries = new List<StartupEntry>();
        ReadStartupKey(Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false),
            "HKCU\\Run", false, entries);
        ReadStartupKey(Registry.CurrentUser.OpenSubKey(@"Software\WindowsOptimizer\DisabledStartup", false),
            "Disabled", true, entries);
        ReadStartupKey(Registry.LocalMachine.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false),
            "HKLM\\Run", false, entries);
        StartupGrid.ItemsSource = entries;
    }

    private static void ReadStartupKey(RegistryKey? key, string location, bool isDisabled, List<StartupEntry> entries)
    {
        if (key == null)
            return;
        foreach (var name in key.GetValueNames())
        {
            entries.Add(new StartupEntry
            {
                Name = name,
                Command = Convert.ToString(key.GetValue(name)) ?? "",
                Location = location,
                RegistryName = name,
                IsDisabled = isDisabled,
                CanChange = location != "HKLM\\Run"
            });
        }
    }

    private void RefreshStartup_Click(object sender, RoutedEventArgs e)
    {
        RefreshStartupApps();
    }

    private void DisableStartup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not StartupEntry entry)
            return;
        if (!entry.CanChange)
        {
            MessageBox.Show(
                "Machine-wide startup entries require administrator access and are not changed in this MVP.",
                "Protected startup entry",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var confirmed = MessageBox.Show(
            "Disable startup entry '" + entry.Name + "'?",
            "Confirm startup change",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirmed != MessageBoxResult.Yes)
            return;

        try
        {
            var sourcePath = entry.IsDisabled
                ? @"Software\WindowsOptimizer\DisabledStartup"
                : @"Software\Microsoft\Windows\CurrentVersion\Run";
            var targetPath = entry.IsDisabled
                ? @"Software\Microsoft\Windows\CurrentVersion\Run"
                : @"Software\WindowsOptimizer\DisabledStartup";
            using var source = Registry.CurrentUser.OpenSubKey(sourcePath, true);
            var value = source?.GetValue(entry.RegistryName);
            if (source == null || value == null)
                throw new InvalidOperationException("The startup entry changed before the operation could complete.");

            using var target = Registry.CurrentUser.CreateSubKey(targetPath, true);
            if (target == null)
                throw new InvalidOperationException("Could not open the destination registry key.");
            if (target.GetValue(entry.RegistryName) != null)
                throw new InvalidOperationException("An entry with this name already exists in the destination.");

            var kind = source.GetValueKind(entry.RegistryName);
            target.SetValue(entry.RegistryName, value, kind);
            try
            {
                source.DeleteValue(entry.RegistryName, false);
            }
            catch
            {
                target.DeleteValue(entry.RegistryName, false);
                throw;
            }
            Audit(entry.IsDisabled ? "startup.enable" : "startup.disable", entry.Name);
            RefreshStartupApps();
        }
        catch (Exception ex)
        {
            MessageBox.Show("Could not change the startup entry: " + ex.Message,
                "Startup change failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RefreshPowerPlan()
    {
        try
        {
            var output = RunProcess("powercfg.exe", "/getactivescheme");
            PowerPlanText.Text = string.IsNullOrWhiteSpace(output) ? "Unable to detect." : output.Trim();
        }
        catch (Exception ex)
        {
            PowerPlanText.Text = "Unable to detect: " + ex.Message;
        }
    }

    private void PowerSettings_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "ms-settings:powersleep",
            UseShellExecute = true
        });
    }

    private void RestorePoint_Click(object sender, RoutedEventArgs e)
    {
        var confirmed = MessageBox.Show(
            "Create a Windows system restore point now?",
            "Confirm restore point",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirmed != MessageBoxResult.Yes)
            return;

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -Command \"Checkpoint-Computer -Description 'Backtrack' -RestorePointType MODIFY_SETTINGS\"",
                UseShellExecute = true,
                Verb = "runas"
            };
            var process = Process.Start(startInfo);
            process?.WaitForExit();
            if (process == null || process.ExitCode != 0)
                throw new InvalidOperationException("Windows could not create the restore point.");
            Audit("restore_point.create", "requested");
            MessageBox.Show("Windows created the restore point.", "Restore point",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Could not start restore point creation: " + ex.Message,
                "Restore point", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Audit(string action, string details)
    {
        File.AppendAllText(_auditPath,
            DateTime.UtcNow.ToString("O") + "\t" + action + "\t" + details.Replace('\n', ' ') + Environment.NewLine);
    }

    private static IEnumerable<string> EnumerateFilesSafely(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            IEnumerable<string>? subdirectories = null;
            IEnumerable<string>? files = null;
            try
            {
                subdirectories = Directory.EnumerateDirectories(directory);
                files = Directory.EnumerateFiles(directory);
            }
            catch
            {
            }

            if (subdirectories != null)
            {
                foreach (var subdirectory in subdirectories)
                {
                    try
                    {
                        if ((File.GetAttributes(subdirectory) & FileAttributes.ReparsePoint) == 0)
                            pending.Push(subdirectory);
                    }
                    catch
                    {
                    }
                }
            }
            if (files != null)
            {
                foreach (var file in files)
                    yield return file;
            }
        }
    }

    private static string RunProcess(string fileName, string arguments)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };
        process.Start();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return output;
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return value.ToString(unit == 0 ? "N0" : "N1") + " " + units[unit];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }

    [DllImport("Kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);

    private static long GetTotalPhysicalMemory()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref status) ? (long)status.TotalPhysical : 0;
    }
}