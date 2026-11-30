using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using AntigravityHub.Models;
using Microsoft.Win32;

namespace AntigravityHub.Services;

public sealed class AntigravityBindingManager
{
    private const string UninstallRegistrySubKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\AntigravityHub";

    private readonly ProcessTracker _tracker = new();

    public static string InstallDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AntigravityHub");

    public static string InstalledHubExePath => Path.Combine(InstallDir, "AntigravityHub.exe");
    public static string InstalledRouterExePath => Path.Combine(InstallDir, "AntigravityRouter.exe");

    public static string StartMenuHubDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
        "Programs",
        "Antigravity Hub");

    public static string StartMenuHubShortcutPath => Path.Combine(StartMenuHubDir, "Antigravity Hub.lnk");

    public static IReadOnlyList<string> GetDefaultCandidateShortcuts()
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var startPrograms = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            "Programs");

        return
        [
            Path.Combine(desktop, "Antigravity.lnk"),
            Path.Combine(startPrograms, "Antigravity.lnk"),
            Path.Combine(startPrograms, "Antigravity", "Antigravity.lnk")
        ];
    }

    public AntigravityBindingStatus GetBindingStatus(
        IReadOnlyList<string>? customShortcutPaths = null,
        string? officialExeOverride = null)
    {
        var officialExe = officialExeOverride ?? _tracker.ResolvePrimaryAntigravityExe();
        if (string.IsNullOrEmpty(officialExe) || !File.Exists(officialExe))
            return AntigravityBindingStatus.OfficialNotFound;

        var candidates = customShortcutPaths ?? GetDefaultCandidateShortcuts();
        foreach (var lnkPath in candidates)
        {
            if (!File.Exists(lnkPath)) continue;
            var entry = TryReadShortcut(lnkPath);
            if (entry != null && IsBoundToHub(entry))
                return AntigravityBindingStatus.Bound;
        }
        return AntigravityBindingStatus.NotBound;
    }

    public (bool ok, string message) EnsureInstalledInCanonicalDir()
    {
        try
        {
            Directory.CreateDirectory(InstallDir);

            var currentExe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(currentExe)
                && File.Exists(currentExe)
                && Path.GetFileName(currentExe).Equals("AntigravityHub.exe", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(Path.GetFullPath(currentExe), Path.GetFullPath(InstalledHubExePath), StringComparison.OrdinalIgnoreCase))
            {
                CopyIfChangedSafe(currentExe, InstalledHubExePath);

                var currentDir = Path.GetDirectoryName(currentExe);
                if (!string.IsNullOrEmpty(currentDir))
                {
                    var adjacentRouter = Path.Combine(currentDir, "AntigravityRouter.exe");
                    if (File.Exists(adjacentRouter))
                    {
                        CopyIfChangedSafe(adjacentRouter, InstalledRouterExePath);
                    }
                }
            }

            var targetHubExe = File.Exists(InstalledHubExePath)
                ? InstalledHubExePath
                : (currentExe ?? InstalledHubExePath);

            if (File.Exists(targetHubExe))
            {
                Directory.CreateDirectory(StartMenuHubDir);
                TryWriteShortcut(StartMenuHubShortcutPath, new ShortcutBackupEntry
                {
                    TargetPath = targetHubExe,
                    Arguments = string.Empty,
                    WorkingDirectory = Path.GetDirectoryName(targetHubExe) ?? InstallDir,
                    IconLocation = $"{targetHubExe},0",
                    Description = "Antigravity Hub 工作台与设置"
                });

                var uninstallCmdPath = Path.Combine(InstallDir, "Uninstall-AntigravityHub.cmd");
                File.WriteAllText(
                    uninstallCmdPath,
                    "@echo off\r\n\"%~dp0AntigravityHub.exe\" --uninstall\r\n",
                    new UTF8Encoding(false));

                RegisterUninstallEntry(targetHubExe);
            }

            return (true, InstallDir);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public (bool ok, int boundCount, string message) BindShortcuts(
        string? hubExeOverride = null,
        IReadOnlyList<string>? customShortcutPaths = null,
        string? officialExeOverride = null,
        bool persistBackupsToSettings = true,
        Dictionary<string, ShortcutBackupEntry>? externalBackupStore = null)
    {
        var officialExe = officialExeOverride ?? _tracker.ResolvePrimaryAntigravityExe();
        if (string.IsNullOrEmpty(officialExe) || !File.Exists(officialExe))
            return (false, 0, "未检测到官方 Antigravity 客户端");

        var hubExe = hubExeOverride
            ?? (File.Exists(InstalledHubExePath) ? InstalledHubExePath : Environment.ProcessPath);
        if (string.IsNullOrEmpty(hubExe) || !File.Exists(hubExe))
            return (false, 0, "未找到 AntigravityHub.exe");

        var candidates = customShortcutPaths ?? GetDefaultCandidateShortcuts();
        var boundCount = 0;

        foreach (var lnkPath in candidates)
        {
            if (!File.Exists(lnkPath)) continue;
            var current = TryReadShortcut(lnkPath);
            if (current == null) continue;

            var isOfficialTarget = Path.GetFileName(current.TargetPath)
                .Equals("Antigravity.exe", StringComparison.OrdinalIgnoreCase);
            var alreadyBound = IsBoundToHub(current);
            if (!isOfficialTarget && !alreadyBound)
                continue;

            var origArgs = current.Arguments;
            if (alreadyBound)
            {
                origArgs = StripLaunchFlagPrefix(origArgs);
            }
            else
            {
                if (externalBackupStore != null && !externalBackupStore.ContainsKey(lnkPath))
                {
                    externalBackupStore[lnkPath] = current;
                }
                if (persistBackupsToSettings && SettingsStore.Shared.GetShortcutBackup(lnkPath) == null)
                {
                    SettingsStore.Shared.SaveShortcutBackup(lnkPath, current);
                }
            }

            var updatedArgs = string.IsNullOrWhiteSpace(origArgs)
                ? "--launch-antigravity"
                : $"--launch-antigravity {origArgs.Trim()}";

            var hasExplicitIcon = !string.IsNullOrWhiteSpace(current.IconLocation)
                && !current.IconLocation.TrimStart().StartsWith(',');
            var iconLoc = hasExplicitIcon
                ? current.IconLocation
                : $"{officialExe},0";
            var workDir = !string.IsNullOrWhiteSpace(current.WorkingDirectory)
                ? current.WorkingDirectory
                : (Path.GetDirectoryName(officialExe) ?? string.Empty);

            var written = TryWriteShortcut(lnkPath, new ShortcutBackupEntry
            {
                TargetPath = hubExe,
                Arguments = updatedArgs,
                WorkingDirectory = workDir,
                IconLocation = iconLoc,
                Description = current.Description
            });

            if (written) boundCount++;
        }

        if (customShortcutPaths == null)
        {
            SandboxManager.EnsureExistingSandboxLaunchersTriggerHub();
        }

        if (boundCount == 0)
            return (false, 0, "未在桌面或开始菜单找到可绑定的 Antigravity 快捷方式");

        return (true, boundCount, $"已成功绑定 {boundCount} 个 Antigravity 启动快捷方式");
    }

    public (bool ok, int restoredCount, string message) UnbindAndRestoreShortcuts(
        IReadOnlyList<string>? customShortcutPaths = null,
        string? officialExeOverride = null,
        bool persistBackupsToSettings = true,
        Dictionary<string, ShortcutBackupEntry>? externalBackupStore = null)
    {
        var officialExe = officialExeOverride ?? _tracker.ResolvePrimaryAntigravityExe();
        var candidates = new HashSet<string>(customShortcutPaths ?? GetDefaultCandidateShortcuts(), StringComparer.OrdinalIgnoreCase);
        if (externalBackupStore != null)
        {
            foreach (var key in externalBackupStore.Keys) candidates.Add(key);
        }
        if (persistBackupsToSettings)
        {
            foreach (var key in SettingsStore.Shared.GetAllShortcutBackups().Keys) candidates.Add(key);
        }

        var restoredCount = 0;
        foreach (var lnkPath in candidates)
        {
            ShortcutBackupEntry? backup = null;
            if (externalBackupStore != null && externalBackupStore.TryGetValue(lnkPath, out var ext))
            {
                backup = ext;
            }
            else if (persistBackupsToSettings)
            {
                backup = SettingsStore.Shared.GetShortcutBackup(lnkPath);
            }

            if (File.Exists(lnkPath))
            {
                var current = TryReadShortcut(lnkPath);
                if (backup != null && !string.IsNullOrWhiteSpace(backup.TargetPath))
                {
                    if (TryWriteShortcut(lnkPath, backup))
                        restoredCount++;
                }
                else if (current != null && IsBoundToHub(current) && !string.IsNullOrEmpty(officialExe))
                {
                    var cleanArgs = StripLaunchFlagPrefix(current.Arguments);
                    if (TryWriteShortcut(lnkPath, new ShortcutBackupEntry
                    {
                        TargetPath = officialExe,
                        Arguments = cleanArgs,
                        WorkingDirectory = Path.GetDirectoryName(officialExe) ?? string.Empty,
                        IconLocation = $"{officialExe},0",
                        Description = current.Description
                    }))
                    {
                        restoredCount++;
                    }
                }
            }

            externalBackupStore?.Remove(lnkPath);
            if (persistBackupsToSettings)
            {
                SettingsStore.Shared.RemoveShortcutBackup(lnkPath);
            }
        }

        return (true, restoredCount, $"已恢复 {restoredCount} 个官方 Antigravity 快捷方式");
    }

    public bool LaunchOfficialAntigravityDirect(IEnumerable<string> forwardedArgs)
    {
        var officialExe = _tracker.ResolvePrimaryAntigravityExe();
        if (string.IsNullOrEmpty(officialExe) || !File.Exists(officialExe))
        {
            officialExe = SettingsStore.Shared.GetAllShortcutBackups().Values
                .Select(v => v.TargetPath)
                .FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p)
                    && !Path.GetFileName(p).Equals("AntigravityHub.exe", StringComparison.OrdinalIgnoreCase));
        }

        if (string.IsNullOrEmpty(officialExe) || !File.Exists(officialExe))
            return false;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = officialExe,
                WorkingDirectory = Path.GetDirectoryName(officialExe) ?? string.Empty,
                UseShellExecute = false
            };
            foreach (var arg in forwardedArgs)
            {
                if (!string.IsNullOrWhiteSpace(arg))
                    psi.ArgumentList.Add(arg);
            }
            Process.Start(psi);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public string PerformFullUninstall()
    {
        var (_, restored, _) = UnbindAndRestoreShortcuts();

        var routerMgr = new RouterManager();
        if (routerMgr.GetRouterStatus() == SmartRouterStatus.Active)
        {
            routerMgr.RestoreOfficialHandler();
        }

        StartupManager.SetEnabled(false);
        SettingsStore.Shared.HasCompletedFirstRunAutoBind = false;

        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(UninstallRegistrySubKey, throwOnMissingSubKey: false);
        }
        catch
        {
            // Ignore registry cleanup errors
        }

        try
        {
            if (File.Exists(StartMenuHubShortcutPath)) File.Delete(StartMenuHubShortcutPath);
            if (Directory.Exists(StartMenuHubDir) && !Directory.EnumerateFileSystemEntries(StartMenuHubDir).Any())
            {
                Directory.Delete(StartMenuHubDir, recursive: false);
            }
        }
        catch
        {
            // Ignore Start Menu cleanup errors
        }

        var selfPid = Environment.ProcessId;
        foreach (var proc in Process.GetProcessesByName("AntigravityHub"))
        {
            try
            {
                if (proc.Id != selfPid)
                {
                    proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(3000);
                }
            }
            catch
            {
                // Ignore
            }
            finally
            {
                proc.Dispose();
            }
        }

        if (Directory.Exists(InstallDir))
        {
            try
            {
                var safeDir = InstallDir.Replace("\"", string.Empty);
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c ping 127.0.0.1 -n 3 >nul & rmdir /s /q \"{safeDir}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
            }
            catch
            {
                // Ignore self-delete scheduling failure
            }
        }

        return $"已完成 Antigravity Hub 卸载清理（已恢复 {restored} 个快捷方式与官方默认回调，用户多开沙盒与官方数据未受影响）。";
    }

    private static void RegisterUninstallEntry(string hubExePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(UninstallRegistrySubKey, writable: true);
        if (key == null) return;

        key.SetValue("DisplayName", "Antigravity Hub", RegistryValueKind.String);
        key.SetValue("Publisher", "Xkongai", RegistryValueKind.String);
        key.SetValue("DisplayVersion", "1.5.0", RegistryValueKind.String);
        key.SetValue("DisplayIcon", hubExePath, RegistryValueKind.String);
        key.SetValue("InstallLocation", InstallDir, RegistryValueKind.String);
        key.SetValue("UninstallString", $"\"{hubExePath}\" --uninstall", RegistryValueKind.String);
        key.SetValue("QuietUninstallString", $"\"{hubExePath}\" --uninstall --silent", RegistryValueKind.String);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    private static void CopyIfChangedSafe(string src, string dst)
    {
        try
        {
            if (File.Exists(dst))
            {
                var sInfo = new FileInfo(src);
                var dInfo = new FileInfo(dst);
                if (sInfo.Length == dInfo.Length && Math.Abs((sInfo.LastWriteTimeUtc - dInfo.LastWriteTimeUtc).TotalSeconds) < 2)
                    return;
            }
            File.Copy(src, dst, overwrite: true);
        }
        catch
        {
            // Destination may be locked by a running instance; skip copy
        }
    }

    private static bool IsBoundToHub(ShortcutBackupEntry entry) =>
        Path.GetFileName(entry.TargetPath).Equals("AntigravityHub.exe", StringComparison.OrdinalIgnoreCase)
        && entry.Arguments.Contains("--launch-antigravity", StringComparison.OrdinalIgnoreCase);

    private static string StripLaunchFlagPrefix(string args)
    {
        if (string.IsNullOrWhiteSpace(args)) return string.Empty;
        var trimmed = args.Trim();
        const string flag = "--launch-antigravity";
        if (trimmed.StartsWith(flag, StringComparison.OrdinalIgnoreCase))
        {
            return trimmed[flag.Length..].Trim();
        }
        return trimmed;
    }

    public static ShortcutBackupEntry? TryReadShortcut(string lnkPath)
    {
        object? shell = null;
        object? shortcut = null;
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return null;
            shell = Activator.CreateInstance(shellType);
            if (shell == null) return null;

            shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [lnkPath]);
            if (shortcut == null) return null;

            var sType = shortcut.GetType();
            return new ShortcutBackupEntry
            {
                TargetPath = sType.InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null) as string ?? string.Empty,
                Arguments = sType.InvokeMember("Arguments", BindingFlags.GetProperty, null, shortcut, null) as string ?? string.Empty,
                WorkingDirectory = sType.InvokeMember("WorkingDirectory", BindingFlags.GetProperty, null, shortcut, null) as string ?? string.Empty,
                IconLocation = sType.InvokeMember("IconLocation", BindingFlags.GetProperty, null, shortcut, null) as string ?? string.Empty,
                Description = sType.InvokeMember("Description", BindingFlags.GetProperty, null, shortcut, null) as string ?? string.Empty
            };
        }
        catch
        {
            return null;
        }
        finally
        {
            ReleaseCom(shortcut);
            ReleaseCom(shell);
        }
    }

    public static bool TryWriteShortcut(string lnkPath, ShortcutBackupEntry entry)
    {
        object? shell = null;
        object? shortcut = null;
        try
        {
            var dir = Path.GetDirectoryName(lnkPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return false;
            shell = Activator.CreateInstance(shellType);
            if (shell == null) return false;

            shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [lnkPath]);
            if (shortcut == null) return false;

            var sType = shortcut.GetType();
            sType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, [entry.TargetPath]);
            sType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, [entry.Arguments]);
            sType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, [entry.WorkingDirectory]);
            if (!string.IsNullOrWhiteSpace(entry.IconLocation))
                sType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, [entry.IconLocation]);
            if (!string.IsNullOrEmpty(entry.Description))
                sType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, [entry.Description]);
            sType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            ReleaseCom(shortcut);
            ReleaseCom(shell);
        }
    }

    private static void ReleaseCom(object? obj)
    {
        if (obj != null && Marshal.IsComObject(obj))
        {
            try { Marshal.FinalReleaseComObject(obj); } catch { }
        }
    }
}

