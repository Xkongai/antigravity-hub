using System.Media;
using AntigravityHub.Models;
using AntigravityHub.Views;

namespace AntigravityHub.Services;

/// <summary>
/// Native non-activating top-right HUD low-quota notifier + subtle system sound.
/// Bypasses Windows Focus Assist / unsigned Toast suppression.
/// </summary>
public sealed class LowQuotaNotifier
{
    public static LowQuotaNotifier Shared { get; } = new();

    private readonly HashSet<string> _notifiedKeys = new(StringComparer.Ordinal);
    private AlertBannerWindow? _activeBanner;

    private LowQuotaNotifier() { }

    public void Evaluate(AntigravityInstanceState instance, bool enabled)
    {
        if (!enabled || instance.OfficialQuota.Status != OfficialQuotaStatusKind.Loaded)
            return;

        var q = instance.OfficialQuota;
        var checks = new (string label, QuotaBucket? bucket)[]
        {
            ("Gemini 5h", q.Gemini5h),
            ("Gemini 周额度", q.GeminiWeekly),
            ("Claude/GPT 5h", q.ClaudeGpt5h),
            ("Claude/GPT 周额度", q.ClaudeGptWeekly)
        };

        foreach (var (label, bucket) in checks)
        {
            if (bucket == null) continue;
            var pct = bucket.RemainingPercent;
            var baseKey = $"{instance.Id}:{label}";
            var warnKey = $"{baseKey}:15:{bucket.ResetText}";
            var critKey = $"{baseKey}:5:{bucket.ResetText}";

            if (pct > 30)
            {
                _notifiedKeys.RemoveWhere(k => k.StartsWith(baseKey, StringComparison.Ordinal));
                continue;
            }

            if (pct <= 5.0 && _notifiedKeys.Add(critKey))
            {
                _notifiedKeys.Add(warnKey);
                ShowBanner(
                    $"🚨 {instance.AppDisplayName} 额度即将耗尽",
                    $"{label} 仅剩 {Formatters.QuotaPercentPrecise(pct)}（{bucket.ResetText}），建议立即使用「零额度无损交接」切号续跑！",
                    isCritical: true);
            }
            else if (pct <= 15.0 && _notifiedKeys.Add(warnKey))
            {
                ShowBanner(
                    $"⚠️ {instance.AppDisplayName} 低额度预警",
                    $"{label} 剩余 {Formatters.QuotaPercentPrecise(pct)}（{bucket.ResetText}），请注意节奏或准备切号。",
                    isCritical: false);
            }
        }
    }

    public void SendTestAlert()
    {
        ShowBanner(
            "Antigravity Hub 低额度预警已就绪",
            "测试成功！当运行中账号的 5 小时或周额度跌破 15% / 5% 时，右上角将像这样自动弹出预警提醒。",
            isCritical: false);
    }

    public void ShowBanner(string title, string body, bool isCritical)
    {
        var app = System.Windows.Application.Current;
        if (app == null) return;

        app.Dispatcher.Invoke(() =>
        {
            _activeBanner?.DismissAnimated();
            var banner = new AlertBannerWindow();
            banner.Configure(title, body, isCritical);
            banner.BannerClosed += b =>
            {
                if (ReferenceEquals(_activeBanner, b))
                    _activeBanner = null;
            };
            _activeBanner = banner;

            try
            {
                if (isCritical) SystemSounds.Hand.Play();
                else SystemSounds.Asterisk.Play();
            }
            catch
            {
                // Ignore audio device errors
            }

            var workArea = Win32Interop.GetWorkAreaDipsForCursor();
            banner.ShowAnimated(workArea);
        });
    }
}
