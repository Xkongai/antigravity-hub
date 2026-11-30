namespace AntigravityHub.Models;

public static class ModelFamilyTag
{
    public const byte Other = 0;
    public const byte Gemini = 1;
    public const byte Claude = 2;
    public const byte Gpt = 3;
}

public readonly record struct TurnRecord(
    double Timestamp,
    long InputTokens,
    long CacheReadTokens,
    long OutputTokens,
    byte ModelFamily);

public sealed record DailyTokenPoint(
    string Id,
    string Label,
    long TotalTokens,
    long OutputTokens,
    bool IsToday);

public sealed class ModelFamilyShare
{
    public long GeminiTokens { get; set; }
    public long ClaudeTokens { get; set; }
    public long GptTokens { get; set; }
    public long OtherTokens { get; set; }

    public long Total => GeminiTokens + ClaudeTokens + GptTokens + OtherTokens;
    public bool HasData => Total > 0;
    public double GeminiRatio => Total > 0 ? (double)GeminiTokens / Total : 0;
    public double ClaudeRatio => Total > 0 ? (double)ClaudeTokens / Total : 0;
    public double GptRatio => Total > 0 ? (double)GptTokens / Total : 0;
}

public sealed class TokenMetrics
{
    public long Window5hInput { get; set; }
    public long Window5hCacheRead { get; set; }
    public long Window5hOutput { get; set; }
    public int Window5hTurns { get; set; }

    public long TodayInput { get; set; }
    public long TodayCacheRead { get; set; }
    public long TodayOutput { get; set; }
    public int TodayTurns { get; set; }

    public long Week7dInput { get; set; }
    public long Week7dCacheRead { get; set; }
    public long Week7dOutput { get; set; }
    public int Week7dTurns { get; set; }

    public long MonthInput { get; set; }
    public long MonthCacheRead { get; set; }
    public long MonthOutput { get; set; }
    public int MonthTurns { get; set; }

    public long AllTimeInput { get; set; }
    public long AllTimeCacheRead { get; set; }
    public long AllTimeOutput { get; set; }
    public int AllTimeTurns { get; set; }
    public int ConversationCount { get; set; }

    public long LatestOutputTokens { get; set; }
    public double? LatestTurnTimestamp { get; set; }

    public List<DailyTokenPoint> Daily7d { get; set; } = [];
    public ModelFamilyShare TodayModelShare { get; set; } = new();
    public ModelFamilyShare MonthModelShare { get; set; } = new();

    public long TodayTotalIO => TodayInput + TodayOutput;
    public long MonthTotalIO => MonthInput + MonthOutput;
    public long AllTimeTotalIO => AllTimeInput + AllTimeOutput;

    public double? TodayCacheHitPercent
    {
        get
        {
            var denom = TodayInput + TodayCacheRead;
            return denom > 0 ? (double)TodayCacheRead / denom * 100.0 : null;
        }
    }

    public double? MonthCacheHitPercent
    {
        get
        {
            var denom = MonthInput + MonthCacheRead;
            return denom > 0 ? (double)MonthCacheRead / denom * 100.0 : null;
        }
    }

    public bool IsRecentlyGenerating
    {
        get
        {
            if (LatestTurnTimestamp is not double ts) return false;
            return DateTimeOffset.UtcNow.ToUnixTimeSeconds() - ts <= 45;
        }
    }

    public string ActivityBadgeText
    {
        get
        {
            if (LatestTurnTimestamp is not double ts) return "空闲";
            var delta = (int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - ts);
            if (delta <= 45) return "⚡ 活跃生成中";
            if (delta <= 300) return $"✓ {Math.Max(1, delta / 60)}m前完成";
            return "空闲";
        }
    }
}
