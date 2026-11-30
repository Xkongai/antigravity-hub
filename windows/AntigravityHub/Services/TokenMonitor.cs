using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using AntigravityHub.Models;

namespace AntigravityHub.Services;

/// <summary>
/// High-performance incremental scanner for Antigravity transcript.jsonl files.
/// Uses file mtime + byte-offset caching so steady-state polling uses minimal CPU.
/// </summary>
public sealed class TokenMonitor
{
    private sealed class FileCache
    {
        public long MtimeUtcTicks { get; set; }
        public long FileSize { get; set; }
        public long ByteOffset { get; set; }
        public List<TurnRecord> Records { get; set; } = [];
    }

    private static readonly byte[] OutputTokenNeedle = "\"output_tokens\""u8.ToArray();
    private static readonly byte[] InputTokenNeedle = "\"input_tokens\""u8.ToArray();
    private static readonly string[] WeekdayCN = ["日", "一", "二", "三", "四", "五", "六"];

    private readonly object _lock = new();
    private readonly Dictionary<string, FileCache> _fileCaches = new(StringComparer.OrdinalIgnoreCase);

    public TokenMetrics CollectMetrics(string homePath)
    {
        var brainRoot = Path.Combine(homePath, ".gemini", "antigravity", "brain");
        var nowLocal = DateTime.Now;
        var todayStartLocal = nowLocal.Date;
        var startOfToday = new DateTimeOffset(todayStartLocal).ToUnixTimeSeconds();

        var dayStarts = new double[7];
        var dayIds = new string[7];
        var dayLabels = new string[7];

        for (var i = 0; i < 7; i++)
        {
            var offset = i - 6;
            var d = todayStartLocal.AddDays(offset);
            dayStarts[i] = new DateTimeOffset(d).ToUnixTimeSeconds();
            dayIds[i] = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            dayLabels[i] = offset == 0 ? "今" : WeekdayCN[(int)d.DayOfWeek];
        }

        if (!Directory.Exists(brainRoot))
        {
            var empty = new TokenMetrics();
            for (var i = 0; i < 7; i++)
                empty.Daily7d.Add(new DailyTokenPoint(dayIds[i], dayLabels[i], 0, 0, i == 6));
            return empty;
        }

        var transcriptPaths = new List<string>();
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(brainRoot))
            {
                var name = Path.GetFileName(dir);
                if (string.IsNullOrEmpty(name) || name.StartsWith('.')) continue;
                var transcript = Path.Combine(dir, ".system_generated", "logs", "transcript.jsonl");
                if (File.Exists(transcript))
                    transcriptPaths.Add(transcript);
            }
        }
        catch
        {
            // Ignore directory enumeration failures
        }

        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        double cutoff5h = nowUnix - 5 * 3600;
        double cutoff7d = nowUnix - 7 * 86400;
        var firstDayStart = dayStarts[0];
        var startOfMonthLocal = new DateTime(nowLocal.Year, nowLocal.Month, 1, 0, 0, 0, DateTimeKind.Local);
        double startOfMonth = new DateTimeOffset(startOfMonthLocal).ToUnixTimeSeconds();

        var dayTotals = new long[7];
        var dayOutputs = new long[7];

        var metrics = new TokenMetrics
        {
            ConversationCount = transcriptPaths.Count
        };

        foreach (var path in transcriptPaths)
        {
            var records = LoadOrUpdateRecords(path);
            foreach (var rec in records)
            {
                var io = rec.InputTokens + rec.OutputTokens;
                metrics.AllTimeInput += rec.InputTokens;
                metrics.AllTimeCacheRead += rec.CacheReadTokens;
                metrics.AllTimeOutput += rec.OutputTokens;
                metrics.AllTimeTurns += 1;

                if (rec.Timestamp >= startOfMonth)
                {
                    metrics.MonthInput += rec.InputTokens;
                    metrics.MonthCacheRead += rec.CacheReadTokens;
                    metrics.MonthOutput += rec.OutputTokens;
                    metrics.MonthTurns += 1;
                    AccumulateModelShare(metrics.MonthModelShare, rec.ModelFamily, io);
                }

                if (rec.Timestamp >= cutoff7d)
                {
                    metrics.Week7dInput += rec.InputTokens;
                    metrics.Week7dCacheRead += rec.CacheReadTokens;
                    metrics.Week7dOutput += rec.OutputTokens;
                    metrics.Week7dTurns += 1;
                }

                if (rec.Timestamp >= firstDayStart)
                {
                    var idx = Math.Clamp((int)((rec.Timestamp - firstDayStart) / 86400.0), 0, 6);
                    if (idx < 6 && rec.Timestamp >= dayStarts[idx + 1]) idx++;
                    else if (idx > 0 && rec.Timestamp < dayStarts[idx]) idx--;
                    dayTotals[idx] += io;
                    dayOutputs[idx] += rec.OutputTokens;
                }

                if (rec.Timestamp >= startOfToday)
                {
                    metrics.TodayInput += rec.InputTokens;
                    metrics.TodayCacheRead += rec.CacheReadTokens;
                    metrics.TodayOutput += rec.OutputTokens;
                    metrics.TodayTurns += 1;
                    AccumulateModelShare(metrics.TodayModelShare, rec.ModelFamily, io);
                }

                if (rec.Timestamp >= cutoff5h)
                {
                    metrics.Window5hInput += rec.InputTokens;
                    metrics.Window5hCacheRead += rec.CacheReadTokens;
                    metrics.Window5hOutput += rec.OutputTokens;
                    metrics.Window5hTurns += 1;
                }

                if (metrics.LatestTurnTimestamp == null || rec.Timestamp >= metrics.LatestTurnTimestamp.Value)
                {
                    metrics.LatestTurnTimestamp = rec.Timestamp;
                    metrics.LatestOutputTokens = rec.OutputTokens;
                }
            }
        }

        for (var i = 0; i < 7; i++)
        {
            metrics.Daily7d.Add(new DailyTokenPoint(
                dayIds[i],
                dayLabels[i],
                dayTotals[i],
                dayOutputs[i],
                i == 6));
        }

        return metrics;
    }

    private static void AccumulateModelShare(ModelFamilyShare share, byte family, long tokens)
    {
        switch (family)
        {
            case ModelFamilyTag.Gemini: share.GeminiTokens += tokens; break;
            case ModelFamilyTag.Claude: share.ClaudeTokens += tokens; break;
            case ModelFamilyTag.Gpt: share.GptTokens += tokens; break;
            default: share.OtherTokens += tokens; break;
        }
    }

    private List<TurnRecord> LoadOrUpdateRecords(string path)
    {
        FileInfo fi;
        try
        {
            fi = new FileInfo(path);
            if (!fi.Exists) return [];
        }
        catch
        {
            return [];
        }

        var mtimeTicks = fi.LastWriteTimeUtc.Ticks;
        var fileSize = fi.Length;

        FileCache? existing;
        lock (_lock)
        {
            _fileCaches.TryGetValue(path, out existing);
            if (existing != null && existing.MtimeUtcTicks == mtimeTicks && existing.FileSize == fileSize)
            {
                return existing.Records;
            }
        }

        List<TurnRecord> records;
        long startOffset;
        if (existing != null && fileSize >= existing.ByteOffset)
        {
            records = new List<TurnRecord>(existing.Records);
            startOffset = existing.ByteOffset;
        }
        else
        {
            records = [];
            startOffset = 0;
        }

        byte[] chunkData;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (startOffset > 0 && startOffset <= fs.Length)
            {
                fs.Seek(startOffset, SeekOrigin.Begin);
            }
            else if (startOffset > fs.Length)
            {
                startOffset = 0;
                records.Clear();
            }

            var remaining = (int)Math.Max(0, fs.Length - startOffset);
            if (remaining == 0)
            {
                lock (_lock)
                {
                    _fileCaches[path] = new FileCache
                    {
                        MtimeUtcTicks = mtimeTicks,
                        FileSize = fileSize,
                        ByteOffset = fileSize,
                        Records = records
                    };
                }
                return records;
            }

            chunkData = new byte[remaining];
            var totalRead = 0;
            while (totalRead < remaining)
            {
                var n = fs.Read(chunkData, totalRead, remaining - totalRead);
                if (n <= 0) break;
                totalRead += n;
            }
            if (totalRead < remaining)
            {
                Array.Resize(ref chunkData, totalRead);
            }
        }
        catch
        {
            return records;
        }

        if (chunkData.Length == 0) return records;

        var span = chunkData.AsSpan();
        var lastNewline = span.LastIndexOf((byte)'\n');
        if (lastNewline < 0)
        {
            // Incomplete line without trailing newline yet; parse ephemerally without advancing offset
            if (TryParseLine(span, out var rec))
            {
                records.Add(rec);
            }
            return records;
        }

        var completeLength = lastNewline + 1;
        var completeSpan = span[..completeLength];
        var lineStart = 0;
        for (var idx = 0; idx < completeSpan.Length; idx++)
        {
            if (completeSpan[idx] == (byte)'\n')
            {
                if (idx > lineStart)
                {
                    var lineSlice = completeSpan[lineStart..idx];
                    if (lineSlice.Length > 0 && lineSlice[^1] == (byte)'\r')
                        lineSlice = lineSlice[..^1];
                    if (!lineSlice.IsEmpty && TryParseLine(lineSlice, out var rec))
                        records.Add(rec);
                }
                lineStart = idx + 1;
            }
        }

        var newOffset = startOffset + completeLength;
        lock (_lock)
        {
            _fileCaches[path] = new FileCache
            {
                MtimeUtcTicks = mtimeTicks,
                FileSize = fileSize,
                ByteOffset = newOffset,
                Records = records
            };
        }
        return records;
    }

    private static bool TryParseLine(ReadOnlySpan<byte> lineBytes, out TurnRecord record)
    {
        record = default;
        if (lineBytes.IndexOf(OutputTokenNeedle) < 0 && lineBytes.IndexOf(InputTokenNeedle) < 0)
            return false;

        try
        {
            var reader = new Utf8JsonReader(lineBytes);
            long outTokens = 0;
            long inTokens = 0;
            long cacheTokens = 0;
            string? model = null;
            string? createdAt = null;

            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return false;

            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndObject) break;
                if (reader.TokenType != JsonTokenType.PropertyName) continue;

                var prop = reader.GetString();
                if (!reader.Read()) break;

                switch (prop)
                {
                    case "output_tokens":
                        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var ov)) outTokens = ov;
                        break;
                    case "input_tokens":
                        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var iv)) inTokens = iv;
                        break;
                    case "cache_read_tokens":
                        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var cv)) cacheTokens = cv;
                        break;
                    case "model":
                        if (reader.TokenType == JsonTokenType.String) model = reader.GetString();
                        break;
                    case "created_at":
                        if (reader.TokenType == JsonTokenType.String) createdAt = reader.GetString();
                        break;
                    default:
                        reader.Skip();
                        break;
                }
            }

            if (outTokens <= 0 && inTokens <= 0) return false;

            var modelLower = (model ?? string.Empty).ToLowerInvariant();
            byte family;
            if (modelLower.Contains("gemini")) family = ModelFamilyTag.Gemini;
            else if (modelLower.Contains("claude")) family = ModelFamilyTag.Claude;
            else if (modelLower.Contains("gpt") || modelLower.Contains("o1") || modelLower.Contains("o3")) family = ModelFamilyTag.Gpt;
            else family = ModelFamilyTag.Other;

            double ts = 0;
            if (!string.IsNullOrEmpty(createdAt)
                && DateTimeOffset.TryParse(createdAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dt))
            {
                ts = dt.ToUnixTimeSeconds();
            }

            record = new TurnRecord(ts, inTokens, cacheTokens, outTokens, family);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
