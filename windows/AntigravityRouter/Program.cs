using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AntigravityRouter;

internal sealed record AntigravityInstance(
    string Id,
    string Label,
    int Pid,
    string SandboxHome,
    bool IsSandboxed,
    string ExePath);

internal static partial class Program
{
    private static readonly string RealHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Any(a => a is "--status" or "--test"))
        {
            if (!Console.IsOutputRedirected)
            {
                Win32.AttachConsole(-1);
            }
            try { Console.OutputEncoding = Encoding.UTF8; } catch { }
            RunDiagnostics();
            return;
        }

        var urlArg = args.FirstOrDefault(a => a.StartsWith("antigravity://", StringComparison.OrdinalIgnoreCase));
        var target = SelectTargetInstance(verbose: false);

        if (target != null)
        {
            Activate(target, urlArg);
        }
        else
        {
            var primaryExe = ResolvePrimaryExe();
            if (!string.IsNullOrEmpty(primaryExe) && File.Exists(primaryExe))
            {
                var psi = new ProcessStartInfo
                {
                    FileName = primaryExe,
                    Arguments = string.IsNullOrEmpty(urlArg) ? string.Empty : $"\"{urlArg}\"",
                    UseShellExecute = false
                };
                try { Process.Start(psi); } catch { }
            }
        }
    }

    private static void RunDiagnostics()
    {
        var instances = DiscoverRunningInstances();
        Console.WriteLine("=== Antigravity Smart URL Router Diagnostics (Windows) ===");
        Console.WriteLine($"Running instances ({instances.Count}):");
        foreach (var inst in instances)
        {
            Console.WriteLine($"  - {inst.Label} | PID={inst.Pid} | sandbox={(inst.IsSandboxed ? inst.SandboxHome : "default")}");
        }

        var chosen = SelectTargetInstance(verbose: true);
        if (chosen != null)
        {
            Console.WriteLine($"=> Active route target: {chosen.Label} (PID {chosen.Pid})");
        }
        else
        {
            Console.WriteLine("=> No running instance (would launch primary Antigravity.exe)");
        }
    }

    private static List<AntigravityInstance> DiscoverRunningInstances()
    {
        var result = new List<AntigravityInstance>();
        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var p in Process.GetProcessesByName("Antigravity"))
        {
            try
            {
                var pid = p.Id;
                var cmdLine = Win32.TryGetProcessCommandLine(pid) ?? string.Empty;
                if (cmdLine.Contains("--type=", StringComparison.OrdinalIgnoreCase))
                    continue;

                var exePath = string.Empty;
                try { exePath = p.MainModule?.FileName ?? string.Empty; } catch { }
                if (string.IsNullOrEmpty(exePath)) exePath = ResolvePrimaryExe() ?? string.Empty;

                var sandboxHome = ExtractSandboxHome(cmdLine);
                if (sandboxHome != null)
                {
                    var dirName = Path.GetFileName(sandboxHome);
                    var slug = dirName.StartsWith(".antigravity-", StringComparison.OrdinalIgnoreCase)
                               && dirName.EndsWith("-home", StringComparison.OrdinalIgnoreCase)
                        ? dirName[".antigravity-".Length..^"-home".Length]
                        : dirName;
                    var pretty = slug.Length > 0 ? char.ToUpperInvariant(slug[0]) + slug[1..] : slug;
                    if (seenKeys.Add(sandboxHome))
                    {
                        result.Add(new AntigravityInstance(slug, $"Antigravity {pretty}", pid, sandboxHome, true, exePath));
                    }
                }
                else
                {
                    if (seenKeys.Add("primary"))
                    {
                        result.Add(new AntigravityInstance("primary", "Antigravity (Primary)", pid, RealHome, false, exePath));
                    }
                }
            }
            catch
            {
                // Process exited mid-scan
            }
            finally
            {
                p.Dispose();
            }
        }
        return result;
    }

    private static AntigravityInstance? SelectTargetInstance(bool verbose)
    {
        var instances = DiscoverRunningInstances();
        if (instances.Count == 0)
        {
            if (verbose) Console.WriteLine("[Router] No running Antigravity instances found.");
            return null;
        }
        if (instances.Count == 1)
        {
            if (verbose) Console.WriteLine($"[Router] Only 1 instance running -> {instances[0].Label} (PID {instances[0].Pid})");
            return instances[0];
        }

        // Signal 1: Sandbox whose isolated state/storage/cookies were updated in the last 15 seconds
        var now = DateTimeOffset.UtcNow;
        AntigravityInstance? freshestSandbox = null;
        var freshestTime = DateTimeOffset.MinValue;

        foreach (var inst in instances.Where(i => i.IsSandboxed))
        {
            var probePaths = new[]
            {
                Path.Combine(inst.SandboxHome, "AppData", "Roaming", "Antigravity", "app_storage.json"),
                Path.Combine(inst.SandboxHome, "AppData", "Roaming", "Antigravity", "Network", "Cookies"),
                Path.Combine(inst.SandboxHome, ".gemini", "antigravity", "antigravity_state.pbtxt")
            };

            foreach (var path in probePaths)
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    var mtime = new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);
                    var age = (now - mtime).TotalSeconds;
                    if (verbose)
                        Console.WriteLine($"[Router] Signal 1 ({Path.GetFileName(path)}): {inst.Label} (PID {inst.Pid}) -> {age:F1}s ago");
                    if (age >= -5 && age <= 15 && mtime > freshestTime)
                    {
                        freshestTime = mtime;
                        freshestSandbox = inst;
                    }
                }
                catch
                {
                    // Ignore
                }
            }
        }

        if (freshestSandbox != null)
        {
            if (verbose) Console.WriteLine($"[Router] Selected via Signal 1 (Fresh sandbox write): {freshestSandbox.Label} (PID {freshestSandbox.Pid})");
            return freshestSandbox;
        }

        // Signal 2: Topmost visible Antigravity window in Z-order
        var pidMap = instances.ToDictionary(i => i.Pid);
        AntigravityInstance? zWinner = null;
        Win32.EnumWindows((hwnd, _) =>
        {
            if (!Win32.IsWindowVisible(hwnd) || Win32.IsIconic(hwnd)) return true;
            Win32.GetWindowThreadProcessId(hwnd, out var pidRaw);
            if (!pidMap.TryGetValue((int)pidRaw, out var matched)) return true;
            if (!Win32.HasSubstantialBounds(hwnd)) return true;
            zWinner = matched;
            return false;
        }, IntPtr.Zero);

        if (zWinner != null)
        {
            if (verbose) Console.WriteLine($"[Router] Selected via Signal 2 (Topmost Window Z-Order): {zWinner.Label} (PID {zWinner.Pid})");
            return zWinner;
        }

        if (verbose) Console.WriteLine($"[Router] Fallback to first running instance: {instances[0].Label} (PID {instances[0].Pid})");
        return instances[0];
    }

    private static void Activate(AntigravityInstance target, string? urlString)
    {
        var hwnd = Win32.FindVisibleWindowForPid(target.Pid);
        if (hwnd != IntPtr.Zero)
        {
            if (Win32.IsIconic(hwnd))
                Win32.ShowWindow(hwnd, Win32.SW_RESTORE);
            Win32.SetForegroundWindow(hwnd);
        }

        if (!string.IsNullOrEmpty(urlString) && HasDeepLinkPayload(urlString) && File.Exists(target.ExePath))
        {
            var userDataDir = target.IsSandboxed
                ? Path.Combine(target.SandboxHome, "AppData", "Roaming", "Antigravity")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Antigravity");

            var psi = new ProcessStartInfo
            {
                FileName = target.ExePath,
                Arguments = $"--user-data-dir=\"{userDataDir}\" \"{urlString}\"",
                UseShellExecute = false
            };

            if (target.IsSandboxed)
            {
                psi.Environment["USERPROFILE"] = target.SandboxHome;
                psi.Environment["HOME"] = target.SandboxHome;
                psi.Environment["APPDATA"] = Path.Combine(target.SandboxHome, "AppData", "Roaming");
                psi.Environment["LOCALAPPDATA"] = Path.Combine(target.SandboxHome, "AppData", "Local");
                psi.Environment["SSH_CONNECTION"] = "127.0.0.1 1234 127.0.0.1 22";
            }

            try { Process.Start(psi); } catch { }
        }
    }

    private static bool HasDeepLinkPayload(string urlString)
    {
        if (!Uri.TryCreate(urlString, UriKind.Absolute, out var uri)) return false;
        return !string.IsNullOrEmpty(uri.Host)
            || !string.IsNullOrEmpty(uri.AbsolutePath.Trim('/'))
            || !string.IsNullOrEmpty(uri.Query);
    }

    private static string? ExtractSandboxHome(string cmdLine)
    {
        if (string.IsNullOrEmpty(cmdLine)) return null;
        var m = UserDataDirRegex().Match(cmdLine);
        if (!m.Success) return null;
        var raw = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
        var seg = SandboxSegmentRegex().Match(raw);
        if (!seg.Success) return null;
        var full = Path.Combine(RealHome, seg.Value);
        return string.Equals(full, RealHome, StringComparison.OrdinalIgnoreCase) ? null : full;
    }

    private static string? ResolvePrimaryExe()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var candidates = new[]
        {
            Path.Combine(local, "Programs", "antigravity", "Antigravity.exe"),
            Path.Combine(local, "Programs", "Antigravity", "Antigravity.exe")
        };
        foreach (var c in candidates)
        {
            if (File.Exists(c)) return c;
        }
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\antigravity\shell\open\command");
            if (key?.GetValue(null) is string cmd && !cmd.Contains("AntigravityRouter.exe", StringComparison.OrdinalIgnoreCase))
            {
                var m = QuotedExeRegex().Match(cmd);
                var exe = m.Success ? m.Groups[1].Value : cmd.Split(' ', 2)[0].Trim('"');
                if (File.Exists(exe)) return exe;
            }
        }
        catch { }
        return null;
    }

    [GeneratedRegex("--user-data-dir=(?:\"([^\"]+)\"|([^\\s]+))", RegexOptions.IgnoreCase)]
    private static partial Regex UserDataDirRegex();

    [GeneratedRegex(@"\.antigravity-[a-zA-Z0-9_-]+-home", RegexOptions.IgnoreCase)]
    private static partial Regex SandboxSegmentRegex();

    [GeneratedRegex("^\"([^\"]+)\"")]
    private static partial Regex QuotedExeRegex();
}

