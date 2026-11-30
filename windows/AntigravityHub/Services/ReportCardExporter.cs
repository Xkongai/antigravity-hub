using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AntigravityHub.Models;
using AntigravityHub.ViewModels;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using WpfClipboard = System.Windows.Clipboard;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfImage = System.Windows.Controls.Image;
using WpfOrientation = System.Windows.Controls.Orientation;
using WpfPoint = System.Windows.Point;
using WpfVerticalAlignment = System.Windows.VerticalAlignment;

namespace AntigravityHub.Services;

public sealed record MonthlyReportSnapshot(
    string MonthTitle,
    string TierBadge,
    string? MaskedEmail,
    long MonthTotalTokens,
    long MonthInputTokens,
    long MonthOutputTokens,
    long MonthCacheReadTokens,
    int MonthTurns,
    long TodayTotalTokens,
    double? CacheHitPercent,
    ModelFamilyShare ModelShare,
    IReadOnlyList<DailyTokenPoint> Daily7d,
    double EstimatedApiSavedUsd);

public static class ReportCardExporter
{
    public static double EstimateEquivalentApiValueUsd(long input, long output, long cacheRead)
    {
        var inCost = input / 1_000_000.0 * 1.25;
        var outCost = output / 1_000_000.0 * 10.00;
        var cacheCost = cacheRead / 1_000_000.0 * 0.15;
        return Math.Max(0.0, inCost + outCost + cacheCost);
    }

    public static MonthlyReportSnapshot BuildSnapshot(HubViewModel vm)
    {
        var scope = vm.Instances;
        var mIn = scope.Sum(i => i.Metrics.MonthInput);
        var mOut = scope.Sum(i => i.Metrics.MonthOutput);
        var mCache = scope.Sum(i => i.Metrics.MonthCacheRead);
        var mTurns = scope.Sum(i => i.Metrics.MonthTurns);
        var tTotal = scope.Sum(i => i.Metrics.TodayTotalIO);

        var combinedShare = new ModelFamilyShare();
        foreach (var inst in scope)
        {
            combinedShare.GeminiTokens += inst.Metrics.MonthModelShare.GeminiTokens;
            combinedShare.ClaudeTokens += inst.Metrics.MonthModelShare.ClaudeTokens;
            combinedShare.GptTokens += inst.Metrics.MonthModelShare.GptTokens;
            combinedShare.OtherTokens += inst.Metrics.MonthModelShare.OtherTokens;
        }

        var denom = mIn + mCache;
        double? cacheHit = denom > 0 ? (double)mCache / denom * 100.0 : null;
        var usd = EstimateEquivalentApiValueUsd(mIn, mOut, mCache);

        var monthTitle = DateTime.Now.ToString("yyyy年M月", CultureInfo.InvariantCulture);
        var primary = vm.FocusedRunningInstance ?? vm.Instances.FirstOrDefault();
        var tier = primary?.OfficialQuota.PlanDisplayName ?? primary?.TierBadgeText ?? "Antigravity";
        var email = primary?.DisplayEmail(masked: true);

        return new MonthlyReportSnapshot(
            monthTitle,
            tier,
            email,
            mIn + mOut,
            mIn,
            mOut,
            mCache,
            mTurns,
            tTotal,
            cacheHit,
            combinedShare,
            vm.AggregatedDaily7d,
            usd);
    }

    public static string? ExportReportCard(
        HubViewModel vm,
        string? customOutputPath = null,
        bool copyToClipboard = true)
    {
        var snap = BuildSnapshot(vm);
        var card = BuildReportCardVisual(snap);

        card.Measure(new System.Windows.Size(520, double.PositiveInfinity));
        var width = 520.0;
        var height = Math.Ceiling(card.DesiredSize.Height);
        card.Arrange(new Rect(0, 0, width, height));
        card.UpdateLayout();

        var rtb = new RenderTargetBitmap(
            (int)Math.Ceiling(width * 2.0),
            (int)Math.Ceiling(height * 2.0),
            192.0,
            192.0,
            PixelFormats.Pbgra32);
        rtb.Render(card);
        rtb.Freeze();

        string targetPath;
        if (!string.IsNullOrWhiteSpace(customOutputPath))
        {
            targetPath = customOutputPath;
            var dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        }
        else
        {
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var ym = DateTime.Now.ToString("yyyyMM", CultureInfo.InvariantCulture);
            targetPath = Path.Combine(desktop, $"Antigravity_AI算力战报_{ym}.png");
        }

        try
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = new FileStream(targetPath, FileMode.Create, FileAccess.Write))
            {
                encoder.Save(fs);
            }