public sealed class BundledAutoExitEvaluator
{
    private readonly DateTimeOffset _startedAt;
    private readonly bool _launchedViaBridge;
    private readonly TimeSpan _closeGrace;
    private readonly TimeSpan _bridgeStartupGrace;

    private bool _hasSeenRunning;
    private DateTimeOffset? _closedSince;

    public BundledAutoExitEvaluator(
        DateTimeOffset startedAt,
        bool launchedViaBridge,
        TimeSpan? closeGrace = null,
        TimeSpan? bridgeStartupGrace = null)
    {
        _startedAt = startedAt;
        _launchedViaBridge = launchedViaBridge;
        _closeGrace = closeGrace ?? TimeSpan.FromSeconds(8);
        _bridgeStartupGrace = bridgeStartupGrace ?? TimeSpan.FromSeconds(30);
    }

    public bool ShouldExitNow(
        DateTimeOffset now,
        HubRunMode runMode,
        int runningAntigravityCount,
        bool isControlCenterVisible)
    {
        if (runningAntigravityCount > 0)
        {
            _hasSeenRunning = true;
            _closedSince = null;
            return false;
        }

        if (runMode != HubRunMode.BundledWithAntigravity || isControlCenterVisible)
        {
            _closedSince = null;
            return false;
        }

        var eligible = _hasSeenRunning || (_launchedViaBridge && (now - _startedAt) >= _bridgeStartupGrace);
        if (!eligible)
        {
            _closedSince = null;
            return false;
        }

        _closedSince ??= now;
        return (now - _closedSince.Value) >= _closeGrace;
    }
}
