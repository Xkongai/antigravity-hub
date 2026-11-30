using System.Globalization;
using System.Text.RegularExpressions;

namespace AntigravityHub.Models;

public static partial class Formatters
{
    public static string CompactTokens(long count)
    {
        if (count >= 1_000_000_000)
            return string.Create(CultureInfo.InvariantCulture, $"{count / 1_000_000_000.0:F2}B");
        if (count >= 10_000_000)
            return string.Create(CultureInfo.InvariantCulture, $"{count / 1_000_000.0:F1}M");
        if (count >= 1_000_000)
            return string.Create(CultureInfo.InvariantCulture, $"{count / 1_000_000.0:F2}M");
        if (count >= 10_000)
            return string.Create(CultureInfo.InvariantCulture, $"{count / 1_000.0:F1}k");
        if (count >= 1_000)
            return string.Create(CultureInfo.InvariantCulture, $"{count / 1_000.0:F2}k");
        return count.ToString(CultureInfo.InvariantCulture);
    }

    public static string QuotaPercent(double pct)
    {
        var clamped = Math.Clamp(pct, 0.0, 100.0);
        if (clamped is 100.0 or 0.0)
            return $"{(int)clamped}%";
        return string.Create(CultureInfo.InvariantCulture, $"{clamped:F0}%");
    }

    public static string QuotaPercentPrecise(double pct)
    {
        var clamped = Math.Clamp(pct, 0.0, 100.0);
        if (clamped is 100.0 or 0.0)
            return $"{(int)clamped}%";
        return string.Create(CultureInfo.InvariantCulture, $"{clamped:F1}%");
    }

    public static string QuotaBarColorHex(double remainingPct)
    {
        if (remainingPct <= 15) return "#F43F5E";
        if (remainingPct <= 40) return "#F59E0B";
        return "#22C55E";
    }

    public static double? ParseResetSeconds(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (text.Contains("随时可用") || text.Contains("立即")) return 0;

        var matches = ResetDurationRegex().Matches(text);
        if (matches.Count == 0) return null;

        double total = 0;
        foreach (Match m in matches)
        {
            if (!double.TryParse(m.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var val))
                continue;
            switch (m.Groups[2].Value.ToLowerInvariant())
            {
                case "d": total += val * 86400; break;
                case "h": total += val * 3600; break;
                case "m": total += val * 60; break;
                case "s": total += val; break;
            }
        }
        return total > 0 ? total : null;
    }

    public static QuotaPacingInfo QuotaPacing(QuotaBucket bucket, double windowSeconds)
    {
        var rem = Math.Clamp(bucket.RemainingPercent, 0.0, 100.0);
        if (rem >= 99.9 || bucket.ResetText.Contains("随时可用"))
            return new QuotaPacingInfo("满额待命 · 随时可用", "#22C55E");
        if (rem <= 5)
            return new QuotaPacingInfo("额度将耗尽 · 等待重置", "#F43F5E");

        var remSec = ParseResetSeconds(bucket.ResetText);
        if (remSec is not double rSec || windowSeconds <= 0)
        {
            if (rem >= 60) return new QuotaPacingInfo("余量充足", "#22C55E");
            if (rem >= 25) return new QuotaPacingInfo("正常消耗中", "#F59E0B");
            return new QuotaPacingInfo("余量偏低", "#F43F5E");
        }

        var remTimePct = Math.Clamp(rSec / windowSeconds * 100.0, 0.0, 100.0);
        var bufferPct = rem - remTimePct;

        if (bufferPct >= 15)
        {
            var surplus = (int)Math.Round(bufferPct, MidpointRounding.AwayFromZero);
            return new QuotaPacingInfo($"余量 +{surplus}% · 可持续到重置", "#22C55E");
        }
        if (bufferPct >= -5)
            return new QuotaPacingInfo("节奏均衡 · 可持续到重置", "#38BDF8");
        if (rem > 20)
            return new QuotaPacingInfo("消耗偏快 · 注意控制节奏", "#F59E0B");
        return new QuotaPacingInfo("消耗较快 · 预计提前耗尽", "#F43F5E");
    }

    public static string TranslateResetText(string raw)
    {
        var trimmed = raw.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Contains("available", StringComparison.OrdinalIgnoreCase))
            return "随时可用";

        var s = trimmed
            .Replace("Refreshes in ", "", StringComparison.Ordinal)
            .Replace("refreshes in ", "", StringComparison.Ordinal);

        var parts = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 2)
            s = string.Join(' ', parts.Take(2));

        return $"{s}后重置";
    }

    public static string RelativeMinutes(DateTimeOffset? date)
    {
        if (date is not DateTimeOffset d) return "同步中...";
        var sec = (int)Math.Max(0, (DateTimeOffset.UtcNow - d).TotalSeconds);
        if (sec < 15) return "刚刚更新";
        if (sec < 60) return $"{sec}秒前更新";
        return $"{sec / 60}分钟前更新";
    }

    public static string MaskEmail(string email)
    {
        var atIdx = email.IndexOf('@');
        if (atIdx <= 0) return email;
        var user = email[..atIdx];
        var domain = email[atIdx..];
        var prefixLen = Math.Min(3, Math.Max(1, user.Length / 2));
        return $"{user[..prefixLen]}***{domain}";
    }

    [GeneratedRegex(@"(\d+)\s*([dhms])", RegexOptions.IgnoreCase)]
    private static partial Regex ResetDurationRegex();
}
