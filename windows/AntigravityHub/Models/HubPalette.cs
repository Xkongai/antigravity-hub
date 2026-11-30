using Microsoft.Win32;
using MediaColor = System.Windows.Media.Color;
using MediaColorConverter = System.Windows.Media.ColorConverter;
using SolidBrush = System.Windows.Media.SolidColorBrush;

namespace AntigravityHub.Models;

/// <summary>
/// Adaptive Dark / Light color tokens matching macOS HubPalette 1:1.
/// </summary>
public sealed class HubPalette
{
    public bool IsDark { get; }

    public HubPalette(bool isDark)
    {
        IsDark = isDark;
    }

    public static bool ResolveIsDark(AppAppearanceMode mode) => mode switch
    {
        AppAppearanceMode.Dark => true,
        AppAppearanceMode.Light => false,
        _ => DetectSystemIsDark()
    };

    public static bool DetectSystemIsDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int val)
            {
                return val == 0;
            }
        }
        catch
        {
            // Ignore registry read error and default to dark
        }
        return true;
    }

    public MediaColor WindowGradientStart => IsDark ? FromHex("#0D111C") : FromHex("#F8FAFC");
    public MediaColor WindowGradientEnd => IsDark ? FromHex("#131A2B") : FromHex("#EEF2F8");

    public SolidBrush HudSurface => IsDark
        ? Brush("#0F172A", 1.0)
        : Brush("#FFFFFF", 1.0);

    public SolidBrush HudExpandedSurface => IsDark
        ? Brush("#0D111C", 1.0)
        : Brush("#F8FAFC", 1.0);

    public SolidBrush CardSurface => IsDark
        ? Brush("#FFFFFF", 0.055)
        : Brush("#FFFFFF", 1.0);

    public SolidBrush SubtleCardSurface => IsDark
        ? Brush("#FFFFFF", 0.04)
        : Brush("#FFFFFF", 0.86);

    public SolidBrush InnerSurface => IsDark
        ? Brush("#000000", 0.24)
        : Brush("#F1F5F9", 1.0);

    public SolidBrush ControlSurface => IsDark
        ? Brush("#FFFFFF", 0.075)
        : Brush("#E2E8F0", 0.75);

    public SolidBrush Border => IsDark
        ? Brush("#FFFFFF", 0.14)
        : Brush("#CBD5E1", 0.85);

    public SolidBrush SubtleBorder => IsDark
        ? Brush("#FFFFFF", 0.09)
        : Brush("#E2E8F0", 1.0);

    public SolidBrush DividerBrush => IsDark
        ? Brush("#FFFFFF", 0.16)
        : Brush("#CBD5E1", 0.70);

    public SolidBrush TextPrimary => IsDark
        ? Brush("#FFFFFF", 1.0)
        : Brush("#0F172A", 1.0);

    public SolidBrush TextSecondary => IsDark
        ? Brush("#FFFFFF", 0.76)
        : Brush("#334155", 1.0);

    public SolidBrush TextMuted => IsDark
        ? Brush("#FFFFFF", 0.52)
        : Brush("#64748B", 1.0);

    public SolidBrush TextFaint => IsDark
        ? Brush("#FFFFFF", 0.38)
        : Brush("#94A3B8", 1.0);

    public SolidBrush BarTrack => IsDark
        ? Brush("#FFFFFF", 0.11)
        : Brush("#E2E8F0", 1.0);

    public SolidBrush SkyAccent => IsDark ? Brush("#38BDF8") : Brush("#0284C7");
    public SolidBrush AmberAccent => IsDark ? Brush("#F59E0B") : Brush("#D97706");
    public SolidBrush PurpleAccent => IsDark ? Brush("#A855F7") : Brush("#7C3AED");
    public SolidBrush EmeraldAccent => IsDark ? Brush("#34D399") : Brush("#059669");
    public SolidBrush GreenStatus => IsDark ? Brush("#22C55E") : Brush("#16A34A");
    public SolidBrush CrimsonAccent => IsDark ? Brush("#F43F5E") : Brush("#E11D48");

    public SolidBrush IndigoTabFill => IsDark
        ? Brush("#6366F1", 0.38)
        : Brush("#4F46E5", 0.13);

    public SolidBrush IndigoTabStroke => IsDark
        ? Brush("#818CF8", 0.72)
        : Brush("#6366F1", 0.55);

    public SolidBrush IndigoTabText => IsDark
        ? Brush("#FFFFFF", 1.0)
        : Brush("#3730A3", 1.0);

    public SolidBrush QuotaColor(double remainingPct)
    {
        if (remainingPct <= 15) return IsDark ? Brush("#F43F5E") : Brush("#E11D48");
        if (remainingPct <= 40) return IsDark ? Brush("#F59E0B") : Brush("#D97706");
        return IsDark ? Brush("#22C55E") : Brush("#16A34A");
    }

    public SolidBrush PacingColor(string hex)
    {
        if (IsDark) return Brush(hex);
        return hex.ToUpperInvariant() switch
        {
            "#22C55E" => Brush("#15803D"),
            "#38BDF8" => Brush("#0369A1"),
            "#F59E0B" => Brush("#B45309"),
            "#F43F5E" => Brush("#BE123C"),
            _ => Brush(hex)
        };
    }

    public static MediaColor BlendOpaque(MediaColor fg, double fgAlpha, MediaColor opaqueBg)
    {
        var a = Math.Clamp(fgAlpha, 0.0, 1.0);
        var inv = 1.0 - a;
        var r = (byte)Math.Clamp(Math.Round(fg.R * a + opaqueBg.R * inv), 0, 255);
        var g = (byte)Math.Clamp(Math.Round(fg.G * a + opaqueBg.G * inv), 0, 255);
        var b = (byte)Math.Clamp(Math.Round(fg.B * a + opaqueBg.B * inv), 0, 255);
        return MediaColor.FromArgb(255, r, g, b);
    }

    public static MediaColor FromHex(string hex, double alpha = 1.0)
    {
        var c = (MediaColor)MediaColorConverter.ConvertFromString(hex);
        var a = (byte)Math.Clamp(Math.Round(alpha * 255.0), 0, 255);
        return MediaColor.FromArgb(a, c.R, c.G, c.B);
    }

    public static SolidBrush Brush(string hex, double alpha = 1.0)
    {
        var b = new SolidBrush(FromHex(hex, alpha));
        b.Freeze();
        return b;
    }
}
