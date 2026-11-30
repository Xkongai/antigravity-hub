using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AntigravityHub.Models;

namespace AntigravityHub.Services;

public sealed record RecentConversationSummary(
    string Id,
    string InstanceId,
    string InstanceName,
    string HomePath,
    string ConversationId,
    string BrainDirPath,
    string TranscriptPath,
    DateTimeOffset LastModified,
    string PreviewTitle)
{
    public string DisplayLabel => $"[{InstanceName}] {RelativeAge(LastModified)} · {PreviewTitle}";

    private static string RelativeAge(DateTimeOffset date)
    {
        var sec = (int)Math.Max(0, (DateTimeOffset.UtcNow - date).TotalSeconds);
        if (sec < 90) return "刚刚";
        if (sec < 3600) return $"{sec / 60}分钟前";
        if (sec < 86400) return $"{sec / 3600}小时前";
        return $"{sec / 86400}天前";
    }
}

public sealed record ZeroQuotaHandoverResult(
    string HandoverFilePath,
    string PastePrompt,
    int UserTurnsExtracted,
    int EditedFilesCount);

/// <summary>
/// Zero-quota lossless handover extractor.
/// Reads local transcript.jsonl + markdown artifacts + git status directly from disk
/// with zero tokens spent and writes a persistent handover snapshot + paste-ready prompt.
/// </summary>
public sealed partial class HandoverExtractor
{
    private static readonly HashSet<string> EditTools = new(StringComparer.Ordinal)
    {
        "edit_file", "write_file", "replace_file_content",
        "multi_replace_file_content", "write_to_file"
    };

    private readonly string _realHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public List<RecentConversationSummary> DiscoverRecentConversations(
        IEnumerable<AntigravityInstanceState> instances,
        int limit = 8)
    {
        var candidates = new List<(AntigravityInstanceState inst, string convId, string brainDir, string transcript, DateTimeOffset mtime)>();

        foreach (var inst in instances)
        {
            var brainRoot = Path.Combine(inst.HomePath, ".gemini", "antigravity", "brain");
            if (!Directory.Exists(brainRoot)) continue;

            try
            {
                foreach (var brainDir in Directory.EnumerateDirectories(brainRoot))
                {
                    var dirName = Path.GetFileName(brainDir);
                    if (string.IsNullOrEmpty(dirName) || dirName.StartsWith('.') || dirName == "tempmediaStorage")
                        continue;

                    var transcript = Path.Combine(brainDir, ".system_generated", "logs", "transcript.jsonl");
                    if (!File.Exists(transcript)) continue;

                    var mtime = new DateTimeOffset(File.GetLastWriteTimeUtc(transcript), TimeSpan.Zero);
                    candidates.Add((inst, dirName, brainDir, transcript, mtime));
                }
            }
            catch
            {
                // Ignore directory errors
            }
        }

        return candidates
            .OrderByDescending(c => c.mtime)
            .Take(limit)
            .Select(c =>
            {
                var preview = ExtractLatestUserPreview(c.transcript) ?? $"会话 {c.convId[..Math.Min(8, c.convId.Length)]}";
                return new RecentConversationSummary(
                    $"{c.inst.Id}:{c.convId}",
                    c.inst.Id,
                    c.inst.AppDisplayName,
                    c.inst.HomePath,
                    c.convId,
                    c.brainDir,
                    c.transcript,
                    c.mtime,
                    preview);
            })
            .ToList();
    }

