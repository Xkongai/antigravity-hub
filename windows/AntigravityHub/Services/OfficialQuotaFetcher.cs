using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AntigravityHub.Models;

namespace AntigravityHub.Services;

/// <summary>
/// Queries the official non-interactive `agy.exe --print "/usage" --output-format json`
/// with zero token consumption and zero terminal popups, guarded by a strict version check.
/// </summary>
public sealed partial class OfficialQuotaFetcher
{
    private static readonly Version MinimumJsonUsageVersion = new(1, 5, 0);

    private readonly string _realHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private readonly object _versionLock = new();
    private string? _cachedVersionBinaryPath;
    private Version? _cachedVersion;
    private DateTimeOffset _cachedVersionAt = DateTimeOffset.MinValue;

    public string? ResolveAgyBinaryPath()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var candidates = new[]
        {
            Path.Combine(localAppData, "agy", "bin", "agy.exe"),
            Path.Combine(_realHome, ".local", "bin", "agy.exe")
        };

        foreach (var c in candidates)
        {
            if (File.Exists(c)) return c;
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var full = Path.Combine(dir.Trim(), "agy.exe");
                if (File.Exists(full)) return full;
            }
            catch
            {
                // Ignore malformed PATH entries
            }
        }
        return null;
    }

    public Version? GetAgyVersion(string agyPath)
    {
        lock (_versionLock)
        {
            if (string.Equals(_cachedVersionBinaryPath, agyPath, StringComparison.OrdinalIgnoreCase)
                && _cachedVersion != null
                && (DateTimeOffset.UtcNow - _cachedVersionAt).TotalMinutes < 5)
            {
                return _cachedVersion;
            }
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = agyPath,
                Arguments = "--version",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            using var proc = Process.Start(psi);
            if (proc == null) return null;
            proc.StandardInput.Close();

            var stdout = proc.StandardOutput.ReadToEnd();
            if (!proc.WaitForExit(5000))
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                return null;
            }

            var match = SemVerRegex().Match(stdout);
            if (match.Success && Version.TryParse(match.Groups[1].Value, out var parsed))
            {
                lock (_versionLock)
                {
                    _cachedVersionBinaryPath = agyPath;
                    _cachedVersion = parsed;
                    _cachedVersionAt = DateTimeOffset.UtcNow;
                }
                return parsed;
            }
        }
        catch
        {
            // Ignore probe failures
        }
        return null;
    }

    public OfficialQuotaSnapshot FetchOfficialQuota(
        string homePath,
        string? appDataPath = null,
        int timeoutSeconds = 20)
    {
        var agyPath = ResolveAgyBinaryPath();
        if (agyPath == null)
        {
            return new OfficialQuotaSnapshot
            {
                Status = OfficialQuotaStatusKind.CliNotFound,
                StatusMessage = "未检测到 agy.exe CLI"
            };
        }

        // Safety guard: older agy (e.g. 1.1.2) treats "/usage" as a normal LLM turn and spends tokens.
        var ver = GetAgyVersion(agyPath);
        if (ver == null || ver < MinimumJsonUsageVersion)
        {
            return new OfficialQuotaSnapshot
            {
                Status = OfficialQuotaStatusKind.CliOutdated,
                StatusMessage = ver != null
                    ? $"agy CLI ({ver}) 版本过旧，请运行 agy update 升级"
                    : "无法校验 agy CLI 版本，请运行 agy update"
            };
        }

        var snap = FetchViaPrintJson(agyPath, homePath, timeoutSeconds);
        if (string.IsNullOrWhiteSpace(snap.AccountEmail))
        {
            snap.AccountEmail = TryReadEmailFromAppStorage(homePath, appDataPath);
        }
        return snap;
    }

    public string? TryReadEmailFromAppStorage(string homePath, string? appDataPath = null)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(appDataPath))
        {
            candidates.Add(Path.Combine(appDataPath, "app_storage.json"));
        }
        if (string.Equals(homePath, _realHome, StringComparison.OrdinalIgnoreCase))
        {
            var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            candidates.Add(Path.Combine(roaming, "Antigravity", "app_storage.json"));
        }
        else
        {
            candidates.Add(Path.Combine(homePath, "AppData", "Roaming", "Antigravity", "app_storage.json"));
        }

        foreach (var path in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (!File.Exists(path)) continue;
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var doc = JsonDocument.Parse(fs);
                if (doc.RootElement.TryGetProperty("agy.onboarding.lastLoginUsername", out var prop)
                    && prop.ValueKind == JsonValueKind.String)
                {
                    var email = prop.GetString()?.Trim();
                    if (!string.IsNullOrEmpty(email) && email.Contains('@'))
                        return email;
                }
            }
            catch
            {
                // Ignore transient file read errors
            }
        }
        return null;
    }

    private OfficialQuotaSnapshot FetchViaPrintJson(string agyPath, string homePath, int timeoutSeconds)
    {
        var printTimeout = Math.Max(10, timeoutSeconds - 2);
        var psi = new ProcessStartInfo
        {
            FileName = agyPath,
            Arguments = $"--print \"/usage\" --output-format json --print-timeout {printTimeout}s",
            WorkingDirectory = Directory.Exists(homePath) ? homePath : _realHome,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        psi.Environment["NO_COLOR"] = "1";
        psi.Environment["HOME"] = homePath;
        psi.Environment["USERPROFILE"] = homePath;
        if (!string.Equals(homePath, _realHome, StringComparison.OrdinalIgnoreCase))
        {
            psi.Environment["APPDATA"] = Path.Combine(homePath, "AppData", "Roaming");
            psi.Environment["LOCALAPPDATA"] = Path.Combine(homePath, "AppData", "Local");
        }

        Process? proc = null;
        try
        {
            proc = Process.Start(psi);
        }
        catch
        {
            return new OfficialQuotaSnapshot
            {
                Status = OfficialQuotaStatusKind.Unavailable,
                StatusMessage = "启动 agy CLI 失败"
            };
        }

        if (proc == null)
        {
            return new OfficialQuotaSnapshot
            {
                Status = OfficialQuotaStatusKind.Unavailable,
                StatusMessage = "启动 agy CLI 失败"
            };
        }

        try
        {
            proc.StandardInput.Close();

            var outBuilder = new StringBuilder();
            var errBuilder = new StringBuilder();
            var authRequired = false;
            var authLock = new object();
            using var authEvent = new ManualResetEventSlim(false);

            proc.OutputDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                lock (authLock)
                {
                    outBuilder.AppendLine(e.Data);
                    if (ContainsAuthPrompt(e.Data))
                    {
                        authRequired = true;
                        authEvent.Set();
                    }
                }
            };

            proc.ErrorDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                lock (authLock)
                {
                    errBuilder.AppendLine(e.Data);
                    if (ContainsAuthPrompt(e.Data))
                    {
                        authRequired = true;
                        authEvent.Set();
                    }
                }
            };

            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
            while (DateTime.UtcNow < deadline)
            {
                if (authEvent.IsSet) break;
                if (proc.WaitForExit(120))
                {
                    // Ensure async output buffers finish draining
                    proc.WaitForExit();
                    break;
                }
            }

            if (authRequired)
            {
                TryKillTree(proc);
                return new OfficialQuotaSnapshot
                {
                    Status = OfficialQuotaStatusKind.NeedsLogin,
                    FetchedAt = DateTimeOffset.UtcNow
                };
            }

            if (!proc.HasExited)
            {
                TryKillTree(proc);
                return new OfficialQuotaSnapshot
                {
                    Status = OfficialQuotaStatusKind.Unavailable,
                    StatusMessage = "官方额度同步中，正在自动重试...",
                    FetchedAt = DateTimeOffset.UtcNow
                };
            }

            string outText;
            string errText;
            lock (authLock)
            {
                outText = outBuilder.ToString();
                errText = errBuilder.ToString();
            }

            return ParsePrintJsonOutput(outText, errText);
        }
        finally
        {
            proc.Dispose();
        }
    }

    private static bool ContainsAuthPrompt(string line) =>
        line.Contains("Authentication required", StringComparison.OrdinalIgnoreCase)
        || line.Contains("accounts.google.com/o/oauth2", StringComparison.OrdinalIgnoreCase)
        || line.Contains("not signed in", StringComparison.OrdinalIgnoreCase)
        || line.Contains("unauthenticated", StringComparison.OrdinalIgnoreCase);

    private static void TryKillTree(Process proc)
    {
        try
        {
            if (!proc.HasExited) proc.Kill(entireProcessTree: true);
        }
        catch
        {
            // Process may have already exited
        }
    }

    internal OfficialQuotaSnapshot ParsePrintJsonOutput(string stdout, string stderr)
    {
        var snap = new OfficialQuotaSnapshot
        {
            FetchedAt = DateTimeOffset.UtcNow
        };

        AgyPrintResponse? decoded = null;
        var lines = stdout.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        for (var i = lines.Length - 1; i >= 0; i--)
        {
            var trimmed = lines[i].Trim();
            if (!trimmed.StartsWith('{') || !trimmed.EndsWith('}')) continue;
            try
            {
                var candidate = JsonSerializer.Deserialize<AgyPrintResponse>(trimmed);
                if (candidate?.Command?.Data?.Groups != null || candidate?.Status != null)
                {
                    decoded = candidate;
                    break;
                }
            }
            catch
            {
                // Try previous line
            }
        }

        if (decoded == null)
        {
            var firstBrace = stdout.IndexOf('{');
            var lastBrace = stdout.LastIndexOf('}');
            if (firstBrace >= 0 && lastBrace > firstBrace)
            {
                var sub = stdout[firstBrace..(lastBrace + 1)];
                try
                {
                    decoded = JsonSerializer.Deserialize<AgyPrintResponse>(sub);
                }
                catch
                {
                    // Ignore
                }
            }
        }

        if (decoded == null)
        {
            var combined = (stdout + "\n" + stderr).ToLowerInvariant();
            if (combined.Contains("authentication required")
                || combined.Contains("unauthenticated")
                || combined.Contains("not signed in"))
            {
                snap.Status = OfficialQuotaStatusKind.NeedsLogin;
            }
            else
            {
                snap.Status = OfficialQuotaStatusKind.Unavailable;
                snap.StatusMessage = "官方额度同步中，正在自动重试...";
            }
            return snap;
        }

        // Guard against unexpected conversational turn
        if (decoded.NumTurns is > 0 && decoded.Command?.Data?.Groups == null)
        {
            snap.Status = OfficialQuotaStatusKind.Unavailable;
            snap.StatusMessage = "当前 CLI 暂不支持零消耗 /usage 接口";
            return snap;
        }

        if (decoded.Command?.Data?.Groups != null)
        {
            foreach (var group in decoded.Command.Data.Groups)
            {
                var gName = (group.Name ?? string.Empty).ToLowerInvariant();
                var isGeminiGroup = gName.Contains("gemini");
                var isClaudeGroup = gName.Contains("claude") || gName.Contains("gpt");

                foreach (var b in group.Buckets ?? [])
                {
                    if (b.RemainingFraction is not double frac) continue;
                    var pct = Math.Clamp(frac * 100.0, 0.0, 100.0);
                    var reset = FormatResetCountdown(b.ResetTime, b.Description, pct);
                    var bucket = new QuotaBucket(pct, reset);

                    var win = (b.Window ?? string.Empty).ToLowerInvariant();
                    var bid = (b.Id ?? string.Empty).ToLowerInvariant();
                    var bname = (b.Name ?? string.Empty).ToLowerInvariant();
                    var isWeekly = win == "weekly" || bid.Contains("weekly") || bname.Contains("weekly");
                    var isFiveHour = win == "5h" || bid.Contains("5h") || bname.Contains("five hour");

                    if (isGeminiGroup || bid.StartsWith("gemini", StringComparison.Ordinal))
                    {
                        if (isWeekly) snap.GeminiWeekly = bucket;
                        else if (isFiveHour) snap.Gemini5h = bucket;
                    }
                    else if (isClaudeGroup || bid.StartsWith("3p", StringComparison.Ordinal) || bid.Contains("claude"))
                    {
                        if (isWeekly) snap.ClaudeGptWeekly = bucket;
                        else if (isFiveHour) snap.ClaudeGpt5h = bucket;
                    }
                }
            }
        }

        if (snap.Gemini5h != null || snap.GeminiWeekly != null || snap.ClaudeGptWeekly != null || snap.ClaudeGpt5h != null)
        {
            snap.Status = OfficialQuotaStatusKind.Loaded;
        }
        else if (!string.IsNullOrEmpty(decoded.Error)
                 && (decoded.Error.Contains("auth", StringComparison.OrdinalIgnoreCase)
                     || decoded.Error.Contains("sign in", StringComparison.OrdinalIgnoreCase)
                     || decoded.Error.Contains("unauthenticated", StringComparison.OrdinalIgnoreCase)))
        {
            snap.Status = OfficialQuotaStatusKind.NeedsLogin;
        }
        else
        {
            snap.Status = OfficialQuotaStatusKind.Unavailable;
            snap.StatusMessage = "官方额度同步中，正在自动重试...";
        }
        return snap;
    }

    private static string FormatResetCountdown(string? isoTime, string? description, double pct)
    {
        if (pct >= 99.95)
            return "随时可用";

        var raw = isoTime?.Trim();
        if (!string.IsNullOrEmpty(raw))
        {
            if (raw.StartsWith("1970-", StringComparison.Ordinal) || raw.StartsWith("0001-", StringComparison.Ordinal))
                return "随时可用";

            if (DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dt))
            {
                var remaining = (dt - DateTimeOffset.UtcNow).TotalSeconds;
                if (remaining <= 30)
                    return "即将重置";

                var totalMinutes = (int)Math.Ceiling(remaining / 60.0);
                var days = totalMinutes / (24 * 60);
                var hours = totalMinutes % (24 * 60) / 60;
                var mins = totalMinutes % 60;

                if (days > 0)
                    return hours > 0 ? $"{days}d {hours}h后重置" : $"{days}d后重置";
                if (hours > 0)
                    return mins > 0 ? $"{hours}h {mins}m后重置" : $"{hours}h后重置";
                return $"{Math.Max(1, mins)}m后重置";
            }
        }

        if (!string.IsNullOrWhiteSpace(description))
        {
            var m = RefreshInRegex().Match(description);
            if (m.Success)
            {
                var normalized = m.Groups[1].Value
                    .Replace("days", "d", StringComparison.OrdinalIgnoreCase)
                    .Replace("day", "d", StringComparison.OrdinalIgnoreCase)
                    .Replace("hours", "h", StringComparison.OrdinalIgnoreCase)
                    .Replace("hour", "h", StringComparison.OrdinalIgnoreCase)
                    .Replace("minutes", "m", StringComparison.OrdinalIgnoreCase)
                    .Replace("minute", "m", StringComparison.OrdinalIgnoreCase)
                    .Replace(",", "", StringComparison.Ordinal);
                normalized = MultiSpaceRegex().Replace(normalized, " ").Trim();
                return Formatters.TranslateResetText(normalized);
            }
        }
        return "同步中";
    }

    [GeneratedRegex(@"(\d+\.\d+\.\d+)")]
    private static partial Regex SemVerRegex();

    [GeneratedRegex(@"refresh in\s+([0-9a-zA-Z, ]+?)(?:\.|$)", RegexOptions.IgnoreCase)]
    private static partial Regex RefreshInRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiSpaceRegex();

    private sealed class AgyPrintResponse
    {
        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("error")]
        public string? Error { get; set; }

        [JsonPropertyName("num_turns")]
        public int? NumTurns { get; set; }

        [JsonPropertyName("command")]
        public AgyPrintCommand? Command { get; set; }
    }

    private sealed class AgyPrintCommand
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("data")]
        public AgyUsageData? Data { get; set; }
    }

    private sealed class AgyUsageData
    {
        [JsonPropertyName("groups")]
        public List<AgyUsageGroup>? Groups { get; set; }
    }

    private sealed class AgyUsageGroup
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("buckets")]
        public List<AgyUsageBucket>? Buckets { get; set; }
    }

    private sealed class AgyUsageBucket
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("window")]
        public string? Window { get; set; }

        [JsonPropertyName("remaining_fraction")]
        public double? RemainingFraction { get; set; }

        [JsonPropertyName("reset_time")]
        public string? ResetTime { get; set; }
    }
}
