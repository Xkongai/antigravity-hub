namespace AntigravityHub.Models;

public readonly record struct Win32Rect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public double MidX => Left + Width / 2.0;
    public double MidY => Top + Height / 2.0;
}

public sealed record DiscoveredProcessInfo(int Pid, string? SandboxHome, int MemoryMB, IntPtr MainWindowHandle);

public sealed record ActiveAntigravityWindowInfo(
    int Pid,
    IntPtr Hwnd,
    Win32Rect BoundsPx,
    bool IsSystemFrontmost);

public sealed class AntigravityInstanceState
{
    public required string Id { get; init; }
    public required string AppDisplayName { get; init; }
    public required string HomePath { get; init; }
    public required string AppDataPath { get; init; }
    public required string LauncherPath { get; init; }
    public required string FallbackAccentHex { get; init; }

    public bool IsRunning { get; set; }
    public int? Pid { get; set; }
    public IntPtr MainWindowHandle { get; set; }
    public int MemoryMB { get; set; }
    public bool IsFrontmostAntigravity { get; set; }
    public TokenMetrics Metrics { get; set; } = new();
    public OfficialQuotaSnapshot OfficialQuota { get; set; } = new();

    public string AccentHex => OfficialQuota.TierAccentHex ?? FallbackAccentHex;

    public string TierBadgeText
    {
        get
        {
            if (!string.IsNullOrEmpty(OfficialQuota.ShortTierBadge))
            {
                return OfficialQuota.ShortTierBadge;
            }
            if (OfficialQuota.Status == OfficialQuotaStatusKind.Loading)
            {
                return "同步中";
            }
            return Id == "primary" ? "MAIN" : Id.ToUpperInvariant();
        }
    }

    public string? DisplayEmail(bool masked)
    {
        var email = OfficialQuota.AccountEmail;
        if (string.IsNullOrWhiteSpace(email)) return null;
        return masked ? Formatters.MaskEmail(email) : email;
    }
}
