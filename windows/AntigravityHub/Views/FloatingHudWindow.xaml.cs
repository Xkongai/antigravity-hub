using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using AntigravityHub.Models;
using AntigravityHub.Services;
using AntigravityHub.ViewModels;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;
using WpfButton = System.Windows.Controls.Button;
using WpfButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using WpfCursors = System.Windows.Input.Cursors;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfOrientation = System.Windows.Controls.Orientation;
using WpfPoint = System.Windows.Point;
using WpfVerticalAlignment = System.Windows.VerticalAlignment;

namespace AntigravityHub.Views;

public partial class FloatingHudWindow : Window
{
    private const double OuterShadowMargin = 10.0;

    private readonly HubViewModel _vm;
    private readonly Action _onOpenControlCenter;
    private readonly Action _onToggleExpand;
    private readonly Action<HudMode> _onSwitchMode;

    private bool _isDragging;
    private Win32Interop.POINT _dragStartCursorPx;
    private double _dragStartLeft;
    private double _dragStartTop;
    private (double sx, double sy) _dragScale = (1.0, 1.0);
    private bool _isApplyingPosition;
    private string? _lastRenderSignature;
    private double _cachedWidth;
    private double _cachedHeight;

    public int HudRenderCount { get; private set; }

    public FloatingHudWindow(
        HubViewModel vm,
        Action onOpenControlCenter,
        Action onToggleExpand,
        Action<HudMode> onSwitchMode)
    {
        InitializeComponent();
        _vm = vm;
        _onOpenControlCenter = onOpenControlCenter;
        _onToggleExpand = onToggleExpand;
        _onSwitchMode = onSwitchMode;

        _vm.Settings.PropertyChanged += OnSettingsPropertyChanged;

        PreviewMouseLeftButtonDown += OnHudMouseLeftButtonDown;
        PreviewMouseMove += OnHudMouseMove;
        PreviewMouseLeftButtonUp += OnHudMouseLeftButtonUp;
    }