internal static class Win32
{
    public const int SW_RESTORE = 9;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const int ProcessCommandLineInformation = 60;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct UNICODE_STRING
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("kernel32.dll")]
    public static extern bool AttachConsole(int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(
        IntPtr processHandle, int processInformationClass, IntPtr processInformation, uint processInformationLength, out uint returnLength);

    public static bool HasSubstantialBounds(IntPtr hwnd) =>
        GetWindowRect(hwnd, out var r) && (r.Right - r.Left) >= 300 && (r.Bottom - r.Top) >= 200;

    public static IntPtr FindVisibleWindowForPid(int pid)
    {
        var found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            GetWindowThreadProcessId(hwnd, out var p);
            if ((int)p != pid) return true;
            if (HasSubstantialBounds(hwnd))
            {
                found = hwnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static string? TryGetProcessCommandLine(int pid)
    {
        var hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProc == IntPtr.Zero) return null;
        try
        {
            uint size = 4096;
            for (var i = 0; i < 3; i++)
            {
                var buf = Marshal.AllocHGlobal((int)size);
                try
                {
                    var st = NtQueryInformationProcess(hProc, ProcessCommandLineInformation, buf, size, out var needed);
                    if (st == 0)
                    {
                        var us = Marshal.PtrToStructure<UNICODE_STRING>(buf);
                        if (us.Buffer == IntPtr.Zero || us.Length == 0) return string.Empty;
                        return Marshal.PtrToStringUni(us.Buffer, us.Length / 2);
                    }
                    unchecked
                    {
                        if ((st == (int)0xC0000004 || st == (int)0xC0000023) && needed > size && needed <= 1_048_576)
                        {
                            size = needed;
                            continue;
                        }
                    }
                    return null;
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
            return null;
        }
        catch
        {
            return null;
        }
        finally
        {
            CloseHandle(hProc);
        }
    }
}
