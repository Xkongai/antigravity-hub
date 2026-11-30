namespace AntigravityHub.Models;

public sealed record QuotaBucket(double RemainingPercent, string ResetText);

public sealed record QuotaPacingInfo(string Summary, string ColorHex);

public sealed class CachedAccountBadge
{
    public string? PlanDisplayName { get; set; }
    public string? AccountEmail { get; set; }
}

public sealed class OfficialQuotaSnapshot
{
    public OfficialQuotaStatusKind Status { get; set; } = OfficialQuotaStatusKind.Loading;
    public string? StatusMessage { get; set; }
    public string? AccountEmail { get; set; }
    public string? PlanDisplayName { get; set; }
    public QuotaBucket? Gemini5h { get; set; }
    public QuotaBucket? GeminiWeekly { get; set; }
    public QuotaBucket? ClaudeGpt5h { get; set; }
    public QuotaBucket? ClaudeGptWeekly { get; set; }
    public DateTimeOffset? FetchedAt { get; set; }

    public string? ShortTierBadge
    {
        get
        {
            if (string.IsNullOrWhiteSpace(PlanDisplayName)) return null;
            var lower = PlanDisplayName.ToLowerInvariant();
            if (lower.Contains("ultra")) return "ULTRA";
            if (lower.Contains("pro")) return "PRO";
            if (lower.Contains("plus")) return "PLUS";
            if (lower.Contains("enterprise") || lower.Contains("workspace")) return "TEAM";
            if (lower.Contains("free")) return "FREE";
            return PlanDisplayName.Trim().ToUpperInvariant();
        }
    }

    public string? TierAccentHex => ShortTierBadge switch
    {
        "ULTRA" => "#F59E0B",
        "PRO" => "#38BDF8",
        "PLUS" => "#A855F7",
        "TEAM" => "#34D399",
        null => null,
        _ => "#94A3B8"
    };

    /// <summary>
    /// Composite remaining headroom score for multi-account smart recommendation.
    /// </summary>
    public double HeadroomScore
    {
        get
        {
            if (Status != OfficialQuotaStatusKind.Loaded) return -1;
            var gw = GeminiWeekly?.RemainingPercent ?? ClaudeGptWeekly?.RemainingPercent ?? 0;
            var g5 = Gemini5h?.RemainingPercent ?? gw;
            var cw = ClaudeGptWeekly?.RemainingPercent ?? gw;
            return g5 * 0.45 + gw * 0.35 + cw * 0.20;
        }
    }

    public OfficialQuotaSnapshot Clone() => new()
    {
        Status = Status,
        StatusMessage = StatusMessage,
        AccountEmail = AccountEmail,
        PlanDisplayName = PlanDisplayName,
        Gemini5h = Gemini5h,
        GeminiWeekly = GeminiWeekly,
        ClaudeGpt5h = ClaudeGpt5h,
        ClaudeGptWeekly = ClaudeGptWeekly,
        FetchedAt = FetchedAt
    };
}