    protected override void OnClosed(EventArgs e)
    {
        _vm.Settings.PropertyChanged -= OnSettingsPropertyChanged;
        base.OnClosed(e);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        Win32Interop.ApplyNoActivateToolWindow(hwnd);
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Interop.WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(Win32Interop.MA_NOACTIVATE);
        }
        return IntPtr.Zero;
    }

    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsStore.HudMode)
            or nameof(SettingsStore.HudBannerStyle)
            or nameof(SettingsStore.AppearanceMode)
            or nameof(SettingsStore.IslandAnchor)
            or nameof(SettingsStore.SideRailEdge)
            or nameof(SettingsStore.OnlyShowWhenAntigravityActive)
            or nameof(SettingsStore.MaskEmailForPrivacy)
            or "")
        {
            UpdateVisibilityAndPosition();
        }
    }

    public void RefreshVisualsAndLayout() => UpdateVisibilityAndPosition();

    public void RenderPreviewToPng(
        string outPath,
        bool isDark,
        HudMode mode,
        bool expanded,
        HudBannerStyle? bannerStyleOverride = null)
    {
        var savedExpanded = _vm.HudExpanded;
        var savedMode = _vm.Settings.HudMode;
        _vm.HudExpanded = expanded;
        var pal = new HubPalette(isDark);
        var style = bannerStyleOverride ?? _vm.Settings.HudBannerStyle;
        var ui = mode == HudMode.DynamicIsland
            ? BuildTopBanner(pal, _vm.RunningInstances, style)
            : BuildSidePanel(pal, _vm.RunningInstances);
        _vm.HudExpanded = savedExpanded;
        _vm.Settings.HudMode = savedMode;

        var wrapper = new Border
        {
            Padding = new Thickness(16),
            Background = HubPalette.Brush(isDark ? "#181C26" : "#E2E8F0"),
            Child = ui
        };
        wrapper.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        var w = Math.Ceiling(wrapper.DesiredSize.Width);
        var h = Math.Ceiling(wrapper.DesiredSize.Height);
        wrapper.Arrange(new Rect(0, 0, w, h));
        wrapper.UpdateLayout();

        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)Math.Ceiling(w * 2.0),
            (int)Math.Ceiling(h * 2.0),
            192.0,
            192.0,
            PixelFormats.Pbgra32);
        rtb.Render(wrapper);

        var dir = System.IO.Path.GetDirectoryName(outPath);
        if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
        using var fs = new System.IO.FileStream(outPath, System.IO.FileMode.Create, System.IO.FileAccess.Write);
        encoder.Save(fs);
    }

    public bool RenderHudIfDirty()
    {
        var mode = _vm.Settings.HudMode;
        var running = _vm.RunningInstances;
        if (mode == HudMode.Hidden || running.Count == 0)
            return false;
        return RenderHud(mode, running);
    }

    public void UpdateVisibilityAndPosition()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(UpdateVisibilityAndPosition);
            return;
        }

        var mode = _vm.Settings.HudMode;
        var running = _vm.RunningInstances;
        if (mode == HudMode.Hidden || running.Count == 0)
        {
            if (IsVisible) Hide();
            return;
        }

        var activeWin = _vm.ActiveWindowInfo;
        var isFollowMode = _vm.Settings.HudVisibilityPolicy == HudVisibilityPolicy.FollowAntigravity;
        if (isFollowMode && activeWin?.IsSystemFrontmost != true)
        {
            if (IsVisible) Hide();
            return;
        }

        var rendered = RenderHud(mode, running);
        if (rendered || _cachedWidth <= 0 || _cachedHeight <= 0)
        {
            RootHost.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            var contentSize = RootHost.DesiredSize;
            _cachedWidth = Math.Max(contentSize.Width, (mode == HudMode.DynamicIsland ? 380 : 244) + OuterShadowMargin * 2);
            _cachedHeight = Math.Max(contentSize.Height, (mode == HudMode.DynamicIsland ? 44 : 200) + OuterShadowMargin * 2);
        }

        var width = _cachedWidth;
        var height = _cachedHeight;

        Rect workArea;
        if (isFollowMode && activeWin != null)
        {
            workArea = Win32Interop.GetWorkAreaDipsForPoint((int)activeWin.BoundsPx.MidX, (int)activeWin.BoundsPx.MidY);
        }
        else if (IsVisible)
        {
            workArea = Win32Interop.GetWorkAreaDipsForWindow(new WindowInteropHelper(this).Handle);
        }
        else
        {
            workArea = Win32Interop.GetWorkAreaDipsForCursor();
        }

        var (desiredLeft, desiredTop) = ComputeDesiredPosition(mode, isFollowMode, activeWin, workArea, width, height);
        var (clampedLeft, clampedTop) = ClampPosition(desiredLeft, desiredTop, width, height, workArea, margin: 8);

        if (!_isDragging && (double.IsNaN(Left) || Math.Abs(Left - clampedLeft) > 0.5 || Math.Abs(Top - clampedTop) > 0.5))
        {
            _isApplyingPosition = true;
            Left = clampedLeft;
            Top = clampedTop;
            _isApplyingPosition = false;
        }

        if (!IsVisible)
        {
            Show();
            Topmost = true;
        }
        else if (!Topmost)
        {
            Topmost = true;
        }
    }

    private (double left, double top) ComputeDesiredPosition(
        HudMode mode,
        bool isFollowMode,
        ActiveAntigravityWindowInfo? activeWin,
        Rect workArea,
        double width,
        double height)
    {
        if (mode == HudMode.DynamicIsland)
        {
            if (_vm.Settings.IslandAnchor == IslandAnchor.FreeDrag
                && _vm.Settings.CustomIslandLeft is double cl
                && _vm.Settings.CustomIslandTop is double ct)
            {
                return (cl, ct);
            }

            if (isFollowMode && activeWin != null)
            {
                var (sx, sy) = Win32Interop.GetScaleForPoint((int)activeWin.BoundsPx.MidX, (int)activeWin.BoundsPx.MidY);
                var winLeftDip = activeWin.BoundsPx.Left / sx;
                var winTopDip = activeWin.BoundsPx.Top / sy;
                var winRightDip = activeWin.BoundsPx.Right / sx;
                var winMidXDip = activeWin.BoundsPx.MidX / sx;

                var left = _vm.Settings.IslandAnchor == IslandAnchor.TopRight
                    ? winRightDip - width - 16
                    : winMidXDip - width / 2.0;
                var top = Math.Max(workArea.Top + 6, winTopDip + 6);
                return (left, top);
            }

            var defaultLeft = _vm.Settings.IslandAnchor == IslandAnchor.TopRight
                ? workArea.Right - width - 16
                : workArea.Left + (workArea.Width - width) / 2.0;
            return (defaultLeft, workArea.Top + 6);
        }

        // SideRail
        if (_vm.Settings.SideRailEdge == SideRailEdge.FreeDrag
            && _vm.Settings.CustomSideLeft is double sl
            && _vm.Settings.CustomSideTop is double st)
        {
            return (sl, st);
        }

        if (isFollowMode && activeWin != null)
        {
            var (sx, sy) = Win32Interop.GetScaleForPoint((int)activeWin.BoundsPx.MidX, (int)activeWin.BoundsPx.MidY);
            var winLeftDip = activeWin.BoundsPx.Left / sx;
            var winRightDip = activeWin.BoundsPx.Right / sx;
            var winMidYDip = activeWin.BoundsPx.MidY / sy;

            var top = winMidYDip - height / 2.0;
            double left;
            if (_vm.Settings.SideRailEdge == SideRailEdge.LeftEdge)
            {
                var desiredLeft = winLeftDip - width - 4;
                left = desiredLeft >= workArea.Left + 4 ? desiredLeft : winLeftDip + 8;
            }
            else
            {
                var desiredRightLeft = winRightDip + 4;
                left = desiredRightLeft + width <= workArea.Right - 4
                    ? desiredRightLeft
                    : winRightDip - width - 12;
            }
            return (left, top);
        }

        var sideLeft = _vm.Settings.SideRailEdge == SideRailEdge.LeftEdge
            ? workArea.Left + 10
            : workArea.Right - width - 10;
        var sideTop = workArea.Top + (workArea.Height - height) / 2.0;
        return (sideLeft, sideTop);
    }

    private static (double left, double top) ClampPosition(
        double left,
        double top,
        double width,
        double height,
        Rect workArea,
        double margin)
    {
        var minLeft = workArea.Left + margin - OuterShadowMargin;
        var maxLeft = Math.Max(minLeft, workArea.Right - width - margin + OuterShadowMargin);
        var minTop = workArea.Top + margin - OuterShadowMargin;
        var maxTop = Math.Max(minTop, workArea.Bottom - height - margin + OuterShadowMargin);
        return (Math.Clamp(left, minLeft, maxLeft), Math.Clamp(top, minTop, maxTop));
    }

    // MARK: - Drag Handling

    private void OnHudMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsInsideButton(e.OriginalSource as DependencyObject))
            return;

        if (!Win32Interop.GetCursorPos(out var pt))
            return;

        _isDragging = true;
        _dragStartCursorPx = pt;
        _dragStartLeft = Left;
        _dragStartTop = Top;
        _dragScale = Win32Interop.GetScaleForPoint(pt.X, pt.Y);
        CaptureMouse();
        e.Handled = true;
    }

    private void OnHudMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDragging || _isApplyingPosition) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            FinishDrag();
            return;
        }
        if (!Win32Interop.GetCursorPos(out var pt)) return;

        var dx = (pt.X - _dragStartCursorPx.X) / _dragScale.sx;
        var dy = (pt.Y - _dragStartCursorPx.Y) / _dragScale.sy;
        Left = _dragStartLeft + dx;
        Top = _dragStartTop + dy;
    }

    private void OnHudMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        FinishDrag();
        e.Handled = true;
    }

    private void FinishDrag()
    {
        _isDragging = false;
        if (IsMouseCaptured) ReleaseMouseCapture();

        var dx = Math.Abs(Left - _dragStartLeft);
        var dy = Math.Abs(Top - _dragStartTop);
        if (dx < 2 && dy < 2) return;

        if (_vm.Settings.HudMode == HudMode.DynamicIsland)
        {
            _vm.Settings.IslandAnchor = IslandAnchor.FreeDrag;
            _vm.Settings.CustomIslandLeft = Left;
            _vm.Settings.CustomIslandTop = Top;
        }
        else if (_vm.Settings.HudMode == HudMode.SideRail)
        {
            _vm.Settings.SideRailEdge = SideRailEdge.FreeDrag;
            _vm.Settings.CustomSideLeft = Left;
            _vm.Settings.CustomSideTop = Top;
        }
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        var cur = source;
        while (cur != null)
        {
            if (cur is WpfButtonBase) return true;
            cur = VisualTreeHelper.GetParent(cur);
        }
        return false;
    }

    // MARK: - Rendering (1:1 Visual Parity with FloatingHUDView.swift)

    private bool RenderHud(HudMode mode, IReadOnlyList<AntigravityInstanceState> running)
    {
        var isDark = HubPalette.ResolveIsDark(_vm.Settings.AppearanceMode);
        var bannerStyle = _vm.Settings.HudBannerStyle;
        var sig = BuildRenderSignature(mode, isDark, bannerStyle, running);
        if (sig == _lastRenderSignature && RootHost.Children.Count > 0)
        {
            return false;
        }

        _lastRenderSignature = sig;
        var pal = new HubPalette(isDark);

        RootHost.Children.Clear();
        UIElement content = mode == HudMode.DynamicIsland
            ? BuildTopBanner(pal, running, bannerStyle)
            : BuildSidePanel(pal, running);
        RootHost.Children.Add(content);
        HudRenderCount++;
        return true;
    }

    private string BuildRenderSignature(
        HudMode mode,
        bool isDark,
        HudBannerStyle bannerStyle,
        IReadOnlyList<AntigravityInstanceState> running)
    {
        var sb = new System.Text.StringBuilder(256);
        sb.Append((int)mode).Append('|').Append(isDark ? '1' : '0').Append('|').Append((int)bannerStyle).Append('|')
          .Append(_vm.HudExpanded ? '1' : '0').Append('|')
          .Append((int)_vm.Settings.HudVisibilityPolicy).Append('|')
          .Append(_vm.Settings.MaskEmailForPrivacy ? '1' : '0').Append('|')
          .Append(running.Count);

        if (mode == HudMode.DynamicIsland && !_vm.HudExpanded)
        {
            var active = _vm.FocusedRunningInstance ?? running[0];
            AppendInstanceHudSignature(sb, active, includeResetText: false);
        }
        else
        {
            foreach (var inst in running)
            {
                AppendInstanceHudSignature(sb, inst, includeResetText: true);
            }
        }
        return sb.ToString();
    }

    private void AppendInstanceHudSignature(System.Text.StringBuilder sb, AntigravityInstanceState inst, bool includeResetText)
    {
        var q = inst.OfficialQuota;
        sb.Append('#').Append(inst.Id)
          .Append('|').Append(inst.AppDisplayName)
          .Append('|').Append(inst.IsFrontmostAntigravity ? '1' : '0')
          .Append('|').Append(inst.AccentHex)
          .Append('|').Append(inst.TierBadgeText)
          .Append('|').Append(inst.DisplayEmail(_vm.Settings.MaskEmailForPrivacy) ?? string.Empty)
          .Append('|').Append((int)q.Status)
          .Append('|').Append(q.StatusMessage ?? string.Empty)
          .Append('|').Append(q.PlanDisplayName ?? string.Empty)
          .Append('|').Append(Formatters.CompactTokens(inst.Metrics.TodayTotalIO))
          .Append('|').Append(Formatters.CompactTokens(inst.Metrics.MonthTotalIO))
          .Append('|').Append(inst.Metrics.TodayCacheHitPercent is double hit ? (int)Math.Round(hit) : -1);

        AppendBucketSignature(sb, q.Gemini5h, includeResetText);
        AppendBucketSignature(sb, q.GeminiWeekly, includeResetText);
        AppendBucketSignature(sb, q.ClaudeGpt5h, includeResetText);
        AppendBucketSignature(sb, q.ClaudeGptWeekly, includeResetText);
    }

    private static void AppendBucketSignature(System.Text.StringBuilder sb, QuotaBucket? b, bool includeResetText)
    {
        if (b == null)
        {
            sb.Append("|null");
            return;
        }
        sb.Append('|').Append(Formatters.QuotaPercent(b.RemainingPercent));
        if (includeResetText) sb.Append('@').Append(b.ResetText);
    }

    public static Brush BuildTopBannerBackgroundBrush(HubPalette pal, Color accentColor, HudBannerStyle style)
    {
        if (style == HudBannerStyle.Solid)
        {
            return pal.HudSurface;
        }

        var baseColor = pal.HudSurface.Color;
        var tintStart = HubPalette.BlendOpaque(accentColor, pal.IsDark ? 0.22 : 0.14, baseColor);
        var grad = new LinearGradientBrush(
            new GradientStopCollection
            {
                new(tintStart, 0.0),
                new(baseColor, 0.58)
            },
            new WpfPoint(0, 0.5),
            new WpfPoint(1, 0.5));
        grad.Freeze();
        return grad;
    }

    public static Brush BuildTopBannerBorderBrush(HubPalette pal, Color accentColor, HudBannerStyle style)
    {
        if (style == HudBannerStyle.Solid)
        {
            return pal.IsDark ? HubPalette.Brush("#334155") : HubPalette.Brush("#CBD5E1");
        }

        var borderColor = HubPalette.BlendOpaque(accentColor, pal.IsDark ? 0.58 : 0.55, pal.HudSurface.Color);
        var b = new SolidColorBrush(borderColor);
        b.Freeze();
        return b;
    }

    private UIElement BuildTopBanner(HubPalette pal, IReadOnlyList<AntigravityInstanceState> running, HudBannerStyle bannerStyle)
    {
        var active = _vm.FocusedRunningInstance ?? running[0];
        var accentColor = HubPalette.FromHex(active.AccentHex);
        var accentBrush = HubPalette.Brush(active.AccentHex);
        var q = active.OfficialQuota;

        var outerStack = new StackPanel
        {
            Orientation = WpfOrientation.Vertical,
            HorizontalAlignment = WpfHorizontalAlignment.Center
        };

        // Top pill capsule
        var pillRow = new StackPanel
        {
            Orientation = WpfOrientation.Horizontal,
            VerticalAlignment = WpfVerticalAlignment.Center
        };

        // Grip icon
        pillRow.Children.Add(new TextBlock
        {
            Text = "≡",
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            Foreground = pal.TextFaint,
            VerticalAlignment = WpfVerticalAlignment.Center,
            Margin = new Thickness(0, 0, 7, 1),
            ToolTip = "按住可自由拖动横幅位置"
        });

        // Green status dot
        pillRow.Children.Add(new Ellipse
        {
            Width = 7,
            Height = 7,
            Fill = pal.GreenStatus,
            VerticalAlignment = WpfVerticalAlignment.Center,
            Margin = new Thickness(0, 0, 7, 0)
        });

        // Tier badge capsule
        pillRow.Children.Add(new Border
        {
            Background = accentBrush,
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(7, 2, 7, 2),
            Margin = new Thickness(0, 0, 7, 0),
            VerticalAlignment = WpfVerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = active.TierBadgeText,
                FontSize = 9.5,
                FontWeight = FontWeights.Heavy,
                Foreground = Brushes.Black
            }
        });

        // Masked email or app display name
        var labelText = active.DisplayEmail(_vm.Settings.MaskEmailForPrivacy) ?? active.AppDisplayName;
        pillRow.Children.Add(new TextBlock
        {
            Text = labelText,
            FontSize = 10.5,
            FontWeight = FontWeights.Medium,
            Foreground = pal.TextPrimary,
            VerticalAlignment = WpfVerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
            MaxWidth = 175,
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        pillRow.Children.Add(CreateVerticalDivider(pal));

        // Official quota section
        if (q.Status == OfficialQuotaStatusKind.Loaded)
        {
            if (q.Gemini5h != null || q.GeminiWeekly != null)
            {
                var gemRow = new StackPanel
                {
                    Orientation = WpfOrientation.Horizontal,
                    VerticalAlignment = WpfVerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0)
                };
                gemRow.Children.Add(new TextBlock
                {
                    Text = "Gemini",
                    FontSize = 10,
                    FontWeight = FontWeights.Medium,
                    Foreground = pal.TextMuted,
                    VerticalAlignment = WpfVerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 5, 0)
                });
                if (q.Gemini5h != null)
                    gemRow.Children.Add(CreateQuotaTag(pal, "5h", q.Gemini5h.RemainingPercent));
                if (q.GeminiWeekly != null)
                    gemRow.Children.Add(CreateQuotaTag(pal, "周", q.GeminiWeekly.RemainingPercent, leftMargin: 5));
                pillRow.Children.Add(gemRow);
            }

            if (q.ClaudeGptWeekly != null)
            {
                pillRow.Children.Add(new Border { Width = 8 });
                pillRow.Children.Add(CreateVerticalDivider(pal));
                var claudeRow = new StackPanel
                {
                    Orientation = WpfOrientation.Horizontal,
                    VerticalAlignment = WpfVerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0)
                };
                claudeRow.Children.Add(new TextBlock
                {
                    Text = "Claude",
                    FontSize = 10,
                    FontWeight = FontWeights.Medium,
                    Foreground = pal.TextMuted,
                    VerticalAlignment = WpfVerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 4, 0)
                });
                claudeRow.Children.Add(CreateQuotaTag(pal, "周", q.ClaudeGptWeekly.RemainingPercent));
                pillRow.Children.Add(claudeRow);
            }
        }
        else if (q.Status == OfficialQuotaStatusKind.Loading)
        {
            pillRow.Children.Add(new TextBlock
            {
                Text = "自动同步额度中...",
                FontSize = 10,
                Foreground = pal.TextMuted,
                VerticalAlignment = WpfVerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            });
        }
        else if (q.Status == OfficialQuotaStatusKind.NeedsLogin)
        {
            var loginBtn = CreateFlatButton(
                "请先登录账号",
                pal,
                HubPalette.Brush("#F59E0B"),
                Brushes.Black,
                new CornerRadius(999),
                new Thickness(8, 2.5, 8, 2.5),
                () => _vm.OpenLoginForInstance(active),
                tone: ButtonTone.Vibrant);
            loginBtn.Margin = new Thickness(8, 0, 0, 0);
            loginBtn.ToolTip = "该客户端尚未登录 Google 账号，点击打开客户端登录后将全自动同步";
            pillRow.Children.Add(loginBtn);
        }
        else if (q.Status == OfficialQuotaStatusKind.CliOutdated)
        {
            pillRow.Children.Add(new TextBlock
            {
                Text = "agy需升级",
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.AmberAccent,
                VerticalAlignment = WpfVerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
                ToolTip = q.StatusMessage
            });
        }
        else
        {
            var retryBtn = CreateFlatButton(
                "↻ 重连额度",
                pal,
                pal.ControlSurface,
                pal.TextSecondary,
                new CornerRadius(999),
                new Thickness(7, 2.5, 7, 2.5),
                () => _vm.RefreshOfficialQuotas(force: true));
            retryBtn.Margin = new Thickness(8, 0, 0, 0);
            pillRow.Children.Add(retryBtn);
        }

        pillRow.Children.Add(new Border { Width = 8 });
        pillRow.Children.Add(CreateVerticalDivider(pal));

        // Today & Month tokens
        var tokenGroup = new StackPanel
        {
            Orientation = WpfOrientation.Horizontal,
            VerticalAlignment = WpfVerticalAlignment.Center,
            Margin = new Thickness(8, 0, 8, 0)
        };
        tokenGroup.Children.Add(CreateCompactTokenLabel(pal, "今", Formatters.CompactTokens(active.Metrics.TodayTotalIO), pal.SkyAccent, "今日 Token（自然日 00:00 至今）"));
        tokenGroup.Children.Add(new Border { Width = 7 });
        tokenGroup.Children.Add(CreateCompactTokenLabel(pal, "月", Formatters.CompactTokens(active.Metrics.MonthTotalIO), pal.AmberAccent, "本月 Token（自然月 1 日至今）"));
        pillRow.Children.Add(tokenGroup);

        // Expand / Collapse button + running count (shape-matched capsule or circle)
        WpfButton expandBtn;
        if (running.Count > 1)
        {
            var multiContent = new StackPanel
            {
                Orientation = WpfOrientation.Horizontal,
                VerticalAlignment = WpfVerticalAlignment.Center
            };
            multiContent.Children.Add(new TextBlock
            {
                Text = running.Count.ToString(),
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                Foreground = pal.TextPrimary,
                Margin = new Thickness(2, 0, 4, 0),
                VerticalAlignment = WpfVerticalAlignment.Center
            });
            multiContent.Children.Add(new TextBlock
            {
                Text = _vm.HudExpanded ? "▲" : "▼",
                FontSize = 8.5,
                Foreground = pal.TextSecondary,
                VerticalAlignment = WpfVerticalAlignment.Center
            });
            expandBtn = UiChromeHelper.CreateShapeButton(
                multiContent,
                pal,
                pal.ControlSurface,
                new CornerRadius(999),
                new Thickness(6, 2, 6, 2),
                _onToggleExpand,
                ButtonTone.Neutral,
                tooltip: "展开 2×2 官方额度详情与倒计时");
        }
        else
        {
            var chevron = new TextBlock
            {
                Text = _vm.HudExpanded ? "▲" : "▼",
                FontSize = 8.5,
                Foreground = pal.TextSecondary,
                HorizontalAlignment = WpfHorizontalAlignment.Center,
                VerticalAlignment = WpfVerticalAlignment.Center
            };
            expandBtn = UiChromeHelper.CreateShapeButton(
                chevron,
                pal,
                pal.ControlSurface,
                new CornerRadius(9),
                new Thickness(0),
                _onToggleExpand,
                ButtonTone.Neutral,
                width: 18,
                height: 18,
                tooltip: "展开 2×2 官方额度详情与倒计时");
        }
        pillRow.Children.Add(expandBtn);

        var pillBg = BuildTopBannerBackgroundBrush(pal, accentColor, bannerStyle);
        var pillBorderBrush = BuildTopBannerBorderBrush(pal, accentColor, bannerStyle);

        var pillBorder = new Border
        {
            Height = 36,
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(12, 4, 10, 4),
            Background = pillBg,
            BorderBrush = pillBorderBrush,
            BorderThickness = new Thickness(1.2),
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            Child = pillRow,
            Effect = CreateCardShadow(pal)
        };
        outerStack.Children.Add(pillBorder);

        if (_vm.HudExpanded)
        {
            var dropdownStack = new StackPanel { Orientation = WpfOrientation.Vertical };
            foreach (var inst in running)
            {
                dropdownStack.Children.Add(BuildExpandedRunningRow(pal, inst, running.Count > 1));
            }

            // Bottom action row
            var actionGrid = new Grid { Margin = new Thickness(2, 4, 2, 0) };
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var switchBtn = CreateFlatButton(
                "◫ 切侧边面板",
                pal,
                Brushes.Transparent,
                pal.TextSecondary,
                new CornerRadius(6),
                new Thickness(6, 3, 6, 3),
                () => _onSwitchMode(HudMode.SideRail));
            Grid.SetColumn(switchBtn, 0);
            actionGrid.Children.Add(switchBtn);

            var isPinned = _vm.Settings.HudVisibilityPolicy == HudVisibilityPolicy.AlwaysOnTop;
            var pinPolicyBtn = CreateFlatButton(
                isPinned ? "📌 全局置顶中" : "▣ 跟随窗口中",
                pal,
                isPinned
                    ? HubPalette.Brush("#F59E0B", 0.16)
                    : pal.ControlSurface,
                isPinned ? pal.AmberAccent : pal.TextSecondary,
                new CornerRadius(999),
                new Thickness(8, 3, 8, 3),
                () =>
                {
                    _vm.Settings.HudVisibilityPolicy = isPinned
                        ? HudVisibilityPolicy.FollowAntigravity
                        : HudVisibilityPolicy.AlwaysOnTop;
                    _vm.NotifyHudSettingsChanged();
                });
            pinPolicyBtn.ToolTip = "点击切换：跟随 Antigravity 窗口 / 全局始终置顶";
            Grid.SetColumn(pinPolicyBtn, 2);
            actionGrid.Children.Add(pinPolicyBtn);

            var openCcBtn = CreateFlatButton(
                "⚙ 打开工作台",
                pal,
                Brushes.Transparent,
                pal.SkyAccent,
                new CornerRadius(6),
                new Thickness(6, 3, 6, 3),
                _onOpenControlCenter);
            Grid.SetColumn(openCcBtn, 4);
            actionGrid.Children.Add(openCcBtn);

            dropdownStack.Children.Add(actionGrid);

            var dropdownBorder = new Border
            {
                Width = 468,
                Margin = new Thickness(0, 6, 0, 0),
                Padding = new Thickness(11),
                CornerRadius = new CornerRadius(12),
                Background = pal.HudExpandedSurface,
                BorderBrush = pal.Border,
                BorderThickness = new Thickness(1),
                Child = dropdownStack,
                Effect = CreateCardShadow(pal)
            };
            outerStack.Children.Add(dropdownBorder);
        }

        return outerStack;
    }

    private UIElement BuildExpandedRunningRow(HubPalette pal, AntigravityInstanceState inst, bool isMulti)
    {
        var q = inst.OfficialQuota;
        var accentColor = HubPalette.FromHex(inst.AccentHex);
        var accentBrush = HubPalette.Brush(inst.AccentHex);

        var rowStack = new StackPanel { Orientation = WpfOrientation.Vertical };

        // Header row
        var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftTitle = new StackPanel { Orientation = WpfOrientation.Horizontal, VerticalAlignment = WpfVerticalAlignment.Center };
        leftTitle.Children.Add(new Ellipse
        {
            Width = 6.5,
            Height = 6.5,
            Fill = pal.GreenStatus,
            VerticalAlignment = WpfVerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0)
        });
        leftTitle.Children.Add(new TextBlock
        {
            Text = inst.AppDisplayName,
            FontSize = 11.5,
            FontWeight = FontWeights.Bold,
            Foreground = pal.TextPrimary,
            VerticalAlignment = WpfVerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0)
        });
        if (!string.IsNullOrEmpty(q.PlanDisplayName))
        {
            leftTitle.Children.Add(new Border
            {
                Background = accentBrush,
                CornerRadius = new CornerRadius(999),
                Padding = new Thickness(6, 1.5, 6, 1.5),
                VerticalAlignment = WpfVerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = q.PlanDisplayName,
                    FontSize = 9,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.Black
                }
            });
        }
        Grid.SetColumn(leftTitle, 0);
        headerGrid.Children.Add(leftTitle);

        if (inst.DisplayEmail(_vm.Settings.MaskEmailForPrivacy) is string email)
        {
            var emailTxt = new TextBlock
            {
                Text = email,
                FontSize = 10,
                FontFamily = new FontFamily("Consolas"),
                Foreground = pal.TextMuted,
                VerticalAlignment = WpfVerticalAlignment.Center
            };
            Grid.SetColumn(emailTxt, 2);
            headerGrid.Children.Add(emailTxt);
        }
        rowStack.Children.Add(headerGrid);

        // 2x2 Official Quota Bars Grid
        if (q.Status == OfficialQuotaStatusKind.Loaded)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var hasRow1 = q.Gemini5h != null || q.GeminiWeekly != null;
            var hasRow2 = q.ClaudeGpt5h != null || q.ClaudeGptWeekly != null;

            if (hasRow1)
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            if (hasRow1 && hasRow2)
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            if (hasRow2)
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            if (q.Gemini5h != null)
            {
                var b = BuildMiniBar(pal, "Gemini 5h", q.Gemini5h);
                Grid.SetRow(b, 0);
                Grid.SetColumn(b, 0);
                grid.Children.Add(b);
            }
            if (q.GeminiWeekly != null)
            {
                var b = BuildMiniBar(pal, "Gemini 周", q.GeminiWeekly);
                Grid.SetRow(b, 0);
                Grid.SetColumn(b, 2);
                grid.Children.Add(b);
            }

            var row2Idx = hasRow1 ? 2 : 0;
            if (q.ClaudeGpt5h != null)
            {
                var b = BuildMiniBar(pal, "Claude/GPT 5h", q.ClaudeGpt5h);
                Grid.SetRow(b, row2Idx);
                Grid.SetColumn(b, 0);
                grid.Children.Add(b);
            }
            if (q.ClaudeGptWeekly != null)
            {
                var b = BuildMiniBar(pal, "Claude/GPT 周", q.ClaudeGptWeekly);
                Grid.SetRow(b, row2Idx);
                Grid.SetColumn(b, 2);
                grid.Children.Add(b);
            }

            rowStack.Children.Add(grid);
        }
        else if (q.Status == OfficialQuotaStatusKind.NeedsLogin)
        {
            var warnGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            warnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            warnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var msg = new TextBlock
            {
                Text = "该客户端尚未登录 Google 账号，登录后将自动同步额度",
                FontSize = 9.5,
                Foreground = pal.AmberAccent,
                VerticalAlignment = WpfVerticalAlignment.Center
            };
            Grid.SetColumn(msg, 0);
            warnGrid.Children.Add(msg);

            var btn = CreateFlatButton(
                "去登录",
                pal,
                HubPalette.Brush("#F59E0B"),
                Brushes.Black,
                new CornerRadius(5),
                new Thickness(8, 3, 8, 3),
                () => _vm.OpenLoginForInstance(inst),
                tone: ButtonTone.Vibrant);
            Grid.SetColumn(btn, 1);
            warnGrid.Children.Add(btn);
            rowStack.Children.Add(warnGrid);
        }
        else if (q.Status == OfficialQuotaStatusKind.Loading)
        {
            rowStack.Children.Add(new TextBlock
            {
                Text = "正在自动同步官方额度...",
                FontSize = 9.5,
                Foreground = pal.TextMuted,
                Margin = new Thickness(0, 0, 0, 6)
            });
        }
        else
        {
            rowStack.Children.Add(new TextBlock
            {
                Text = q.StatusMessage ?? "官方额度同步中...",
                FontSize = 9.5,
                Foreground = pal.TextMuted,
                Margin = new Thickness(0, 0, 0, 6)
            });
        }

        // Bottom token & switch row
        var footerGrid = new Grid();
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var tokenSummary = new TextBlock
        {
            Text = $"今日 Token(自然日) {Formatters.CompactTokens(inst.Metrics.TodayTotalIO)}  ·  本月(自然月) {Formatters.CompactTokens(inst.Metrics.MonthTotalIO)}",
            FontSize = 9.5,
            Foreground = pal.TextMuted,
            VerticalAlignment = WpfVerticalAlignment.Center
        };
        Grid.SetColumn(tokenSummary, 0);
        footerGrid.Children.Add(tokenSummary);

        if (isMulti)
        {
            var focusBtn = CreateFlatButton(
                "切窗口 →",
                pal,
                Brushes.Transparent,
                pal.SkyAccent,
                new CornerRadius(5),
                new Thickness(5, 2, 5, 2),
                () => _vm.FocusOrLaunch(inst));
            Grid.SetColumn(focusBtn, 1);
            footerGrid.Children.Add(focusBtn);
        }
        else if (inst.Metrics.TodayCacheHitPercent is double hit)
        {
            var cacheTxt = new TextBlock
            {
                Text = $"缓存 {(int)Math.Round(hit)}%",
                FontSize = 9.5,
                FontWeight = FontWeights.Medium,
                Foreground = pal.EmeraldAccent,
                VerticalAlignment = WpfVerticalAlignment.Center
            };
            Grid.SetColumn(cacheTxt, 1);
            footerGrid.Children.Add(cacheTxt);
        }

        rowStack.Children.Add(footerGrid);

        return new Border
        {
            Margin = new Thickness(0, 0, 0, 6),
            Padding = new Thickness(9),
            CornerRadius = new CornerRadius(9),
            Background = inst.IsFrontmostAntigravity
                ? new SolidColorBrush(HubPalette.BlendOpaque(accentColor, pal.IsDark ? 0.16 : 0.08, pal.HudExpandedSurface.Color))
                : pal.CardSurface,
            BorderBrush = inst.IsFrontmostAntigravity
                ? new SolidColorBrush(HubPalette.BlendOpaque(accentColor, 0.65, pal.HudExpandedSurface.Color))
                : pal.SubtleBorder,
            BorderThickness = new Thickness(1),
            Child = rowStack
        };
    }

    private static UIElement BuildMiniBar(HubPalette pal, string label, QuotaBucket bucket)
    {
        var barBrush = pal.QuotaColor(bucket.RemainingPercent);
        var frac = Math.Clamp(bucket.RemainingPercent / 100.0, 0.0, 1.0);

        var stack = new StackPanel { Orientation = WpfOrientation.Vertical };
        var topRow = new Grid { Margin = new Thickness(0, 0, 0, 3) };
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var labelTxt = new TextBlock
        {
            Text = label,
            FontSize = 9.5,
            FontWeight = FontWeights.Medium,
            Foreground = pal.TextSecondary,
            VerticalAlignment = WpfVerticalAlignment.Center
        };
        Grid.SetColumn(labelTxt, 0);
        topRow.Children.Add(labelTxt);

        var resetTxt = new TextBlock
        {
            Text = bucket.ResetText,
            FontSize = 8.5,
            Foreground = pal.TextMuted,
            VerticalAlignment = WpfVerticalAlignment.Center,
            Margin = new Thickness(4, 0, 4, 0)
        };
        Grid.SetColumn(resetTxt, 2);
        topRow.Children.Add(resetTxt);

        var pctTxt = new TextBlock
        {
            Text = Formatters.QuotaPercent(bucket.RemainingPercent),
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Foreground = barBrush,
            VerticalAlignment = WpfVerticalAlignment.Center
        };
        Grid.SetColumn(pctTxt, 3);
        topRow.Children.Add(pctTxt);

        stack.Children.Add(topRow);
        stack.Children.Add(BuildProgressTrack(pal.BarTrack, barBrush, frac, 4.5));
        return stack;
    }

    private UIElement BuildSidePanel(HubPalette pal, IReadOnlyList<AntigravityInstanceState> running)
    {
        var stack = new StackPanel { Orientation = WpfOrientation.Vertical };

        // Header
        var header = new Grid { Margin = new Thickness(2, 0, 2, 8) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleGroup = new StackPanel { Orientation = WpfOrientation.Horizontal, VerticalAlignment = WpfVerticalAlignment.Center };
        titleGroup.Children.Add(new TextBlock
        {
            Text = "≡",
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            Foreground = pal.TextFaint,
            Margin = new Thickness(0, 0, 6, 1),
            VerticalAlignment = WpfVerticalAlignment.Center,
            ToolTip = "按住可自由拖动侧边面板"
        });
        titleGroup.Children.Add(new Border
        {
            Width = 14,
            Height = 14,
            CornerRadius = new CornerRadius(4),
            Margin = new Thickness(0, 0, 6, 0),
            Background = new LinearGradientBrush(
                HubPalette.FromHex("#38BDF8"),
                HubPalette.FromHex("#F59E0B"),
                45),
            Child = new TextBlock
            {
                Text = "A",
                FontSize = 8.5,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = WpfHorizontalAlignment.Center,
                VerticalAlignment = WpfVerticalAlignment.Center
            }
        });
        titleGroup.Children.Add(new TextBlock
        {
            Text = "Antigravity Hub",
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Foreground = pal.TextPrimary,
            VerticalAlignment = WpfVerticalAlignment.Center
        });
        Grid.SetColumn(titleGroup, 0);
        header.Children.Add(titleGroup);

        if (running.Count > 1)
        {
            var runTxt = new TextBlock
            {
                Text = $"{running.Count} 运行中",
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.GreenStatus,
                VerticalAlignment = WpfVerticalAlignment.Center
            };
            Grid.SetColumn(runTxt, 2);
            header.Children.Add(runTxt);
        }
        stack.Children.Add(header);

        foreach (var inst in running)
        {
            stack.Children.Add(BuildSideInstanceCard(pal, inst, running.Count > 1));
        }

        stack.Children.Add(new Border
        {
            Height = 1,
            Background = pal.DividerBrush,
            Margin = new Thickness(0, 4, 0, 8)
        });

        var bottomGrid = new Grid();
        bottomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bottomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bottomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var toTopBtn = CreateFlatButton(
            "⬒ 切顶部横幅",
            pal,
            Brushes.Transparent,
            pal.TextSecondary,
            new CornerRadius(6),
            new Thickness(5, 2, 5, 2),
            () => _onSwitchMode(HudMode.DynamicIsland));
        Grid.SetColumn(toTopBtn, 0);
        bottomGrid.Children.Add(toTopBtn);

        var openCcBtn = CreateFlatButton(
            "⚙ 工作台",
            pal,
            Brushes.Transparent,
            pal.SkyAccent,
            new CornerRadius(6),
            new Thickness(5, 2, 5, 2),
            _onOpenControlCenter);
        Grid.SetColumn(openCcBtn, 2);
        bottomGrid.Children.Add(openCcBtn);

        stack.Children.Add(bottomGrid);

        return new Border
        {
            Width = 248,
            Padding = new Thickness(11),
            CornerRadius = new CornerRadius(14),
            Background = pal.HudSurface,
            BorderBrush = pal.Border,
            BorderThickness = new Thickness(1.1),
            Child = stack,
            Effect = CreateCardShadow(pal)
        };
    }

    private UIElement BuildSideInstanceCard(HubPalette pal, AntigravityInstanceState inst, bool isMulti)
    {
        var q = inst.OfficialQuota;
        var accentColor = HubPalette.FromHex(inst.AccentHex);
        var accentBrush = HubPalette.Brush(inst.AccentHex);

        var cardStack = new StackPanel { Orientation = WpfOrientation.Vertical };

        // Header button (focus window when multi)
        var titleGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var nameRow = new StackPanel { Orientation = WpfOrientation.Horizontal, VerticalAlignment = WpfVerticalAlignment.Center };
        nameRow.Children.Add(new Ellipse
        {
            Width = 6.5,
            Height = 6.5,
            Fill = pal.GreenStatus,
            Margin = new Thickness(0, 0, 5, 0),
            VerticalAlignment = WpfVerticalAlignment.Center
        });
        nameRow.Children.Add(new TextBlock
        {
            Text = inst.AppDisplayName,
            FontSize = 11.5,
            FontWeight = FontWeights.Bold,
            Foreground = pal.TextPrimary,
            MaxWidth = 128,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        Grid.SetColumn(nameRow, 0);
        titleGrid.Children.Add(nameRow);

        var badge = new Border
        {
            Background = accentBrush,
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(6, 1.5, 6, 1.5),
            Child = new TextBlock
            {
                Text = inst.TierBadgeText,
                FontSize = 8.5,
                FontWeight = FontWeights.Heavy,
                Foreground = Brushes.Black
            }
        };
        Grid.SetColumn(badge, 2);
        titleGrid.Children.Add(badge);

        var headerStack = new StackPanel { Orientation = WpfOrientation.Vertical };
        headerStack.Children.Add(titleGrid);

        if (inst.DisplayEmail(_vm.Settings.MaskEmailForPrivacy) is string email)
        {
            headerStack.Children.Add(new TextBlock
            {
                Text = email,
                FontSize = 9.5,
                FontFamily = new FontFamily("Consolas"),
                Foreground = pal.TextMuted,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 6)
            });
        }
        else
        {
            headerStack.Margin = new Thickness(0, 0, 0, 4);
        }

        if (isMulti)
        {
            var focusHeaderBtn = UiChromeHelper.CreateShapeButton(
                headerStack,
                pal,
                Brushes.Transparent,
                new CornerRadius(7),
                new Thickness(4, 3, 4, 3),
                () => _vm.FocusOrLaunch(inst),
                ButtonTone.Neutral,
                stretchHorizontal: true,
                tooltip: "点击聚焦此 Antigravity 窗口");
            focusHeaderBtn.Margin = new Thickness(-4, -3, -4, 0);
            cardStack.Children.Add(focusHeaderBtn);
        }
        else
        {
            cardStack.Children.Add(headerStack);
        }

        if (q.Status == OfficialQuotaStatusKind.Loaded)
        {
            var rows = new StackPanel { Orientation = WpfOrientation.Vertical, Margin = new Thickness(0, 0, 0, 6) };
            if (q.Gemini5h != null) rows.Children.Add(BuildSideQuotaRow(pal, "Gemini 5h", q.Gemini5h));
            if (q.GeminiWeekly != null) rows.Children.Add(BuildSideQuotaRow(pal, "Gemini 周", q.GeminiWeekly));
            if (q.ClaudeGpt5h != null) rows.Children.Add(BuildSideQuotaRow(pal, "Claude 5h", q.ClaudeGpt5h));
            if (q.ClaudeGptWeekly != null) rows.Children.Add(BuildSideQuotaRow(pal, "Claude 周", q.ClaudeGptWeekly));
            cardStack.Children.Add(rows);
        }
        else if (q.Status == OfficialQuotaStatusKind.Loading)
        {
            cardStack.Children.Add(new TextBlock
            {
                Text = "正在自动同步官方额度...",
                FontSize = 10,
                Foreground = pal.TextMuted,
                Margin = new Thickness(0, 0, 0, 6)
            });
        }
        else if (q.Status == OfficialQuotaStatusKind.NeedsLogin)
        {
            var btn = CreateFlatButton(
                "去客户端登录 Google 账号",
                pal,
                HubPalette.Brush("#F59E0B"),
                Brushes.Black,
                new CornerRadius(6),
                new Thickness(8, 5, 8, 5),
                () => _vm.OpenLoginForInstance(inst),
                tone: ButtonTone.Vibrant,
                stretchHorizontal: true);
            btn.Margin = new Thickness(0, 0, 0, 6);
            cardStack.Children.Add(btn);
        }
        else
        {
            var btn = CreateFlatButton(
                "↻ 点击重试同步额度",
                pal,
                pal.ControlSurface,
                pal.TextSecondary,
                new CornerRadius(6),
                new Thickness(8, 5, 8, 5),
                () => _vm.RefreshOfficialQuotas(force: true),
                stretchHorizontal: true);
            btn.Margin = new Thickness(0, 0, 0, 6);
            cardStack.Children.Add(btn);
        }

        cardStack.Children.Add(new Border
        {
            Height = 1,
            Background = pal.DividerBrush,
            Margin = new Thickness(0, 0, 0, 6)
        });

        var tokenRow = new Grid();
        tokenRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tokenRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var leftTok = new StackPanel { Orientation = WpfOrientation.Vertical };
        leftTok.Children.Add(new TextBlock { Text = "今日 Token", FontSize = 9, FontWeight = FontWeights.SemiBold, Foreground = pal.TextSecondary });
        leftTok.Children.Add(new TextBlock { Text = "(自然日)", FontSize = 8, Foreground = pal.TextMuted });
        leftTok.Children.Add(new TextBlock
        {
            Text = Formatters.CompactTokens(inst.Metrics.TodayTotalIO),
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Foreground = pal.SkyAccent,
            Margin = new Thickness(0, 1, 0, 0)
        });
        Grid.SetColumn(leftTok, 0);
        tokenRow.Children.Add(leftTok);

        var rightTok = new StackPanel
        {
            Orientation = WpfOrientation.Vertical,
            HorizontalAlignment = WpfHorizontalAlignment.Right
        };
        rightTok.Children.Add(new TextBlock
        {
            Text = "本月 Token",
            FontSize = 9,
            FontWeight = FontWeights.SemiBold,
            Foreground = pal.TextSecondary,
            HorizontalAlignment = WpfHorizontalAlignment.Right
        });
        rightTok.Children.Add(new TextBlock
        {
            Text = "(自然月)",
            FontSize = 8,
            Foreground = pal.TextMuted,
            HorizontalAlignment = WpfHorizontalAlignment.Right
        });
        rightTok.Children.Add(new TextBlock
        {
            Text = Formatters.CompactTokens(inst.Metrics.MonthTotalIO),
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Foreground = pal.AmberAccent,
            HorizontalAlignment = WpfHorizontalAlignment.Right,
            Margin = new Thickness(0, 1, 0, 0)
        });
        Grid.SetColumn(rightTok, 1);
        tokenRow.Children.Add(rightTok);

        cardStack.Children.Add(tokenRow);

        return new Border
        {
            Margin = new Thickness(0, 0, 0, 6),
            Padding = new Thickness(10),
            CornerRadius = new CornerRadius(10),
            Background = inst.IsFrontmostAntigravity
                ? new SolidColorBrush(HubPalette.BlendOpaque(accentColor, pal.IsDark ? 0.14 : 0.07, pal.HudSurface.Color))
                : pal.InnerSurface,
            BorderBrush = inst.IsFrontmostAntigravity
                ? new SolidColorBrush(HubPalette.BlendOpaque(accentColor, pal.IsDark ? 0.70 : 0.85, pal.HudSurface.Color))
                : pal.SubtleBorder,
            BorderThickness = new Thickness(1.2),
            Child = cardStack
        };
    }

    private static UIElement BuildSideQuotaRow(HubPalette pal, string name, QuotaBucket bucket)
    {
        var color = pal.QuotaColor(bucket.RemainingPercent);
        var frac = Math.Clamp(bucket.RemainingPercent / 100.0, 0.0, 1.0);

        var stack = new StackPanel { Orientation = WpfOrientation.Vertical, Margin = new Thickness(0, 0, 0, 5) };
        var row = new Grid { Margin = new Thickness(0, 0, 0, 2.5) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var nameTxt = new TextBlock
        {
            Text = name,
            FontSize = 9.5,
            FontWeight = FontWeights.Medium,
            Foreground = pal.TextSecondary,
            Margin = new Thickness(0, 0, 4, 0)
        };
        Grid.SetColumn(nameTxt, 0);
        row.Children.Add(nameTxt);

        var pctTxt = new TextBlock
        {
            Text = $"余 {Formatters.QuotaPercent(bucket.RemainingPercent)}",
            FontSize = 9.5,
            FontWeight = FontWeights.Bold,
            Foreground = color
        };
        Grid.SetColumn(pctTxt, 1);
        row.Children.Add(pctTxt);

        var resetTxt = new TextBlock
        {
            Text = bucket.ResetText,
            FontSize = 8.5,
            Foreground = pal.TextMuted
        };
        Grid.SetColumn(resetTxt, 3);
        row.Children.Add(resetTxt);

        stack.Children.Add(row);
        stack.Children.Add(BuildProgressTrack(pal.BarTrack, color, frac, 4.5));
        return stack;
    }

    private static UIElement BuildProgressTrack(Brush trackBrush, Brush fillBrush, double fraction, double height)
    {
        var grid = new Grid { Height = height };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.02, fraction), GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, 1.0 - fraction), GridUnitType.Star) });

        var track = new Border
        {
            Height = height,
            CornerRadius = new CornerRadius(height / 2.0),
            Background = trackBrush
        };
        Grid.SetColumnSpan(track, 2);
        grid.Children.Add(track);

        if (fraction > 0)
        {
            var fill = new Border
            {
                Height = height,
                CornerRadius = new CornerRadius(height / 2.0),
                Background = fillBrush
            };
            Grid.SetColumn(fill, 0);
            grid.Children.Add(fill);
        }
        return grid;
    }

    private static UIElement CreateQuotaTag(HubPalette pal, string label, double pct, double leftMargin = 0)
    {
        var row = new StackPanel
        {
            Orientation = WpfOrientation.Horizontal,
            VerticalAlignment = WpfVerticalAlignment.Center,
            Margin = new Thickness(leftMargin, 0, 0, 0)
        };
        row.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 9.5,
            Foreground = pal.TextMuted,
            VerticalAlignment = WpfVerticalAlignment.Center,
            Margin = new Thickness(0, 0, 2, 0)
        });
        row.Children.Add(new TextBlock
        {
            Text = Formatters.QuotaPercent(pct),
            FontSize = 10.5,
            FontWeight = FontWeights.Bold,
            Foreground = pal.QuotaColor(pct),
            VerticalAlignment = WpfVerticalAlignment.Center
        });
        return row;
    }

    private static UIElement CreateCompactTokenLabel(HubPalette pal, string prefix, string val, Brush valBrush, string tooltip)
    {
        var row = new StackPanel
        {
            Orientation = WpfOrientation.Horizontal,
            VerticalAlignment = WpfVerticalAlignment.Center,
            ToolTip = tooltip
        };
        row.Children.Add(new TextBlock
        {
            Text = prefix,
            FontSize = 9.5,
            Foreground = pal.TextMuted,
            VerticalAlignment = WpfVerticalAlignment.Center,
            Margin = new Thickness(0, 0, 2, 0)
        });
        row.Children.Add(new TextBlock
        {
            Text = val,
            FontSize = 10.5,
            FontWeight = FontWeights.Bold,
            Foreground = valBrush,
            VerticalAlignment = WpfVerticalAlignment.Center
        });
        return row;
    }

    private static UIElement CreateVerticalDivider(HubPalette pal) => new Border
    {
        Width = 1,
        Height = 13,
        Background = pal.Border,
        VerticalAlignment = WpfVerticalAlignment.Center
    };

    private static WpfButton CreateFlatButton(
        string text,
        HubPalette pal,
        Brush bg,
        Brush fg,
        CornerRadius cornerRadius,
        Thickness padding,
        Action onClick,
        ButtonTone tone = ButtonTone.Neutral,
        bool stretchHorizontal = false) =>
        UiChromeHelper.CreateTextButton(
            text,
            pal,
            bg,
            fg,
            cornerRadius,
            padding,
            onClick,
            fontSize: 9.5,
            tone: tone,
            stretchHorizontal: stretchHorizontal);

    private static DropShadowEffect CreateCardShadow(HubPalette pal) => new()
    {
        Color = Colors.Black,
        Opacity = pal.IsDark ? 0.45 : 0.16,
        BlurRadius = 10,
        ShadowDepth = 3,
        Direction = 270
    };
}