    public ZeroQuotaHandoverResult? GenerateZeroQuotaHandover(RecentConversationSummary conv)
    {
        string content;
        try
        {
            using var fs = new FileStream(conv.TranscriptPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            content = sr.ReadToEnd();
        }
        catch
        {
            return null;
        }

        var userRequests = new List<string>();
        var assistantReplies = new List<string>();
        var editedFilesOrdered = new List<string>();
        var editedFilesSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var allTouchedPaths = new List<string>();

        foreach (var rawLine in content.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                using var doc = JsonDocument.Parse(rawLine);
                var root = doc.RootElement;
                if (!root.TryGetProperty("type", out var typeProp) || typeProp.ValueKind != JsonValueKind.String)
                    continue;

                var type = typeProp.GetString();
                if (type == "USER_INPUT")
                {
                    var source = root.TryGetProperty("source", out var srcProp) && srcProp.ValueKind == JsonValueKind.String
                        ? srcProp.GetString() ?? string.Empty
                        : string.Empty;

                    if ((source == "USER_EXPLICIT" || string.IsNullOrEmpty(source))
                        && root.TryGetProperty("content", out var contentProp)
                        && contentProp.ValueKind == JsonValueKind.String)
                    {
                        var clean = CleanUserPrompt(contentProp.GetString() ?? string.Empty);
                        if (!string.IsNullOrEmpty(clean))
                            userRequests.Add(clean);
                    }
                }
                else if (type == "PLANNER_RESPONSE")
                {
                    if (root.TryGetProperty("content", out var contentProp) && contentProp.ValueKind == JsonValueKind.String)
                    {
                        var trimmed = (contentProp.GetString() ?? string.Empty).Trim();
                        if (trimmed.Length >= 8)
                            assistantReplies.Add(trimmed);
                    }

                    if (root.TryGetProperty("tool_calls", out var toolsProp) && toolsProp.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var tc in toolsProp.EnumerateArray())
                        {
                            var name = tc.TryGetProperty("name", out var nProp) && nProp.ValueKind == JsonValueKind.String
                                ? nProp.GetString() ?? string.Empty
                                : string.Empty;

                            if (!tc.TryGetProperty("args", out var argsProp) || argsProp.ValueKind != JsonValueKind.Object)
                                continue;

                            var candidatePath = TryGetString(argsProp, "Path")
                                ?? TryGetString(argsProp, "TargetFile")
                                ?? TryGetString(argsProp, "AbsolutePath")
                                ?? TryGetString(argsProp, "path");

                            if (!string.IsNullOrWhiteSpace(candidatePath)
                                && Path.IsPathRooted(candidatePath)
                                && !IsInternalArtifactPath(candidatePath))
                            {
                                allTouchedPaths.Add(candidatePath);
                                if (EditTools.Contains(name))
                                {
                                    if (!editedFilesSet.Add(candidatePath))
                                    {
                                        editedFilesOrdered.RemoveAll(x => string.Equals(x, candidatePath, StringComparison.OrdinalIgnoreCase));
                                    }
                                    editedFilesOrdered.Add(candidatePath);
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Skip malformed transcript line
            }
        }

        var recentUsers = userRequests.TakeLast(6).ToList();
        var recentReplies = assistantReplies.TakeLast(2).ToList();
        var recentEditedFiles = editedFilesOrdered.TakeLast(15).Reverse().ToList();

        var mdArtifacts = new List<string>();
        try
        {
            if (Directory.Exists(conv.BrainDirPath))
            {
                mdArtifacts.AddRange(
                    Directory.EnumerateFiles(conv.BrainDirPath, "*.md")
                        .Where(f => !Path.GetFileName(f).StartsWith('.'))
                        .OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
            }
        }
        catch
        {
            // Ignore
        }

        var candidateWorkspacePaths = recentEditedFiles
            .Concat(allTouchedPaths.TakeLast(20).Reverse())
            .ToList();
        var detectedWorkspace = DetectWorkspaceRoot(candidateWorkspacePaths, _realHome);
        var gitSnapshot = detectedWorkspace != null ? ReadOnlyGitSnapshot(detectedWorkspace) : null;

        var handoverDir = Path.Combine(_realHome, ".antigravity-hub", "handovers");
        Directory.CreateDirectory(handoverDir);
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        var shortConv = conv.ConversationId[..Math.Min(8, conv.ConversationId.Length)];
        var handoverPath = Path.Combine(handoverDir, $"HANDOVER_{stamp}_{shortConv}.md");

        var mdContent = BuildHandoverMarkdown(
            conv, detectedWorkspace, gitSnapshot, recentUsers, recentReplies, recentEditedFiles, mdArtifacts);
        try
        {
            File.WriteAllText(handoverPath, mdContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch
        {
            return null;
        }

        var prompt = BuildReadyToPastePrompt(
            conv, handoverPath, detectedWorkspace, recentUsers, recentReplies.LastOrDefault(), recentEditedFiles, mdArtifacts);

        return new ZeroQuotaHandoverResult(
            handoverPath,
            prompt,
            recentUsers.Count,
            recentEditedFiles.Count);
    }

    private static string? TryGetString(JsonElement obj, string propName) =>
        obj.TryGetProperty(propName, out var p) && p.ValueKind == JsonValueKind.String
            ? p.GetString()
            : null;

    private static bool IsInternalArtifactPath(string p)
    {
        var norm = p.Replace('\\', '/');
        return norm.Contains("/.system_generated/", StringComparison.OrdinalIgnoreCase)
            || norm.Contains("/.user_uploaded/", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsBrainPath(string p)
    {
        var norm = p.Replace('\\', '/');
        return norm.Contains("/.gemini/antigravity/brain/", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ExtractLatestUserPreview(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            const long readBytes = 131_072;
            if (fs.Length > readBytes)
                fs.Seek(fs.Length - readBytes, SeekOrigin.Begin);

            using var sr = new StreamReader(fs, Encoding.UTF8);
            var text = sr.ReadToEnd();
            string? latest = null;

            foreach (var rawLine in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                if (!rawLine.Contains("\"USER_INPUT\"", StringComparison.Ordinal)) continue;
                try
                {
                    using var doc = JsonDocument.Parse(rawLine);
                    var root = doc.RootElement;
                    if (!root.TryGetProperty("type", out var t) || t.GetString() != "USER_INPUT") continue;
                    var src = root.TryGetProperty("source", out var s) && s.ValueKind == JsonValueKind.String
                        ? s.GetString() ?? string.Empty
                        : string.Empty;
                    if (src != "USER_EXPLICIT" && !string.IsNullOrEmpty(src)) continue;
                    if (!root.TryGetProperty("content", out var c) || c.ValueKind != JsonValueKind.String) continue;

                    var clean = CleanUserPrompt(c.GetString() ?? string.Empty);
                    if (!string.IsNullOrEmpty(clean)) latest = clean;
                }
                catch
                {
                    // Skip partial first line when seeking mid-file
                }
            }

            if (string.IsNullOrEmpty(latest)) return null;
            var singleLine = WhitespaceRegex().Replace(latest, " ").Trim();
            return singleLine.Length <= 24 ? singleLine : singleLine[..24] + "…";
        }
        catch
        {
            return null;
        }
    }

    private static string CleanUserPrompt(string raw)
    {
        var s = raw;
        var startIdx = s.IndexOf("<USER_REQUEST>", StringComparison.Ordinal);
        var endIdx = s.IndexOf("</USER_REQUEST>", StringComparison.Ordinal);
        if (startIdx >= 0 && endIdx > startIdx)
        {
            var innerStart = startIdx + "<USER_REQUEST>".Length;
            s = s[innerStart..endIdx];
        }
        var metaIdx = s.IndexOf("<ADDITIONAL_METADATA>", StringComparison.Ordinal);
        if (metaIdx >= 0)
        {
            s = s[..metaIdx];
        }
        return s.Trim();
    }

    private static string Truncate(string text, int maxChars) =>
        text.Length <= maxChars ? text : text[..maxChars] + "…(已截断，完整内容见交接快照)";

    private static string? DetectWorkspaceRoot(List<string> paths, string realHome)
    {
        foreach (var p in paths)
        {
            if (IsBrainPath(p)) continue;
            var cur = Path.GetDirectoryName(p);
            for (var depth = 0; depth < 8 && !string.IsNullOrEmpty(cur); depth++)
            {
                if (string.Equals(cur, realHome, StringComparison.OrdinalIgnoreCase)) break;
                var gitDir = Path.Combine(cur, ".git");
                if (Directory.Exists(gitDir) || File.Exists(gitDir))
                    return cur;
                var parent = Path.GetDirectoryName(cur);
                if (string.IsNullOrEmpty(parent) || string.Equals(parent, cur, StringComparison.OrdinalIgnoreCase)) break;
                cur = parent;
            }
        }

        foreach (var p in paths.Where(x => !IsBrainPath(x)))
        {
            var dir = Path.GetDirectoryName(p);
            if (!string.IsNullOrEmpty(dir)) return dir;
        }
        return null;
    }

    private static string? ReadOnlyGitSnapshot(string workspace)
    {
        var gitMarker = Path.Combine(workspace, ".git");
        if (!Directory.Exists(gitMarker) && !File.Exists(gitMarker))
            return null;

        string RunGit(string args)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "git",
                    Arguments = $"-C \"{workspace}\" {args}",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8
                };
                using var p = Process.Start(psi);
                if (p == null) return string.Empty;
                var output = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(3000))
                {
                    try { p.Kill(entireProcessTree: true); } catch { }
                }
                return output.Trim();
            }
            catch
            {
                return string.Empty;
            }
        }

        var branch = RunGit("rev-parse --abbrev-ref HEAD");
        var status = RunGit("status --short");
        var log = RunGit("log -n 3 --oneline");
        if (string.IsNullOrEmpty(branch) && string.IsNullOrEmpty(status) && string.IsNullOrEmpty(log))
            return null;

        var sb = new StringBuilder();
        if (!string.IsNullOrEmpty(branch)) sb.AppendLine($"- 分支：`{branch}`");
        if (!string.IsNullOrEmpty(log)) sb.AppendLine($"- 最近提交：\n```\n{log}\n```");
        if (!string.IsNullOrEmpty(status)) sb.AppendLine($"- 未提交变更：\n```\n{status}\n```");
        return sb.ToString();
    }

    private static string BuildHandoverMarkdown(
        RecentConversationSummary conv,
        string? workspace,
        string? gitSnapshot,
        List<string> recentUsers,
        List<string> recentReplies,
        List<string> editedFiles,
        List<string> artifacts)
    {
        var lines = new List<string>
        {
            "# Antigravity Hub 零额度无损交接快照",
            string.Empty,
            $"- **来源客户端**：{conv.InstanceName}",
            $"- **原会话 ID**：`{conv.ConversationId}`",
            $"- **原对话完整日志**：`{conv.TranscriptPath}`"
        };
        if (!string.IsNullOrEmpty(workspace))
            lines.Add($"- **推测项目目录**：`{workspace}`");
        if (artifacts.Count > 0)
        {
            lines.Add("- **原会话文档产物**：");
            foreach (var a in artifacts) lines.Add($"  - `{a}`");
        }
        lines.Add(string.Empty);

        if (!string.IsNullOrEmpty(gitSnapshot))
        {
            lines.Add("## Git 工作区现状");
            lines.Add(gitSnapshot);
        }

        lines.Add("## 最近用户需求记录（按时间顺序）");
        if (recentUsers.Count == 0)
        {
            lines.Add("_（未提取到文字输入）_");
        }
        else
        {
            for (var i = 0; i < recentUsers.Count; i++)
                lines.Add($"{i + 1}. {Truncate(recentUsers[i], 600)}");
        }
        lines.Add(string.Empty);

        lines.Add("## 上一个账号最后进展摘要");
        if (recentReplies.Count == 0)
        {
            lines.Add("_（无助手文字回复）_");
        }
        else
        {
            for (var i = 0; i < recentReplies.Count; i++)
            {
                lines.Add($"### 回复 {i + 1}");
                lines.Add(Truncate(recentReplies[i], 1400));
                lines.Add(string.Empty);
            }
        }

        if (editedFiles.Count > 0)
        {
            lines.Add("## 最近修改/写入的文件");
            foreach (var f in editedFiles) lines.Add($"- `{f}`");
            lines.Add(string.Empty);
        }

        return string.Join("\n", lines);
    }

    private static string BuildReadyToPastePrompt(
        RecentConversationSummary conv,
        string handoverPath,
        string? workspace,
        List<string> recentUsers,
        string? lastReply,
        List<string> editedFiles,
        List<string> artifacts)
    {
        var lines = new List<string>
        {
            $"请无缝接手我在另一个 Antigravity 客户端（{conv.InstanceName}）刚做到一半的任务。以下交接包由本地日志零额度直提，原账号无需再对话：",
            string.Empty,
            "### 1. 完整上下文文件（可直接读取）",
            $"- 交接快照：`{handoverPath}`",
            $"- 原会话日志：`{conv.TranscriptPath}`"
        };
        if (!string.IsNullOrEmpty(workspace))
            lines.Add($"- 项目目录：`{workspace}`");
        if (artifacts.Count > 0)
            lines.Add($"- 原会话产物：{string.Join(", ", artifacts.Select(a => $"`{a}`"))}");
        lines.Add(string.Empty);

        if (recentUsers.Count > 0)
        {
            lines.Add("### 2. 我最近提出的核心需求");
            var tail = recentUsers.TakeLast(4).ToList();
            for (var i = 0; i < tail.Count; i++)
            {
                var compact = WhitespaceRegex().Replace(tail[i], " ").Trim();
                lines.Add($"{i + 1}. {Truncate(compact, 220)}");
            }
            lines.Add(string.Empty);
        }

        if (!string.IsNullOrEmpty(lastReply))
        {
            lines.Add("### 3. 上一个窗口最后停在的进度");
            lines.Add(Truncate(lastReply, 550));
            lines.Add(string.Empty);
        }

        if (editedFiles.Count > 0)
        {
            lines.Add("### 4. 最近修改过的文件");
            foreach (var f in editedFiles.Take(8))
                lines.Add($"- `{f}`");
            lines.Add(string.Empty);
        }

        lines.Add("请先读取上述交接快照和关键代码（如需更完整细节可直接查看原会话 `transcript.jsonl` 末尾），简短确认当前进度与下一步计划，然后直接帮我接着完成！");
        return string.Join("\n", lines);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