            if (copyToClipboard)
            {
                try { WpfClipboard.SetImage(rtb); } catch { }
            }
            return targetPath;
        }
        catch
        {
            return null;
        }
    }

    private static FrameworkElement BuildReportCardVisual(MonthlyReportSnapshot snap)
    {
        var content = new StackPanel { Orientation = WpfOrientation.Vertical };

        // Top Header
        var header = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var brandLeft = new StackPanel { Orientation = WpfOrientation.Horizontal, VerticalAlignment = WpfVerticalAlignment.Center };
        brandLeft.Children.Add(new Border
        {
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(10),
            Margin = new Thickness(0, 0, 10, 0),
            Background = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new(HubPalette.FromHex("#38BDF8"), 0.0),
                    new(HubPalette.FromHex("#6366F1"), 0.55),
                    new(HubPalette.FromHex("#F59E0B"), 1.0)
                },
                new WpfPoint(0, 0),
                new WpfPoint(1, 1)),
            Child = new TextBlock
            {
                Text = "A",
                FontSize = 17,
                FontWeight = FontWeights.Heavy,
                Foreground = Brushes.White,
                HorizontalAlignment = WpfHorizontalAlignment.Center,
                VerticalAlignment = WpfVerticalAlignment.Center
            }
        });

        var titleCol = new StackPanel { Orientation = WpfOrientation.Vertical, VerticalAlignment = WpfVerticalAlignment.Center };
        titleCol.Children.Add(new TextBlock
        {
            Text = "Antigravity AI 算力战报",
            FontSize = 18,
            FontWeight = FontWeights.Heavy,
            Foreground = Brushes.White
        });
        titleCol.Children.Add(new TextBlock
        {
            Text = $"{snap.MonthTitle}（自然月实测数据）",
            FontSize = 11,
            FontWeight = FontWeights.Medium,
            Foreground = HubPalette.Brush("#FFFFFF", 0.60),
            Margin = new Thickness(0, 2, 0, 0)
        });
        brandLeft.Children.Add(titleCol);
        Grid.SetColumn(brandLeft, 0);
        header.Children.Add(brandLeft);

        var tierPill = new Border
        {
            Background = HubPalette.Brush("#F59E0B"),
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(10, 4, 10, 4),
            VerticalAlignment = WpfVerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = snap.TierBadge,
                FontSize = 11,
                FontWeight = FontWeights.Heavy,
                Foreground = Brushes.Black
            }
        };
        Grid.SetColumn(tierPill, 2);
        header.Children.Add(tierPill);
        content.Children.Add(header);

        // Hero Row
        var heroGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });

        var leftHeroStack = new StackPanel { Orientation = WpfOrientation.Vertical };
        leftHeroStack.Children.Add(new TextBlock
        {
            Text = "本月总 Token (自然月)",
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = HubPalette.Brush("#38BDF8")
        });
        leftHeroStack.Children.Add(new TextBlock
        {
            Text = Formatters.CompactTokens(snap.MonthTotalTokens),
            FontSize = 34,
            FontWeight = FontWeights.Heavy,
            Foreground = Brushes.White,
            Margin = new Thickness(0, 2, 0, 2)
        });
        leftHeroStack.Children.Add(new TextBlock
        {
            Text = $"含输出 {Formatters.CompactTokens(snap.MonthOutputTokens)} · 共 {snap.MonthTurns} 轮对话",
            FontSize = 10.5,
            Foreground = HubPalette.Brush("#FFFFFF", 0.58)
        });

        var leftHeroCard = new Border
        {
            Padding = new Thickness(14),
            CornerRadius = new CornerRadius(14),
            BorderBrush = HubPalette.Brush("#38BDF8", 0.40),
            BorderThickness = new Thickness(1),
            Background = new LinearGradientBrush(
                HubPalette.FromHex("#38BDF8", 0.16),
                HubPalette.FromHex("#6366F1", 0.10),
                new WpfPoint(0, 0),
                new WpfPoint(1, 1)),
            Child = leftHeroStack
        };
        Grid.SetColumn(leftHeroCard, 0);
        heroGrid.Children.Add(leftHeroCard);

        var rightHeroStack = new StackPanel { Orientation = WpfOrientation.Vertical };
        rightHeroStack.Children.Add(new TextBlock
        {
            Text = "等效 API 价值估算",
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = HubPalette.Brush("#F59E0B")
        });
        rightHeroStack.Children.Add(new TextBlock
        {
            Text = string.Create(CultureInfo.InvariantCulture, $"${snap.EstimatedApiSavedUsd:F0}"),
            FontSize = 34,
            FontWeight = FontWeights.Heavy,
            Foreground = HubPalette.Brush("#FBBF24"),
            Margin = new Thickness(0, 2, 0, 2)
        });
        rightHeroStack.Children.Add(new TextBlock
        {
            Text = "订阅回本利器 · 保守参考值",
            FontSize = 10.5,
            Foreground = HubPalette.Brush("#FFFFFF", 0.58)
        });

        var rightHeroCard = new Border
        {
            Padding = new Thickness(14),
            CornerRadius = new CornerRadius(14),
            BorderBrush = HubPalette.Brush("#F59E0B", 0.45),
            BorderThickness = new Thickness(1),
            Background = new LinearGradientBrush(
                HubPalette.FromHex("#F59E0B", 0.16),
                HubPalette.FromHex("#D97706", 0.06),
                new WpfPoint(0, 0),
                new WpfPoint(1, 1)),
            Child = rightHeroStack
        };
        Grid.SetColumn(rightHeroCard, 2);
        heroGrid.Children.Add(rightHeroCard);
        content.Children.Add(heroGrid);

        // 3 KPI Pills
        var kpiGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var kpi1 = BuildKpiTile("今日 Token (自然日)", Formatters.CompactTokens(snap.TodayTotalTokens), HubPalette.Brush("#38BDF8"));
        var kpi2 = BuildKpiTile("Prompt 缓存命中", snap.CacheHitPercent is double hit ? string.Create(CultureInfo.InvariantCulture, $"{hit:F1}%") : "-", HubPalette.Brush("#34D399"));
        var kpi3 = BuildKpiTile("缓存复用 Token", Formatters.CompactTokens(snap.MonthCacheReadTokens), HubPalette.Brush("#A855F7"));

        Grid.SetColumn(kpi1, 0);
        Grid.SetColumn(kpi2, 2);
        Grid.SetColumn(kpi3, 4);
        kpiGrid.Children.Add(kpi1);
        kpiGrid.Children.Add(kpi2);
        kpiGrid.Children.Add(kpi3);
        content.Children.Add(kpiGrid);

        // 7-Day Sparkline
        if (snap.Daily7d.Count > 0)
        {
            var maxVal = Math.Max(1L, snap.Daily7d.Max(p => p.TotalTokens));
            var chartStack = new StackPanel { Orientation = WpfOrientation.Vertical };

            var chartHeader = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            chartHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            chartHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            chartHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var chartTitle = new TextBlock
            {
                Text = "近 7 天算力曲线 (自然日)",
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = HubPalette.Brush("#FFFFFF", 0.90)
            };
            Grid.SetColumn(chartTitle, 0);
            chartHeader.Children.Add(chartTitle);

            if (snap.ModelShare.HasData)
            {
                var labeled = snap.ModelShare.GeminiTokens + snap.ModelShare.ClaudeTokens + snap.ModelShare.GptTokens;
                var denom = Math.Max(1L, labeled > 0 ? labeled : snap.ModelShare.Total);
                var gPct = (int)Math.Round((double)snap.ModelShare.GeminiTokens / denom * 100.0);
                var cPct = Math.Clamp((int)Math.Round((double)snap.ModelShare.ClaudeTokens / denom * 100.0), 0, 100 - gPct);
                var mixText = new TextBlock
                {
                    Text = $"本月模型：Gemini {gPct}% · Claude {cPct}%",
                    FontSize = 10,
                    FontWeight = FontWeights.Medium,
                    Foreground = HubPalette.Brush("#FFFFFF", 0.60),
                    VerticalAlignment = WpfVerticalAlignment.Center
                };
                Grid.SetColumn(mixText, 2);
                chartHeader.Children.Add(mixText);
            }
            chartStack.Children.Add(chartHeader);

            var barsGrid = new Grid { Height = 86 };
            for (var i = 0; i < snap.Daily7d.Count; i++)
            {
                barsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var pt = snap.Daily7d[i];
                var ratio = (double)pt.TotalTokens / maxVal;
                var h = pt.TotalTokens > 0 ? Math.Max(6.0, ratio * 52.0) : 4.0;

                var colStack = new StackPanel
                {
                    Orientation = WpfOrientation.Vertical,
                    VerticalAlignment = WpfVerticalAlignment.Bottom,
                    Margin = new Thickness(4, 0, 4, 0)
                };
                colStack.Children.Add(new TextBlock
                {
                    Text = pt.TotalTokens > 0 ? Formatters.CompactTokens(pt.TotalTokens) : "-",
                    FontSize = 9,
                    Foreground = pt.IsToday ? HubPalette.Brush("#38BDF8") : HubPalette.Brush("#FFFFFF", 0.50),
                    HorizontalAlignment = WpfHorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 4)
                });
                colStack.Children.Add(new Border
                {
                    Height = h,
                    CornerRadius = new CornerRadius(4),
                    Background = pt.IsToday
                        ? new LinearGradientBrush(HubPalette.FromHex("#38BDF8"), HubPalette.FromHex("#6366F1"), 90)
                        : new LinearGradientBrush(HubPalette.FromHex("#FFFFFF", 0.38), HubPalette.FromHex("#FFFFFF", 0.16), 90),
                    Margin = new Thickness(0, 0, 0, 4)
                });
                colStack.Children.Add(new TextBlock
                {
                    Text = pt.Label,
                    FontSize = 9.5,
                    FontWeight = pt.IsToday ? FontWeights.Bold : FontWeights.Regular,
                    Foreground = pt.IsToday ? Brushes.White : HubPalette.Brush("#FFFFFF", 0.55),
                    HorizontalAlignment = WpfHorizontalAlignment.Center
                });

                Grid.SetColumn(colStack, i);
                barsGrid.Children.Add(colStack);
            }
            chartStack.Children.Add(barsGrid);

            content.Children.Add(new Border
            {
                Margin = new Thickness(0, 0, 0, 14),
                Padding = new Thickness(14),
                CornerRadius = new CornerRadius(12),
                Background = HubPalette.Brush("#FFFFFF", 0.05),
                BorderBrush = HubPalette.Brush("#FFFFFF", 0.10),
                BorderThickness = new Thickness(1),
                Child = chartStack
            });
        }

        // Branded Footer
        var footer = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var attrStack = new StackPanel { Orientation = WpfOrientation.Vertical, VerticalAlignment = WpfVerticalAlignment.Center };
        attrStack.Children.Add(new TextBlock
        {
            Text = "由 Antigravity Hub 本地生成 · 开源项目 github.com/Xkongai/antigravity-hub",
            FontSize = 8.8,
            FontWeight = FontWeights.Medium,
            Foreground = HubPalette.Brush("#FFFFFF", 0.55),
            TextWrapping = TextWrapping.Wrap
        });
        attrStack.Children.Add(new TextBlock
        {
            Text = "* 等效 API 价值按公开大模型标准单价及缓存折扣保守估算，仅供个人算力回顾参考",
            FontSize = 8.2,
            Foreground = HubPalette.Brush("#FFFFFF", 0.36),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0)
        });
        Grid.SetColumn(attrStack, 0);
        footer.Children.Add(attrStack);

        var logoEl = TryBuildBrandLogoElement(isDark: true, height: 20)
            ?? new TextBlock
            {
                Text = "小孔的AI奇异点",
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = HubPalette.Brush("#F59E0B"),
                VerticalAlignment = WpfVerticalAlignment.Center
            };
        Grid.SetColumn(logoEl, 2);
        footer.Children.Add(logoEl);
        content.Children.Add(footer);

        // Outer Card with Layered Dark Glass Gradient
        var bgGrid = new Grid();
        bgGrid.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(20),
            Background = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new(HubPalette.FromHex("#090D16"), 0.0),
                    new(HubPalette.FromHex("#121B2F"), 0.5),
                    new(HubPalette.FromHex("#0D1220"), 1.0)
                },
                new WpfPoint(0, 0),
                new WpfPoint(1, 1))
        });
        bgGrid.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(20),
            Background = new RadialGradientBrush(
                HubPalette.FromHex("#38BDF8", 0.14),
                Colors.Transparent)
            {
                GradientOrigin = new WpfPoint(0.95, 0.05),
                Center = new WpfPoint(0.95, 0.05),
                RadiusX = 0.65,
                RadiusY = 0.65
            }
        });
        bgGrid.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(20),
            Background = new RadialGradientBrush(
                HubPalette.FromHex("#F59E0B", 0.10),
                Colors.Transparent)
            {
                GradientOrigin = new WpfPoint(0.05, 0.95),
                Center = new WpfPoint(0.05, 0.95),
                RadiusX = 0.60,
                RadiusY = 0.60
            }
        });

        var padded = new Border { Padding = new Thickness(24), Child = content };
        bgGrid.Children.Add(padded);

        return new Border
        {
            Width = 520,
            CornerRadius = new CornerRadius(20),
            BorderThickness = new Thickness(1.4),
            BorderBrush = new LinearGradientBrush(
                HubPalette.FromHex("#38BDF8", 0.50),
                HubPalette.FromHex("#F59E0B", 0.50),
                new WpfPoint(0, 0),
                new WpfPoint(1, 1)),
            Background = Brushes.Transparent,
            Child = bgGrid
        };
    }

    private static UIElement BuildKpiTile(string title, string value, Brush color)
    {
        var stack = new StackPanel { Orientation = WpfOrientation.Vertical };
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 9.5,
            Foreground = HubPalette.Brush("#FFFFFF", 0.55)
        });
        stack.Children.Add(new TextBlock
        {
            Text = value,
            FontSize = 17,
            FontWeight = FontWeights.Bold,
            Foreground = color,
            Margin = new Thickness(0, 4, 0, 0)
        });

        return new Border
        {
            Padding = new Thickness(12, 10, 12, 10),
            CornerRadius = new CornerRadius(10),
            Background = HubPalette.Brush("#FFFFFF", 0.05),
            BorderBrush = HubPalette.Brush("#FFFFFF", 0.09),
            BorderThickness = new Thickness(1),
            Child = stack
        };
    }

    public static UIElement? TryBuildBrandLogoElement(bool isDark, double height)
    {
        try
        {
            var uri = new Uri(
                isDark
                    ? "pack://application:,,,/Assets/brand-logo-dark.png"
                    : "pack://application:,,,/Assets/brand-logo-light.png",
                UriKind.Absolute);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = uri;
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();

            var img = new WpfImage
            {
                Source = bmp,
                Height = height,
                Stretch = Stretch.Uniform,
                VerticalAlignment = WpfVerticalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            return img;
        }
        catch
        {
            return null;
        }
    }
}
