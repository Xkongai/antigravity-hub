using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AntigravityHub.Models;

namespace AntigravityHub.Services;

public sealed record SandboxCreationResult(bool Success, string? FullAppName, string? ErrorMessage);

public sealed partial class SandboxManager
{
    public const string SandboxSshIsolationEnvValue = "127.0.0.1 1234 127.0.0.1 22";

    private readonly string _realHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private readonly ProcessTracker _tracker = new();

    public SandboxCreationResult CreateIsolatedInstance(
        string rawName,
        bool createShortcuts,
        IReadOnlyList<AntigravityInstanceState> existingInstances)
    {
        var cleaned = rawName.Trim();
        foreach (var ch in Path.GetInvalidFileNameChars())
            cleaned = cleaned.Replace(ch.ToString(), string.Empty);

        if (string.IsNullOrWhiteSpace(cleaned))
            return new SandboxCreationResult(false, null, "请输入新客户端名称，例如 Work 或 Pro 3");

        var fullAppName = cleaned.StartsWith("antigravity", StringComparison.OrdinalIgnoreCase)
            ? cleaned
            : $"Antigravity {cleaned}";

        if (existingInstances.Any(i => string.Equals(i.AppDisplayName, fullAppName, StringComparison.OrdinalIgnoreCase)))
            return new SandboxCreationResult(false, null, $"{fullAppName} 已存在，请换一个名称");

        var primaryExe = _tracker.ResolvePrimaryAntigravityExe();
        if (string.IsNullOrEmpty(primaryExe) || !File.Exists(primaryExe))
            return new SandboxCreationResult(false, null, "未找到官方 Antigravity.exe 主程序");

        var suffixRaw = cleaned.StartsWith("antigravity", StringComparison.OrdinalIgnoreCase)
            ? cleaned["antigravity".Length..].Trim()
            : cleaned;

        var asciiBuilder = new StringBuilder();
        foreach (var ch in suffixRaw.ToLowerInvariant())
        {
            if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9')) asciiBuilder.Append(ch);
            else if (ch is ' ' or '-' or '_') asciiBuilder.Append('-');
        }
        var baseSlug = MultiHyphenRegex().Replace(asciiBuilder.ToString(), "-").Trim('-');
        if (string.IsNullOrEmpty(baseSlug)) baseSlug = "account";

        var existingIds = existingInstances.Select(i => i.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var slug = baseSlug;
        var counter = 2;
        while (existingIds.Contains(slug) || Directory.Exists(Path.Combine(_realHome, $".antigravity-{slug}-home")))
        {
            slug = $"{baseSlug}{counter}";
            counter++;
        }

        var sandboxHome = Path.Combine(_realHome, $".antigravity-{slug}-home");
        var appDataRoaming = Path.Combine(sandboxHome, "AppData", "Roaming", "Antigravity");
        var appDataLocal = Path.Combine(sandboxHome, "AppData", "Local", "Antigravity");
        var geminiDir = Path.Combine(sandboxHome, ".gemini", "antigravity");
        var geminiConfigDir = Path.Combine(sandboxHome, ".gemini", "config");

        try
        {
            Directory.CreateDirectory(appDataRoaming);
            Directory.CreateDirectory(appDataLocal);
            Directory.CreateDirectory(geminiDir);
            Directory.CreateDirectory(geminiConfigDir);

            var launchCmdPath = Path.Combine(sandboxHome, "launch.cmd");
            var launchVbsPath = Path.Combine(sandboxHome, "launch.vbs");

            var cmdContent =
                "@echo off\r\n" +
                "chcp 65001 >nul 2>&1\r\n" +
                "set \"AHUB_REAL_LOCALAPPDATA=%LOCALAPPDATA%\"\r\n" +
                "if exist \"%AHUB_REAL_LOCALAPPDATA%\\AntigravityHub\\AntigravityHub.exe\" start \"\" \"%AHUB_REAL_LOCALAPPDATA%\\AntigravityHub\\AntigravityHub.exe\" --launched-from-sandbox\r\n" +
                "set \"SANDBOX_HOME=%~dp0\"\r\n" +
                "if \"%SANDBOX_HOME:~-1%\"==\"\\\" set \"SANDBOX_HOME=%SANDBOX_HOME:~0,-1%\"\r\n" +
                "set \"USERPROFILE=%SANDBOX_HOME%\"\r\n" +
                "set \"HOME=%SANDBOX_HOME%\"\r\n" +
                "set \"APPDATA=%SANDBOX_HOME%\\AppData\\Roaming\"\r\n" +
                "set \"LOCALAPPDATA=%SANDBOX_HOME%\\AppData\\Local\"\r\n" +
                $"set \"SSH_CONNECTION={SandboxSshIsolationEnvValue}\"\r\n" +
                $"start \"\" \"{primaryExe}\" --user-data-dir=\"%SANDBOX_HOME%\\AppData\\Roaming\\Antigravity\" %*\r\n";

            File.WriteAllText(launchCmdPath, cmdContent, new UTF8Encoding(false));

            var vbsSafeCmd = launchCmdPath.Replace("\"", "\"\"");
            var vbsContent =
                $"CreateObject(\"WScript.Shell\").Run \"\"\"{vbsSafeCmd}\"\"\", 0, False\r\n";
            File.WriteAllText(launchVbsPath, vbsContent, new UTF8Encoding(false));

            var desktopShortcut = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                $"{fullAppName}.lnk");
            var startMenuDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                "Programs",
                "Antigravity Hub");
            var startMenuShortcut = Path.Combine(startMenuDir, $"{fullAppName}.lnk");

            if (createShortcuts)
            {
                Directory.CreateDirectory(startMenuDir);
                CreateWScriptShortcut(desktopShortcut, launchVbsPath, primaryExe, fullAppName);
                CreateWScriptShortcut(startMenuShortcut, launchVbsPath, primaryExe, fullAppName);
            }

            var meta = new SandboxMeta
            {
                AppDisplayName = fullAppName,
                Slug = slug,
                LauncherPath = launchVbsPath,
                DesktopShortcutPath = createShortcuts ? desktopShortcut : null,
                StartMenuShortcutPath = createShortcuts ? startMenuShortcut : null
            };
            var metaJson = JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(Path.Combine(sandboxHome, ".antigravity-hub-meta.json"), metaJson, new UTF8Encoding(false));

            return new SandboxCreationResult(true, fullAppName, null);
        }
        catch (Exception ex)
        {
            return new SandboxCreationResult(false, null, ex.Message);
        }
    }

    public bool RemoveSandboxInstance(AntigravityInstanceState inst, bool purgeData)
    {
        if (inst.Id == "primary" || inst.IsRunning)
            return false;

        try
        {
            var metaPath = Path.Combine(inst.HomePath, ".antigravity-hub-meta.json");
            if (File.Exists(metaPath))
            {
                try
                {
                    var meta = JsonSerializer.Deserialize<SandboxMeta>(File.ReadAllText(metaPath));
                    if (!string.IsNullOrEmpty(meta?.DesktopShortcutPath) && File.Exists(meta.DesktopShortcutPath))
                        File.Delete(meta.DesktopShortcutPath);
                    if (!string.IsNullOrEmpty(meta?.StartMenuShortcutPath) && File.Exists(meta.StartMenuShortcutPath))
                        File.Delete(meta.StartMenuShortcutPath);
                }
                catch
                {
                    // Ignore metadata parse errors
                }
            }

            var desktopFallback = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                $"{inst.AppDisplayName}.lnk");
            var startFallback = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                "Programs",
                "Antigravity Hub",
                $"{inst.AppDisplayName}.lnk");

            if (File.Exists(desktopFallback)) File.Delete(desktopFallback);
            if (File.Exists(startFallback)) File.Delete(startFallback);

            var launchCmd = Path.Combine(inst.HomePath, "launch.cmd");
            var launchVbs = Path.Combine(inst.HomePath, "launch.vbs");
            if (File.Exists(launchCmd)) File.Delete(launchCmd);
            if (File.Exists(launchVbs)) File.Delete(launchVbs);
            if (File.Exists(metaPath)) File.Delete(metaPath);

            if (purgeData)
            {
                // Safety guard: strictly allow deleting direct child matching .antigravity-*-home
                var dirName = Path.GetFileName(inst.HomePath);
                var parent = Path.GetDirectoryName(inst.HomePath);
                if (string.Equals(parent, _realHome, StringComparison.OrdinalIgnoreCase)
                    && SandboxFolderRegex().IsMatch(dirName)
                    && Directory.Exists(inst.HomePath))
                {
                    Directory.Delete(inst.HomePath, recursive: true);
                }
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public int CountSkills(string homePath)
    {
        var skillsDir = Path.Combine(homePath, ".gemini", "config", "skills");
        if (!Directory.Exists(skillsDir)) return 0;
        try
        {
            return Directory.EnumerateFileSystemEntries(skillsDir)
                .Count(p => !Path.GetFileName(p).StartsWith('.'));
        }
        catch
        {
            return 0;
        }
    }

    public int CountMcpServers(string homePath)
    {
        var mcpFile = Path.Combine(homePath, ".gemini", "config", "mcp_config.json");
        if (!File.Exists(mcpFile)) return 0;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(mcpFile));
            if (doc.RootElement.TryGetProperty("mcpServers", out var servers)
                && servers.ValueKind == JsonValueKind.Object)
            {
                return servers.EnumerateObject().Count();
            }
        }
        catch
        {
            // Ignore malformed mcp_config.json
        }
        return 0;
    }

    public (bool ok, int syncedCount, string message) SyncSkillsFromPrimaryToSandboxes(
        IEnumerable<AntigravityInstanceState> instances)
    {
        var primarySkills = Path.Combine(_realHome, ".gemini", "config", "skills");
        if (!Directory.Exists(primarySkills))
            return (false, 0, "主实例未找到 skills 目录");

        var syncedTargets = 0;
        foreach (var inst in instances.Where(i => i.Id != "primary"))
        {
            var targetSkills = Path.Combine(inst.HomePath, ".gemini", "config", "skills");
            try
            {
                Directory.CreateDirectory(targetSkills);
                foreach (var srcEntry in Directory.EnumerateFileSystemEntries(primarySkills))
                {
                    var name = Path.GetFileName(srcEntry);
                    if (string.IsNullOrEmpty(name) || name.StartsWith('.')) continue;

                    var dstEntry = Path.Combine(targetSkills, name);
                    if (Directory.Exists(dstEntry) || File.Exists(dstEntry)) continue;

                    if (Directory.Exists(srcEntry))
                    {
                        if (!TryCreateJunction(dstEntry, srcEntry))
                            CopyDirectoryRecursive(srcEntry, dstEntry);
                    }
                    else if (File.Exists(srcEntry))
                    {
                        File.Copy(srcEntry, dstEntry, overwrite: false);
                    }
                }
                syncedTargets++;
            }
            catch
            {
                // Skip failing target
            }
        }

        return (true, syncedTargets, $"已安全同步 Skills 至 {syncedTargets} 个隔离沙盒");
    }

    public (bool ok, int syncedCount, string message) SyncMcpConfigFromPrimaryToSandboxes(
        IEnumerable<AntigravityInstanceState> instances)
    {
        var primaryMcp = Path.Combine(_realHome, ".gemini", "config", "mcp_config.json");
        if (!File.Exists(primaryMcp))
            return (false, 0, "主实例未找到有效的 mcp_config.json");

        byte[] data;
        try
        {
            data = File.ReadAllBytes(primaryMcp);
            if (data.Length == 0)
                return (false, 0, "主实例未找到有效的 mcp_config.json");
        }
        catch
        {
            return (false, 0, "读取主实例 mcp_config.json 失败");
        }

        var syncedTargets = 0;
        foreach (var inst in instances.Where(i => i.Id != "primary"))
        {
            var configDir = Path.Combine(inst.HomePath, ".gemini", "config");
            var targetMcp = Path.Combine(configDir, "mcp_config.json");
            try
            {
                Directory.CreateDirectory(configDir);
                if (File.Exists(targetMcp) && new FileInfo(targetMcp).Length > 0)
                {
                    File.Copy(targetMcp, targetMcp + ".bak", overwrite: true);
                }
                File.WriteAllBytes(targetMcp, data);
                syncedTargets++;
            }
            catch
            {
                // Skip failing target
            }
        }

        return (true, syncedTargets, $"已安全同步 MCP 配置至 {syncedTargets} 个隔离沙盒（原配置已自动备份）");
    }

    private static bool TryCreateJunction(string dstDir, string srcDir)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c mklink /J \"{dstDir}\" \"{srcDir}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            p.WaitForExit(4000);
            return p.ExitCode == 0 && Directory.Exists(dstDir);
        }
        catch
        {
            return false;
        }
    }

    private static void CopyDirectoryRecursive(string srcDir, string dstDir)
    {
        Directory.CreateDirectory(dstDir);
        foreach (var file in Directory.EnumerateFiles(srcDir))
        {
            File.Copy(file, Path.Combine(dstDir, Path.GetFileName(file)), overwrite: true);
        }
        foreach (var sub in Directory.EnumerateDirectories(srcDir))
        {
            CopyDirectoryRecursive(sub, Path.Combine(dstDir, Path.GetFileName(sub)));
        }
    }

    private static void CreateWScriptShortcut(string shortcutPath, string vbsPath, string iconExePath, string description)
    {
        var wscriptExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "wscript.exe");
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -Command \"" +
                        "$ws = New-Object -ComObject WScript.Shell; " +
                        "$s = $ws.CreateShortcut($env:AHUB_LNK_PATH); " +
                        "$s.TargetPath = $env:AHUB_LNK_TARGET; " +
                        "$s.Arguments = $env:AHUB_LNK_ARGS; " +
                        "$s.WorkingDirectory = $env:AHUB_LNK_WORKDIR; " +
                        "$s.IconLocation = $env:AHUB_LNK_ICON; " +
                        "$s.Description = $env:AHUB_LNK_DESC; " +
                        "$s.Save()\"",
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.Environment["AHUB_LNK_PATH"] = shortcutPath;
        psi.Environment["AHUB_LNK_TARGET"] = wscriptExe;
        psi.Environment["AHUB_LNK_ARGS"] = $"//B \"{vbsPath}\"";
        psi.Environment["AHUB_LNK_WORKDIR"] = Path.GetDirectoryName(vbsPath) ?? string.Empty;
        psi.Environment["AHUB_LNK_ICON"] = $"{iconExePath},0";
        psi.Environment["AHUB_LNK_DESC"] = description;

        using var proc = Process.Start(psi);
        proc?.WaitForExit(6000);
    }

    internal static string UpgradeSandboxLauncherContent(string text)
    {
        const string triggerBlock =
            "set \"AHUB_REAL_LOCALAPPDATA=%LOCALAPPDATA%\"\r\n" +
            "if exist \"%AHUB_REAL_LOCALAPPDATA%\\AntigravityHub\\AntigravityHub.exe\" start \"\" \"%AHUB_REAL_LOCALAPPDATA%\\AntigravityHub\\AntigravityHub.exe\" --launched-from-sandbox\r\n";

        var updated = text;
        if (!updated.Contains("--launched-from-sandbox", StringComparison.OrdinalIgnoreCase))
        {
            const string chcpMarker = "chcp 65001 >nul 2>&1\r\n";
            const string chcpMarkerLf = "chcp 65001 >nul 2>&1\n";
            if (updated.Contains(chcpMarker, StringComparison.Ordinal))
                updated = updated.Replace(chcpMarker, chcpMarker + triggerBlock, StringComparison.Ordinal);
            else if (updated.Contains(chcpMarkerLf, StringComparison.Ordinal))
                updated = updated.Replace(chcpMarkerLf, chcpMarkerLf + triggerBlock, StringComparison.Ordinal);
            else if (updated.StartsWith("@echo off\r\n", StringComparison.OrdinalIgnoreCase))
                updated = "@echo off\r\n" + triggerBlock + updated["@echo off\r\n".Length..];
            else if (updated.StartsWith("@echo off\n", StringComparison.OrdinalIgnoreCase))
                updated = "@echo off\n" + triggerBlock + updated["@echo off\n".Length..];
            else
                updated = triggerBlock + updated;
        }

        if (!updated.Contains("SSH_CONNECTION", StringComparison.OrdinalIgnoreCase))
        {
            const string sshLine = $"set \"SSH_CONNECTION={SandboxSshIsolationEnvValue}\"\r\n";
            const string localAppDataCrLf = "set \"LOCALAPPDATA=%SANDBOX_HOME%\\AppData\\Local\"\r\n";
            const string localAppDataLf = "set \"LOCALAPPDATA=%SANDBOX_HOME%\\AppData\\Local\"\n";

            if (updated.Contains(localAppDataCrLf, StringComparison.Ordinal))
            {
                updated = updated.Replace(localAppDataCrLf, localAppDataCrLf + sshLine, StringComparison.Ordinal);
            }
            else if (updated.Contains(localAppDataLf, StringComparison.Ordinal))
            {
                updated = updated.Replace(localAppDataLf, localAppDataLf + sshLine, StringComparison.Ordinal);
            }
            else
            {
                var startIdx = updated.IndexOf("\r\nstart \"\"", StringComparison.OrdinalIgnoreCase);
                if (startIdx >= 0)
                {
                    updated = updated.Insert(startIdx + 2, sshLine);
                }
                else
                {
                    startIdx = updated.IndexOf("\nstart \"\"", StringComparison.OrdinalIgnoreCase);
                    if (startIdx >= 0)
                        updated = updated.Insert(startIdx + 1, sshLine);
                    else if (updated.StartsWith("start \"\"", StringComparison.OrdinalIgnoreCase))
                        updated = sshLine + updated;
                    else
                        updated += (updated.EndsWith('\n') ? string.Empty : "\r\n") + sshLine;
                }
            }
        }

        return updated;
    }

    public static void EnsureExistingSandboxLaunchersTriggerHub()
    {
        try
        {
            var realHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (var dir in Directory.EnumerateDirectories(realHome, ".antigravity-*-home"))
            {
                var launchCmd = Path.Combine(dir, "launch.cmd");
                if (!File.Exists(launchCmd)) continue;
                var text = File.ReadAllText(launchCmd);
                var hadSshIsolation = text.Contains("SSH_CONNECTION", StringComparison.OrdinalIgnoreCase);

                var updated = UpgradeSandboxLauncherContent(text);
                if (!string.Equals(updated, text, StringComparison.Ordinal))
                {
                    File.WriteAllText(launchCmd, updated, new UTF8Encoding(false));
                }

                if (!hadSshIsolation)
                {
                    CleanLeakedPrimaryAuthState(dir, realHome);
                }
            }
        }
        catch
        {
            // Best-effort upgrade of existing sandbox launchers
        }
    }

    private static void CleanLeakedPrimaryAuthState(string sandboxDir, string realHome)
    {
        try
        {
            var primaryRoaming = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Antigravity");
            if (!Directory.Exists(primaryRoaming))
            {
                primaryRoaming = Path.Combine(realHome, "AppData", "Roaming", "Antigravity");
            }

            var sandboxRoaming = Path.Combine(sandboxDir, "AppData", "Roaming", "Antigravity");
            var primaryScopePath = Path.Combine(primaryRoaming, "credential-user-scope");
            var sandboxScopePath = Path.Combine(sandboxRoaming, "credential-user-scope");

            if (!File.Exists(primaryScopePath) || !File.Exists(sandboxScopePath))
                return;

            var primaryScope = File.ReadAllText(primaryScopePath).Trim();
            var sandboxScope = File.ReadAllText(sandboxScopePath).Trim();
            if (string.IsNullOrEmpty(primaryScope)
                || !string.Equals(primaryScope, sandboxScope, StringComparison.Ordinal))
            {
                return;
            }

            File.Delete(sandboxScopePath);

            var primaryAppStoragePath = Path.Combine(primaryRoaming, "app_storage.json");
            var sandboxAppStoragePath = Path.Combine(sandboxRoaming, "app_storage.json");
            if (!File.Exists(primaryAppStoragePath) || !File.Exists(sandboxAppStoragePath))
                return;

            string? primaryEmail = null;
            using (var pDoc = JsonDocument.Parse(File.ReadAllText(primaryAppStoragePath)))
            {
                if (pDoc.RootElement.TryGetProperty("agy.onboarding.lastLoginUsername", out var prop)
                    && prop.ValueKind == JsonValueKind.String)
                {
                    primaryEmail = prop.GetString()?.Trim();
                }
            }

            if (string.IsNullOrWhiteSpace(primaryEmail))
                return;

            var node = JsonNode.Parse(File.ReadAllText(sandboxAppStoragePath)) as JsonObject;
            if (node == null) return;

            var sandboxEmail = node["agy.onboarding.lastLoginUsername"]?.GetValue<string>()?.Trim();
            if (string.Equals(sandboxEmail, primaryEmail, StringComparison.OrdinalIgnoreCase))
            {
                node.Remove("agy.onboarding.lastLoginUsername");
                node.Remove("agy.onboarding.lastLoginIsGcpTos");
                var updatedJson = node.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(sandboxAppStoragePath, updatedJson, new UTF8Encoding(false));
            }
        }
        catch
        {
            // Ignore transient lock or malformed JSON during cleanup
        }
    }

    private sealed class SandboxMeta
    {
        public string? AppDisplayName { get; set; }
        public string? Slug { get; set; }
        public string? LauncherPath { get; set; }
        public string? DesktopShortcutPath { get; set; }
        public string? StartMenuShortcutPath { get; set; }
    }

    [GeneratedRegex(@"-+")]
    private static partial Regex MultiHyphenRegex();

    [GeneratedRegex(@"^\.antigravity-[a-z0-9-]+-home$", RegexOptions.IgnoreCase)]
    private static partial Regex SandboxFolderRegex();
}
