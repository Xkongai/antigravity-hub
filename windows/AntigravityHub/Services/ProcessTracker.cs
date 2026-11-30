using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using AntigravityHub.Models;
using Microsoft.Win32;

namespace AntigravityHub.Services;

/// <summary>
/// Dynamically discovers primary and isolated Antigravity instances on Windows,
/// scans running Antigravity.exe PIDs/RAM/sandboxes, and tracks active window geometry.
/// </summary>
public sealed partial class ProcessTracker
{
    private static readonly string[] Palette =
    [
        "#38BDF8", // Sky
        "#A855F7", // Purple
        "#F59E0B", // Amber Gold
        "#34D399", // Emerald
        "#FB7185"  // Rose
    ];

    private readonly string _realHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private readonly string _primaryAppData = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Antigravity");

    public string? ResolvePrimaryAntigravityExe()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var candidates = new[]
        {
            Path.Combine(localAppData, "Programs", "antigravity", "Antigravity.exe"),
            Path.Combine(localAppData, "Programs", "Antigravity", "Antigravity.exe")
        };

        foreach (var c in candidates)
        {
            if (File.Exists(c)) return c;
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\antigravity\shell\open\command");
            if (key?.GetValue(null) is string cmd && !string.IsNullOrWhiteSpace(cmd))
            {
                var match = QuotedExeRegex().Match(cmd);
                var exe = match.Success ? match.Groups[1].Value : cmd.Split(' ', 2)[0].Trim('"');
                if (File.Exists(exe) && !exe.EndsWith("AntigravityRouter.exe", StringComparison.OrdinalIgnoreCase))
                    return exe;
            }
        }
        catch
        {
            // Ignore registry errors
        }
        return null;
    }

    public List<AntigravityInstanceState> DiscoverInstalledInstances()
    {
        var result = new List<AntigravityInstanceState>();
        var primaryExe = ResolvePrimaryAntigravityExe() ?? string.Empty;

        result.Add(new AntigravityInstanceState
        {
            Id = "primary",
            AppDisplayName = "Antigravity",
            HomePath = _realHome,
            AppDataPath = _primaryAppData,
            LauncherPath = primaryExe,
            FallbackAccentHex = Palette[0]
        });

        var activeHomes = new HashSet<string>(
            ScanRunningProcesses().Select(p => p.SandboxHome).Where(h => !string.IsNullOrEmpty(h))!,
            StringComparer.OrdinalIgnoreCase);

        try
        {
            var sandboxes = Directory.EnumerateDirectories(_realHome, ".antigravity-*-home")
                .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var colorIdx = 1;
            foreach (var fullPath in sandboxes)
            {
                var dirName = Path.GetFileName(fullPath);
                if (string.IsNullOrEmpty(dirName) || !dirName.EndsWith("-home", StringComparison.OrdinalIgnoreCase))
                    continue;

                var slug = dirName[".antigravity-".Length..^"-home".Length];
                if (string.IsNullOrWhiteSpace(slug)) continue;

                var meta = TryReadSandboxMeta(fullPath);
                var pretty = char.ToUpperInvariant(slug[0]) + (slug.Length > 1 ? slug[1..] : string.Empty);
                var appName = !string.IsNullOrWhiteSpace(meta?.AppDisplayName)
                    ? meta!.AppDisplayName!
                    : $"Antigravity {pretty}";

                var launcherPath = FindExistingLauncherPath(fullPath, appName, meta?.LauncherPath);
                var launcherExists = !string.IsNullOrEmpty(launcherPath);

                // Skip orphaned sandbox directories unless launcher exists or process is actively running
                if (!launcherExists && !activeHomes.Contains(fullPath))
                    continue;

                var appDataPath = Path.Combine(fullPath, "AppData", "Roaming", "Antigravity");
                var accent = Palette[colorIdx % Palette.Length];
                colorIdx++;

                result.Add(new AntigravityInstanceState
                {
                    Id = slug,
                    AppDisplayName = appName,
                    HomePath = fullPath,
                    AppDataPath = appDataPath,
                    LauncherPath = launcherPath ?? string.Empty,
                    FallbackAccentHex = accent
                });
            }
        }
        catch
        {
            // Ignore enumeration failure
        }

        return result;
    }

    public List<DiscoveredProcessInfo> ScanRunningProcesses()
    {
        var procs = Process.GetProcessesByName("Antigravity");
        var ramByKey = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var mainByKey = new Dictionary<string, (int pid, string? sandbox, IntPtr hwnd)>(StringComparer.OrdinalIgnoreCase);

        foreach (var p in procs)
        {
            try
            {
                var pid = p.Id;
                var cmdLine = Win32Interop.TryGetProcessCommandLine(pid) ?? string.Empty;
                var sandbox = ExtractSandboxHome(cmdLine);
                var key = sandbox ?? "primary";

                long ws = 0;
                try { ws = p.WorkingSet64; } catch { }
                ramByKey[key] = ramByKey.GetValueOrDefault(key) + ws;

                var isMainProcess = !cmdLine.Contains("--type=", StringComparison.OrdinalIgnoreCase);
                if (isMainProcess)
                {
                    IntPtr hwnd = IntPtr.Zero;
                    try { hwnd = p.MainWindowHandle; } catch { }

                    if (!mainByKey.TryGetValue(key, out var existing) || (existing.hwnd == IntPtr.Zero && hwnd != IntPtr.Zero))
                    {
                        mainByKey[key] = (pid, sandbox, hwnd);
                    }
                }
            }
            catch
            {
                // Process may exit mid-scan
            }
            finally
            {
                p.Dispose();
            }
        }

        var result = new List<DiscoveredProcessInfo>(mainByKey.Count);
        foreach (var kvp in mainByKey)
        {
            var totalBytes = ramByKey.GetValueOrDefault(kvp.Key);
            var mb = (int)Math.Max(1, totalBytes / (1024 * 1024));
            result.Add(new DiscoveredProcessInfo(kvp.Value.pid, kvp.Value.sandbox, mb, kvp.Value.hwnd));
        }
        return result;
    }

    public ActiveAntigravityWindowInfo? DetectActiveAntigravityWindow(HashSet<int> knownMainPids, int hubPid)
    {
        if (knownMainPids.Count == 0) return null;

        var fgHwnd = Win32Interop.GetForegroundWindow();
        int fgPid = 0;
        if (fgHwnd != IntPtr.Zero)
        {
            Win32Interop.GetWindowThreadProcessId(fgHwnd, out var pidOut);
            fgPid = (int)pidOut;
        }
        var isSystemFrontmost = knownMainPids.Contains(fgPid) || fgPid == hubPid;

        // First check if the foreground window itself belongs to a tracked Antigravity main process
        if (knownMainPids.Contains(fgPid)
            && Win32Interop.IsWindowVisible(fgHwnd)
            && !Win32Interop.IsIconic(fgHwnd))
        {
            var b = Win32Interop.GetWindowBoundsPx(fgHwnd);
            if (b is { Width: >= 300, Height: >= 200 })
            {
                return new ActiveAntigravityWindowInfo(fgPid, fgHwnd, b.Value, isSystemFrontmost);
            }
        }

        // Otherwise walk Z-order top-to-bottom to locate the topmost visible Antigravity window
        ActiveAntigravityWindowInfo? found = null;
        Win32Interop.EnumWindows((hwnd, _) =>
        {
            if (!Win32Interop.IsWindowVisible(hwnd) || Win32Interop.IsIconic(hwnd))
                return true;

            Win32Interop.GetWindowThreadProcessId(hwnd, out var pidRaw);
            var pid = (int)pidRaw;
            if (!knownMainPids.Contains(pid))
                return true;

            var bounds = Win32Interop.GetWindowBoundsPx(hwnd);
            if (bounds is not { Width: >= 300, Height: >= 200 })
                return true;

            found = new ActiveAntigravityWindowInfo(pid, hwnd, bounds.Value, isSystemFrontmost);
            return false; // Stop at topmost Z-order match
        }, IntPtr.Zero);

        return found;
    }

    public void FocusOrLaunch(AntigravityInstanceState inst)
    {
        if (inst.Pid is int pid)
        {
            var targetHwnd = inst.MainWindowHandle;
            if (targetHwnd == IntPtr.Zero || !Win32Interop.IsWindowVisible(targetHwnd))
            {
                targetHwnd = FindFirstVisibleWindowForPid(pid);
            }

            if (targetHwnd != IntPtr.Zero)
            {
                if (Win32Interop.IsIconic(targetHwnd))
                    Win32Interop.ShowWindow(targetHwnd, Win32Interop.SW_RESTORE);
                Win32Interop.SetForegroundWindow(targetHwnd);
                return;
            }
        }

        if (!string.IsNullOrWhiteSpace(inst.LauncherPath) && File.Exists(inst.LauncherPath))
        {
            try
            {
                Process.Start(new ProcessStartInfo(inst.LauncherPath) { UseShellExecute = true });
            }
            catch
            {
                // Ignore launch failure
            }
        }
    }

    private static IntPtr FindFirstVisibleWindowForPid(int targetPid)
    {
        var found = IntPtr.Zero;
        Win32Interop.EnumWindows((hwnd, _) =>
        {
            if (!Win32Interop.IsWindowVisible(hwnd)) return true;
            Win32Interop.GetWindowThreadProcessId(hwnd, out var pidRaw);
            if ((int)pidRaw != targetPid) return true;
            var b = Win32Interop.GetWindowBoundsPx(hwnd);
            if (b is { Width: >= 300, Height: >= 200 })
            {
                found = hwnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private string? ExtractSandboxHome(string cmdLine)
    {
        if (string.IsNullOrEmpty(cmdLine)) return null;
        var match = UserDataDirRegex().Match(cmdLine);
        if (!match.Success) return null;

        var rawDir = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
        if (string.IsNullOrWhiteSpace(rawDir)) return null;

        var sandboxMatch = SandboxDirSegmentRegex().Match(rawDir);
        if (!sandboxMatch.Success) return null;

        var sandboxHome = Path.Combine(_realHome, sandboxMatch.Value);
        return string.Equals(sandboxHome, _realHome, StringComparison.OrdinalIgnoreCase)
            ? null
            : sandboxHome;
    }

    private string? FindExistingLauncherPath(string sandboxHome, string appName, string? metaLauncherPath)
    {
        if (!string.IsNullOrWhiteSpace(metaLauncherPath) && File.Exists(metaLauncherPath))
            return metaLauncherPath;

        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var startPrograms = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            "Programs",
            "Antigravity Hub");

        var candidates = new[]
        {
            Path.Combine(sandboxHome, "launch.cmd"),
            Path.Combine(desktop, $"{appName}.lnk"),
            Path.Combine(startPrograms, $"{appName}.lnk")
        };

        return candidates.FirstOrDefault(File.Exists);
    }

    private static SandboxMeta? TryReadSandboxMeta(string sandboxHome)
    {
        try
        {
            var metaPath = Path.Combine(sandboxHome, ".antigravity-hub-meta.json");
            if (!File.Exists(metaPath)) return null;
            var json = File.ReadAllText(metaPath);
            return JsonSerializer.Deserialize<SandboxMeta>(json);
        }
        catch
        {
            return null;
        }
    }

    private sealed class SandboxMeta
    {
        public string? AppDisplayName { get; set; }
        public string? LauncherPath { get; set; }
    }

    [GeneratedRegex("^\"([^\"]+)\"")]
    private static partial Regex QuotedExeRegex();

    [GeneratedRegex("--user-data-dir=(?:\"([^\"]+)\"|([^\\s]+))", RegexOptions.IgnoreCase)]
    private static partial Regex UserDataDirRegex();

    [GeneratedRegex(@"\.antigravity-[a-zA-Z0-9_-]+-home", RegexOptions.IgnoreCase)]
    private static partial Regex SandboxDirSegmentRegex();
}
