using System.IO;
using AntigravityHub.Models;
using Microsoft.Win32;

namespace AntigravityHub.Services;

/// <summary>
/// Manages the user-level HKCU\Software\Classes\antigravity protocol handler
/// for Smart OAuth Callback Routing without requiring Administrator privileges.
/// </summary>
public sealed class RouterManager
{
    private const string ProtocolRootKey = @"Software\Classes\antigravity";
    private const string CommandSubKey = @"Software\Classes\antigravity\shell\open\command";

    private readonly ProcessTracker _tracker = new();

    public string? ResolveRouterExePath()
    {
        var adjacent = Path.Combine(AppContext.BaseDirectory, "AntigravityRouter.exe");
        if (File.Exists(adjacent)) return adjacent;

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var installed = Path.Combine(localAppData, "AntigravityHub", "AntigravityRouter.exe");
        if (File.Exists(installed)) return installed;

        return null;
    }

    public SmartRouterStatus GetRouterStatus()
    {
        var routerExe = ResolveRouterExePath();
        if (routerExe == null)
            return SmartRouterStatus.NotInstalled;

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(CommandSubKey, writable: false);
            var cmd = key?.GetValue(null) as string;
            if (!string.IsNullOrWhiteSpace(cmd)
                && cmd.Contains("AntigravityRouter.exe", StringComparison.OrdinalIgnoreCase))
            {
                return SmartRouterStatus.Active;
            }
            return SmartRouterStatus.InstalledInactive;
        }
        catch
        {
            return SmartRouterStatus.InstalledInactive;
        }
    }

    public (bool ok, string message) ActivateRouter()
    {
        var routerExe = ResolveRouterExePath();
        if (routerExe == null)
            return (false, "未找到 AntigravityRouter.exe，请先确保路由组件位于程序同目录");

        try
        {
            using var root = Registry.CurrentUser.CreateSubKey(ProtocolRootKey, writable: true);
            if (root != null)
            {
                if (root.GetValue(null) == null)
                    root.SetValue(null, "URL:Antigravity Protocol", RegistryValueKind.String);
                if (root.GetValue("URL Protocol") == null)
                    root.SetValue("URL Protocol", string.Empty, RegistryValueKind.String);
            }

            using var cmdKey = Registry.CurrentUser.CreateSubKey(CommandSubKey, writable: true);
            if (cmdKey == null)
                return (false, "写入 HKCU 协议注册表失败");

            var existing = cmdKey.GetValue(null) as string;
            if (!string.IsNullOrWhiteSpace(existing)
                && !existing.Contains("AntigravityRouter.exe", StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrWhiteSpace(SettingsStore.Shared.OfficialProtocolBackupCommand))
            {
                SettingsStore.Shared.OfficialProtocolBackupCommand = existing;
            }

            cmdKey.SetValue(null, $"\"{routerExe}\" \"%1\"", RegistryValueKind.String);
            return (true, "已重新激活智能 OAuth 回调路由");
        }
        catch (Exception ex)
        {
            return (false, $"激活路由失败：{ex.Message}");
        }
    }

    public (bool ok, string message) RestoreOfficialHandler()
    {
        try
        {
            var backup = SettingsStore.Shared.OfficialProtocolBackupCommand;
            string? targetCommand = !string.IsNullOrWhiteSpace(backup) ? backup : null;

            if (targetCommand == null)
            {
                var officialExe = _tracker.ResolvePrimaryAntigravityExe();
                if (!string.IsNullOrEmpty(officialExe))
                    targetCommand = $"\"{officialExe}\" \"%1\"";
            }

            if (targetCommand == null)
                return (false, "未找到官方 Antigravity.exe 默认回调");

            using var cmdKey = Registry.CurrentUser.CreateSubKey(CommandSubKey, writable: true);
            cmdKey?.SetValue(null, targetCommand, RegistryValueKind.String);
            return (true, "已暂时切回官方默认回调");
        }
        catch (Exception ex)
        {
            return (false, $"恢复官方回调失败：{ex.Message}");
        }
    }
}
