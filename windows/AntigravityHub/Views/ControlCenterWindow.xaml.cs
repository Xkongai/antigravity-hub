using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using AntigravityHub.Models;
using AntigravityHub.Services;
using AntigravityHub.ViewModels;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using CheckBox = System.Windows.Controls.CheckBox;
using Color = System.Windows.Media.Color;
using ComboBox = System.Windows.Controls.ComboBox;
using FontFamily = System.Windows.Media.FontFamily;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using TextBox = System.Windows.Controls.TextBox;
using WpfButton = System.Windows.Controls.Button;
using WpfButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using WpfCursors = System.Windows.Input.Cursors;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfOrientation = System.Windows.Controls.Orientation;
using WpfPoint = System.Windows.Point;
using WpfVerticalAlignment = System.Windows.VerticalAlignment;

namespace AntigravityHub.Views;

public partial class ControlCenterWindow : Window
{
    private const double OuterMargin = 10.0;
    private const double CardWidth = 456.0;
    private const double CardHeight = 748.0;

    private readonly HubViewModel _vm;
    private readonly Action _onQuit;

    private int _selectedTab;
    private int _lastRenderedTabIndex = -1;
    private bool _showOfflineDrawer;
    private string _newInstanceName = string.Empty;
    private bool _newInstanceCreateShortcuts = true;
    private AntigravityInstanceState? _pendingUninstallInstance;

    private readonly Dictionary<string, TextBlock> _ramMetaTextBlocks = new(StringComparer.OrdinalIgnoreCase);

    private string? _lastThemeKey;
    private string? _lastHeaderKey;
    private string? _lastTabsKey;
    private string? _lastFooterKey;
    private string? _lastTabBodyKey;
    private string? _lastToastKey;
    private string? _lastModalKey;

    private bool _hasRenderedOnce;
    private bool _refreshQueued;
    private bool _dirtyWhileHidden;
    private bool _pendingDeferredTabRefresh;

    private bool _isDragging;
    private Win32Interop.POINT _dragStartCursorPx;
    private double _dragStartLeft;
    private double _dragStartTop;
    private (double sx, double sy) _dragScale = (1.0, 1.0);

    public int ShellThemeApplyCount { get; private set; }
    public int HeaderRebuildCount { get; private set; }
    public int TabRebuildCount { get; private set; }
    public int FooterRebuildCount { get; private set; }
    public int ToastUpdateCount { get; private set; }

    public ControlCenterWindow(HubViewModel vm, Action onQuit)
    {
        InitializeComponent();
        _vm = vm;
        _onQuit = onQuit;

        AttachHeaderDrag(HeaderHost);

        _vm.OnControlCenterDataChanged += ScheduleRefresh;
        _vm.PropertyChanged += OnVmPropertyChanged;
        _vm.Settings.PropertyChanged += OnSettingsPropertyChanged;

        PreviewKeyDown += OnWindowKeyDown;
        Closing += OnWindowClosing;
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && _dirtyWhileHidden) RefreshUI();
        };
    }

    private bool _allowClose;

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        // Closing hides to tray unless ForceClose() was requested
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _vm.OnControlCenterDataChanged -= ScheduleRefresh;
        _vm.PropertyChanged -= OnVmPropertyChanged;
        _vm.Settings.PropertyChanged -= OnSettingsPropertyChanged;
        base.OnClosed(e);
    }

    public void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_pendingUninstallInstance != null)
            {
                _pendingUninstallInstance = null;
                RefreshUI();
            }
            else
            {
                Hide();
            }
            e.Handled = true;
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HubViewModel.ToastMessage))
        {
            UpdateToastOverlay();
            return;
        }

        if (e.PropertyName is nameof(HubViewModel.IsFetchingOfficialQuotas)
            or nameof(HubViewModel.IsCreatingInstance)
            or nameof(HubViewModel.RouterStatus)
            or nameof(HubViewModel.RecentConversations)
            or nameof(HubViewModel.SelectedHandoverConversationId)
            or nameof(HubViewModel.LastHandoverFilePath))
        {
            ScheduleRefresh();
        }
    }

    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e) => ScheduleRefresh();

    public void ScheduleRefresh()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(ScheduleRefresh);
            return;
        }
        if (_refreshQueued) return;
        _refreshQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            _refreshQueued = false;
            RefreshUI();
        }, DispatcherPriority.DataBind);
    }

    public void ShowAndPositionSafely()
    {
        _ = _vm.RefreshLocalStateAsync(forceRescanInstances: false, triggerQuotaFetch: false);
        _ = _vm.RefreshRecentConversationsAsync();
        PositionSafely();
        Topmost = _vm.Settings.ControlCenterPinned;
        RefreshUI(ignoreVisibility: true);
        Show();
        Activate();
    }

    public void PositionSafely()
    {
        var workArea = Win32Interop.GetWorkAreaDipsForCursor();
        var totalW = CardWidth + OuterMargin * 2;
        var totalH = CardHeight + OuterMargin * 2;

        double desiredLeft;
        double desiredTop;
        if (_vm.Settings.CustomControlCenterLeft is double cl && _vm.Settings.CustomControlCenterTop is double ct)
        {
            desiredLeft = cl;
            desiredTop = ct;
        }
        else
        {
            desiredLeft = workArea.Left + (workArea.Width - totalW) / 2.0;
            desiredTop = workArea.Top + Math.Max(12, (workArea.Height - totalH) / 2.0);
        }

        var minLeft = workArea.Left + 8 - OuterMargin;
        var maxLeft = Math.Max(minLeft, workArea.Right - totalW - 8 + OuterMargin);
        var minTop = workArea.Top + 8 - OuterMargin;
        var maxTop = Math.Max(minTop, workArea.Bottom - totalH - 8 + OuterMargin);

        Left = Math.Clamp(desiredLeft, minLeft, maxLeft);
        Top = Math.Clamp(desiredTop, minTop, maxTop);
    }

    public int SelectedTabIndex
    {
        get => _selectedTab;
        set
        {
            if (_selectedTab != value)
            {
                _selectedTab = value;
                MainScrollViewer.ScrollToVerticalOffset(0);
                RefreshUI(ignoreVisibility: true);
            }
        }
    }

    public string? GetDisplayedRamTextForTest(string instanceId) =>
        _ramMetaTextBlocks.TryGetValue(instanceId, out var tb) ? tb.Text : null;

    public void RefreshUI() => RefreshUI(ignoreVisibility: false);

    public void RefreshUI(bool ignoreVisibility)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => RefreshUI(ignoreVisibility));
            return;
        }

        if (!ignoreVisibility && !IsVisible)
        {
            _dirtyWhileHidden = true;
            return;
        }

        _dirtyWhileHidden = false;
        _hasRenderedOnce = true;

        var isDark = HubPalette.ResolveIsDark(_vm.Settings.AppearanceMode);
        var pal = new HubPalette(isDark);
        var themeKey = isDark ? "D" : "L";

        if (_lastThemeKey != themeKey)
        {
            _lastThemeKey = themeKey;
            OuterCardBorder.BorderBrush = pal.Border;
            OuterCardBorder.Background = new LinearGradientBrush(
                pal.WindowGradientStart,
                pal.WindowGradientEnd,
                new WpfPoint(0, 0),
                new WpfPoint(1, 1));
            OuterShadow.Opacity = pal.IsDark ? 0.50 : 0.20;
            TopDivider.Background = pal.DividerBrush;
            BottomDivider.Background = pal.DividerBrush;
            ShellThemeApplyCount++;
        }

        var headerKey = $"{themeKey}|{_vm.Settings.ControlCenterPinned}";
        if (_lastHeaderKey != headerKey)
        {
            _lastHeaderKey = headerKey;
            HeaderHost.Content = BuildHeaderBar(pal);
            HeaderRebuildCount++;
        }

        var tabsKey = $"{themeKey}|{_selectedTab}";
        if (_lastTabsKey != tabsKey)
        {
            _lastTabsKey = tabsKey;
            TabsHost.Content = BuildTabSelector(pal, _selectedTab);
        }

        var footerKey = $"{themeKey}|{_vm.Settings.HudMode}|{_vm.IsFetchingOfficialQuotas}";
        if (_lastFooterKey != footerKey)
        {
            _lastFooterKey = footerKey;
            FooterHost.Content = BuildFooterBar(pal);
            FooterRebuildCount++;
        }

        UpdateToastOverlay(pal);
        UpdateModalOverlay(pal);

        var tabKey = BuildTabFingerprint(_selectedTab, isDark);
        if (_lastTabBodyKey != tabKey)
        {
            var isSameTab = _lastRenderedTabIndex == _selectedTab;
            if (isSameTab && HasActiveTransientInput(TabContentHost))
            {
                _pendingDeferredTabRefresh = true;
            }
            else
            {
                _pendingDeferredTabRefresh = false;
                _lastTabBodyKey = tabKey;
                _lastRenderedTabIndex = _selectedTab;
                _ramMetaTextBlocks.Clear();
                TabContentHost.Content = _selectedTab switch
                {
                    0 => BuildMonitorTab(pal),
                    1 => BuildSettingsTab(pal),
                    _ => BuildModulesTab(pal)
                };
                TabRebuildCount++;
            }
        }

        if (_selectedTab == 0)
        {
            UpdateTab0VolatileMetaInPlace();
        }
    }

    private void UpdateToastOverlay(HubPalette? pal = null)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => UpdateToastOverlay(pal));
            return;
        }
        if (!IsVisible && !_hasRenderedOnce) return;

        var msg = _vm.ToastMessage ?? string.Empty;
        var isDark = pal?.IsDark ?? HubPalette.ResolveIsDark(_vm.Settings.AppearanceMode);
        var toastKey = string.IsNullOrEmpty(msg) ? string.Empty : $"{(isDark ? 'D' : 'L')}|{msg}";
        if (_lastToastKey == toastKey) return;
        _lastToastKey = toastKey;

        if (string.IsNullOrEmpty(msg))
        {
            ToastHost.Content = null;
            ToastHost.Visibility = Visibility.Collapsed;
        }
        else
        {
            ToastHost.Content = new Border
            {
                Background = HubPalette.Brush("#16A34A", 0.98),
                CornerRadius = new CornerRadius(999),
                Padding = new Thickness(14, 7, 14, 7),
                Effect = new DropShadowEffect { Color = Colors.Black, Opacity = 0.28, BlurRadius = 8, ShadowDepth = 3 },
                Child = new TextBlock
                {
                    Text = msg,
                    FontSize = 11,
                    FontWeight = FontWeights.Medium,
                    Foreground = Brushes.White,
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 380
                }
            };
            ToastHost.Visibility = Visibility.Visible;
        }
        ToastUpdateCount++;
    }

    private void UpdateModalOverlay(HubPalette pal)
    {
        var modalKey = _pendingUninstallInstance == null
            ? string.Empty
            : $"{(pal.IsDark ? 'D' : 'L')}|{_pendingUninstallInstance.Id}|{_pendingUninstallInstance.AppDisplayName}";
        if (_lastModalKey == modalKey) return;
        _lastModalKey = modalKey;

        if (_pendingUninstallInstance == null)
        {
            ModalHost.Content = null;
            ModalHost.Visibility = Visibility.Collapsed;
        }
        else
        {
            ModalHost.Content = BuildUninstallConfirmOverlay(pal, _pendingUninstallInstance);
            ModalHost.Visibility = Visibility.Visible;
        }
    }

    private void UpdateTab0VolatileMetaInPlace()
    {
        foreach (var inst in _vm.RunningInstances)
        {
            if (_ramMetaTextBlocks.TryGetValue(inst.Id, out var tb))
            {
                var nextText = $"{inst.MemoryMB} MB · {Formatters.RelativeMinutes(inst.OfficialQuota.FetchedAt)}";
                if (!string.Equals(tb.Text, nextText, StringComparison.Ordinal))
                {
                    tb.Text = nextText;
                }
            }
        }
    }

    private void FlushDeferredRefreshIfNeeded()
    {
        if (!_pendingDeferredTabRefresh) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (!HasActiveTransientInput(TabContentHost))
            {
                _pendingDeferredTabRefresh = false;
                RefreshUI();
            }
        }, DispatcherPriority.Background);
    }

    private static bool HasActiveTransientInput(DependencyObject? root)
    {
        if (root == null) return false;
        if (root is ComboBox cb && cb.IsDropDownOpen) return true;
        if (root is TextBox tb && tb.IsKeyboardFocused) return true;

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            if (HasActiveTransientInput(VisualTreeHelper.GetChild(root, i)))
                return true;
        }
        return false;
    }

    private string BuildTabFingerprint(int tabIndex, bool isDark)
    {
        var sb = new StringBuilder(256);
        sb.Append('T').Append(tabIndex).Append('|').Append(isDark ? 'D' : 'L');

        switch (tabIndex)
        {
            case 0:
                sb.Append('|').Append(_showOfflineDrawer ? '1' : '0')
                  .Append('|').Append(_vm.Settings.EnableMultiAccountEnhancements ? '1' : '0')
                  .Append('|').Append(_vm.Settings.MaskEmailForPrivacy ? '1' : '0')
                  .Append('|').Append(_vm.RecommendedInstanceId ?? string.Empty)
                  .Append('|').Append(Formatters.CompactTokens(_vm.TotalTodayTokens))
                  .Append('|').Append(Formatters.CompactTokens(_vm.TotalTodayOutput))
                  .Append('|').Append(_vm.TotalTodayCacheHitPercent is double th ? (int)Math.Round(th) : -1)
                  .Append('|').Append(Formatters.CompactTokens(_vm.TotalMonthTokens))
                  .Append('|').Append(Formatters.CompactTokens(_vm.TotalMonthOutput))
                  .Append('|').Append(_vm.TotalMonthCacheHitPercent is double mh ? (int)Math.Round(mh) : -1);

                foreach (var d in _vm.AggregatedDaily7d)
                {
                    sb.Append(';').Append(d.Id).Append(',').Append(d.Label).Append(',').Append(d.IsToday ? '1' : '0')
                      .Append(',').Append(Formatters.CompactTokens(d.TotalTokens))
                      .Append(',').Append(Formatters.CompactTokens(d.OutputTokens));
                }

                var running = _vm.RunningInstances;
                sb.Append("|R=").Append(running.Count);
                foreach (var inst in running)
                {
                    var q = inst.OfficialQuota;
                    var share = inst.Metrics.TodayModelShare.HasData ? inst.Metrics.TodayModelShare : inst.Metrics.MonthModelShare;
                    var cacheHit = inst.Metrics.TodayCacheHitPercent ?? inst.Metrics.MonthCacheHitPercent;
                    sb.Append('#').Append(inst.Id).Append('|').Append(inst.AppDisplayName)
                      .Append('|').Append(inst.AccentHex)
                      .Append('|').Append(inst.IsFrontmostAntigravity ? '1' : '0')
                      .Append('|').Append(inst.DisplayEmail(_vm.Settings.MaskEmailForPrivacy) ?? string.Empty)
                      .Append('|').Append(inst.Metrics.ActivityBadgeText)
                      .Append('|').Append(inst.Metrics.IsRecentlyGenerating ? '1' : '0')
                      .Append('|').Append((int)q.Status)
                      .Append('|').Append(q.StatusMessage ?? string.Empty)
                      .Append('|').Append(q.PlanDisplayName ?? string.Empty)
                      .Append('|').Append(FormatBucketFp(q.Gemini5h))
                      .Append('|').Append(FormatBucketFp(q.GeminiWeekly))
                      .Append('|').Append(FormatBucketFp(q.ClaudeGpt5h))
                      .Append('|').Append(FormatBucketFp(q.ClaudeGptWeekly))
                      .Append('|').Append(inst.Metrics.TodayModelShare.HasData ? 'T' : 'M')
                      .Append('|').Append((int)Math.Round(share.GeminiRatio * 100.0))
                      .Append(',').Append((int)Math.Round(share.ClaudeRatio * 100.0))
                      .Append('|').Append(cacheHit is double ch ? ch.ToString("F1", CultureInfo.InvariantCulture) : "N")
                      .Append('|').Append(Formatters.CompactTokens(inst.Metrics.TodayTotalIO))
                      .Append('|').Append(Formatters.CompactTokens(inst.Metrics.TodayOutput))
                      .Append('|').Append(Formatters.CompactTokens(inst.Metrics.MonthTotalIO))
                      .Append('|').Append(Formatters.CompactTokens(inst.Metrics.MonthOutput))
                      .Append('|').Append(Formatters.CompactTokens(inst.Metrics.AllTimeTotalIO))
                      .Append('|').Append(inst.Metrics.AllTimeTurns);
                }

                var offline = _vm.OfflineInstances;
                sb.Append("|O=").Append(offline.Count);
                foreach (var inst in offline)
                {
                    sb.Append('#').Append(inst.Id).Append('|').Append(inst.AppDisplayName)
                      .Append('|').Append(Formatters.CompactTokens(inst.Metrics.MonthTotalIO));
                }
                break;

            case 1:
                sb.Append('|').Append((int)_vm.Settings.AppearanceMode)
                  .Append('|').Append((int)_vm.Settings.HudMode)
                  .Append('|').Append((int)_vm.Settings.HudBannerStyle)
                  .Append('|').Append((int)_vm.Settings.RunMode)
                  .Append('|').Append((int)_vm.BindingStatus)
                  .Append('|').Append((int)_vm.Settings.IslandAnchor)
                  .Append('|').Append((int)_vm.Settings.SideRailEdge)
                  .Append('|').Append(_vm.Settings.ShowTrayTooltipQuota ? '1' : '0')
                  .Append('|').Append((int)_vm.Settings.HudVisibilityPolicy)
                  .Append('|').Append(_vm.Settings.LaunchAtLogin ? '1' : '0')
                  .Append('|').Append(_vm.Settings.EnableLowQuotaAlerts ? '1' : '0')
                  .Append('|').Append(_vm.Settings.MaskEmailForPrivacy ? '1' : '0');
                break;

            default:
                sb.Append('|').Append(_vm.IsCreatingInstance ? '1' : '0')
                  .Append('|').Append(_newInstanceCreateShortcuts ? '1' : '0')
                  .Append('|').Append(_vm.Settings.EnableMultiAccountEnhancements ? '1' : '0')
                  .Append('|').Append((int)_vm.RouterStatus)
                  .Append('|').Append(_vm.SelectedHandoverConversationId)
                  .Append('|').Append(_vm.LastHandoverFilePath ?? string.Empty);

                foreach (var conv in _vm.RecentConversations)
                {
                    sb.Append(';').Append(conv.Id).Append('=').Append(conv.DisplayLabel);
                }
                foreach (var inst in _vm.Instances)
                {
                    sb.Append('#').Append(inst.Id).Append('|').Append(inst.AppDisplayName)
                      .Append('|').Append(inst.AccentHex)
                      .Append('|').Append(_vm.CountSkills(inst.HomePath))
                      .Append('|').Append(_vm.CountMcpServers(inst.HomePath));
                }
                break;
        }

        return sb.ToString();
    }

    private static string FormatBucketFp(QuotaBucket? b) =>
        b == null ? "null" : $"{Formatters.QuotaPercentPrecise(b.RemainingPercent)}@{b.ResetText}";

    public void RenderPreviewToPng(string outPath, bool isDark, int tabIndex)
    {
        var pal = new HubPalette(isDark);
        var shell = BuildStandaloneShellForPreview(pal, tabIndex);

        var wrapper = new Border
        {
            Padding = new Thickness(12),
            Background = Brushes.Transparent,
            Child = shell
        };
        wrapper.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        var w = Math.Ceiling(wrapper.DesiredSize.Width);
        var h = Math.Ceiling(wrapper.DesiredSize.Height);
        wrapper.Arrange(new Rect(0, 0, w, h));
        wrapper.UpdateLayout();

        var rtb = new RenderTargetBitmap(
            (int)Math.Ceiling(w * 2.0),
            (int)Math.Ceiling(h * 2.0),
            192.0,
            192.0,
            PixelFormats.Pbgra32);
        rtb.Render(wrapper);

        var dir = System.IO.Path.GetDirectoryName(outPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = new FileStream(outPath, FileMode.Create, FileAccess.Write);
        encoder.Save(fs);
    }

    private FrameworkElement BuildStandaloneShellForPreview(HubPalette pal, int tabIndex)
    {
        var mainLayout = new Grid();
        mainLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        mainLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        mainLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        mainLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        mainLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        mainLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = BuildHeaderBar(pal);
        Grid.SetRow(header, 0);
        mainLayout.Children.Add(header);

        var tabs = BuildTabSelector(pal, tabIndex);
        Grid.SetRow(tabs, 1);
        mainLayout.Children.Add(tabs);

        var topDiv = new Border { Height = 1, Background = pal.DividerBrush };
        Grid.SetRow(topDiv, 2);
        mainLayout.Children.Add(topDiv);

        var tabContent = tabIndex switch
        {
            0 => BuildMonitorTab(pal),
            1 => BuildSettingsTab(pal),
            _ => BuildModulesTab(pal)
        };
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = tabContent
        };
        if (UiChromeHelper.TryFindStyle("SlimScrollViewerStyle") is Style slimScroll)
            scroll.Style = slimScroll;
        Grid.SetRow(scroll, 3);
        mainLayout.Children.Add(scroll);

        var botDiv = new Border { Height = 1, Background = pal.DividerBrush };
        Grid.SetRow(botDiv, 4);
        mainLayout.Children.Add(botDiv);

        var footer = BuildFooterBar(pal);
        Grid.SetRow(footer, 5);
        mainLayout.Children.Add(footer);

        return new Border
        {
            Width = CardWidth,
            Height = CardHeight,
            CornerRadius = new CornerRadius(14),
            BorderBrush = pal.Border,
            BorderThickness = new Thickness(1),
            Background = new LinearGradientBrush(
                pal.WindowGradientStart,
                pal.WindowGradientEnd,
                new WpfPoint(0, 0),
                new WpfPoint(1, 1)),
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                Opacity = pal.IsDark ? 0.50 : 0.20,
                BlurRadius = 16,
                ShadowDepth = 4,
                Direction = 270
            },
            Child = mainLayout
        };
    }

    // MARK: - Drag via Header Bar

    private void AttachHeaderDrag(UIElement headerElement)
    {
        headerElement.MouseLeftButtonDown += (_, e) =>
        {
            if (IsInsideInteractiveControl(e.OriginalSource as DependencyObject)) return;
            if (!Win32Interop.GetCursorPos(out var pt)) return;

            _isDragging = true;
            _dragStartCursorPx = pt;
            _dragStartLeft = Left;
            _dragStartTop = Top;
            _dragScale = Win32Interop.GetScaleForPoint(pt.X, pt.Y);
            headerElement.CaptureMouse();
            e.Handled = true;
        };

        headerElement.MouseMove += (_, e) =>
        {
            if (!_isDragging) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                FinishHeaderDrag(headerElement);
                return;
            }
            if (!Win32Interop.GetCursorPos(out var pt)) return;
            Left = _dragStartLeft + (pt.X - _dragStartCursorPx.X) / _dragScale.sx;
            Top = _dragStartTop + (pt.Y - _dragStartCursorPx.Y) / _dragScale.sy;
        };

        headerElement.MouseLeftButtonUp += (_, e) =>
        {
            if (!_isDragging) return;
            FinishHeaderDrag(headerElement);
            e.Handled = true;
        };
    }

    private void FinishHeaderDrag(UIElement headerElement)
    {
        _isDragging = false;
        if (headerElement.IsMouseCaptured) headerElement.ReleaseMouseCapture();
        if (Math.Abs(Left - _dragStartLeft) >= 2 || Math.Abs(Top - _dragStartTop) >= 2)
        {
            _vm.Settings.CustomControlCenterLeft = Left;
            _vm.Settings.CustomControlCenterTop = Top;
        }
    }

    private static bool IsInsideInteractiveControl(DependencyObject? source)
    {
        var cur = source;
        while (cur != null)
        {
            if (cur is WpfButtonBase or TextBox or ComboBox) return true;
            cur = VisualTreeHelper.GetParent(cur);
        }
        return false;
    }

    // MARK: - Header, Tabs & Body Builders

    private UIElement BuildHeaderBar(HubPalette pal)
    {
        var stack = new StackPanel
        {
            Orientation = WpfOrientation.Vertical,
            Background = Brushes.Transparent,
            Cursor = WpfCursors.SizeAll
        };

        // Drag grabber pill
        stack.Children.Add(new Border
        {
            Width = 36,
            Height = 3.5,
            CornerRadius = new CornerRadius(2),
            Background = pal.TextFaint,
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            Margin = new Thickness(0, 7, 0, 5)
        });

        var row = new Grid { Margin = new Thickness(16, 0, 16, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftGroup = new StackPanel { Orientation = WpfOrientation.Horizontal, VerticalAlignment = WpfVerticalAlignment.Center };
        leftGroup.Children.Add(new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 0, 9, 0),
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
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = WpfHorizontalAlignment.Center,
                VerticalAlignment = WpfVerticalAlignment.Center
            }
        });

        var titles = new StackPanel { Orientation = WpfOrientation.Vertical, VerticalAlignment = WpfVerticalAlignment.Center };
        titles.Children.Add(new TextBlock
        {
            Text = "Antigravity Hub 工作台",
            FontSize = 13.5,
            FontWeight = FontWeights.Bold,
            Foreground = pal.TextPrimary
        });
        titles.Children.Add(new TextBlock
        {
            Text = "按住顶部可自由拖动 · 官方实时额度与 Token 监控",
            FontSize = 9.5,
            Foreground = pal.TextMuted
        });
        leftGroup.Children.Add(titles);
        Grid.SetColumn(leftGroup, 0);
        row.Children.Add(leftGroup);

        var rightBtns = new StackPanel { Orientation = WpfOrientation.Horizontal, VerticalAlignment = WpfVerticalAlignment.Center };
        var pinned = _vm.Settings.ControlCenterPinned;
        var pinBtn = CreateIconButton(
            "📌",
            pal,
            pinned ? HubPalette.Brush("#F59E0B", 0.16) : pal.ControlSurface,
            pinned ? pal.AmberAccent : pal.TextMuted,
            26, 26, 7,
            pinned ? "取消窗口置顶" : "置顶工作台（切换窗口不遮挡）",
            () =>
            {
                _vm.Settings.ControlCenterPinned = !_vm.Settings.ControlCenterPinned;
                Topmost = _vm.Settings.ControlCenterPinned;
                _vm.ShowToast(_vm.Settings.ControlCenterPinned ? "工作台已置顶显示" : "已取消工作台置顶");
                RefreshUI();
            });
        pinBtn.Margin = new Thickness(0, 0, 6, 0);
        rightBtns.Children.Add(pinBtn);

        var closeBtn = CreateIconButton(
            "✕",
            pal,
            pal.ControlSurface,
            pal.TextSecondary,
            26, 26, 7,
            "隐藏工作台（Esc）",
            Hide);
        rightBtns.Children.Add(closeBtn);

        Grid.SetColumn(rightBtns, 2);
        row.Children.Add(rightBtns);
        stack.Children.Add(row);

        return stack;
    }

    private UIElement BuildTabSelector(HubPalette pal, int tabIndex)
    {
        var grid = new Grid { Margin = new Thickness(16, 0, 16, 10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var p0 = BuildTabPill(pal, "📊 实时监控", 0, tabIndex == 0);
        var p1 = BuildTabPill(pal, "🎨 外观与位置", 1, tabIndex == 1);
        var p2 = BuildTabPill(pal, "🧩 按需扩展", 2, tabIndex == 2);

        Grid.SetColumn(p0, 0);
        Grid.SetColumn(p1, 2);
        Grid.SetColumn(p2, 4);
        grid.Children.Add(p0);
        grid.Children.Add(p1);
        grid.Children.Add(p2);
        return grid;
    }

    private WpfButton BuildTabPill(HubPalette pal, string label, int index, bool active)
    {
        var labelTxt = new TextBlock
        {
            Text = label,
            FontSize = 11,
            FontWeight = active ? FontWeights.Bold : FontWeights.Medium,
            Foreground = active ? pal.IndigoTabText : pal.TextMuted,
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            VerticalAlignment = WpfVerticalAlignment.Center
        };

        return UiChromeHelper.CreateShapeButton(
            labelTxt,
            pal,
            active ? pal.IndigoTabFill : pal.SubtleCardSurface,
            new CornerRadius(7),
            new Thickness(6),
            () =>
            {
                _selectedTab = index;
                MainScrollViewer.ScrollToVerticalOffset(0);
                if (index == 2)
                {
                    _vm.RefreshRouterStatus();
                    _ = _vm.RefreshRecentConversationsAsync();
                }
                RefreshUI();
            },
            ButtonTone.Neutral,
            borderBrush: active ? pal.IndigoTabStroke : pal.SubtleBorder,
            borderThickness: 1,
            stretchHorizontal: true);
    }

    // MARK: - Tab 0: Monitor

    private UIElement BuildMonitorTab(HubPalette pal)
    {
        var stack = new StackPanel
        {
            Orientation = WpfOrientation.Vertical,
            Margin = new Thickness(16, 11, 16, 11)
        };

        // 1. Today & Month Overview
        var summaryGrid = new Grid { Margin = new Thickness(0, 0, 0, 11) };
        summaryGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        summaryGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        summaryGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var tTile = BuildTokenSummaryTile(
            pal, "今日 Token", "(自然日)",
            Formatters.CompactTokens(_vm.TotalTodayTokens),
            SummarySubDetail(_vm.TotalTodayOutput, _vm.TotalTodayCacheHitPercent),
            "☀", pal.SkyAccent);
        var mTile = BuildTokenSummaryTile(
            pal, "本月 Token", "(自然月)",
            Formatters.CompactTokens(_vm.TotalMonthTokens),
            SummarySubDetail(_vm.TotalMonthOutput, _vm.TotalMonthCacheHitPercent),
            "📅", pal.AmberAccent);

        Grid.SetColumn(tTile, 0);
        Grid.SetColumn(mTile, 2);
        summaryGrid.Children.Add(tTile);
        summaryGrid.Children.Add(mTile);
        stack.Children.Add(summaryGrid);

        // 2. 7-Day Sparkline Card
        var daily = _vm.AggregatedDaily7d;
        if (daily.Count > 0)
        {
            stack.Children.Add(BuildSevenDaySparklineCard(pal, daily));
        }

        // 3. Running Instances
        var running = _vm.RunningInstances;
        if (running.Count == 0)
        {
            stack.Children.Add(BuildEmptyRunningState(pal));
        }
        else
        {
            foreach (var inst in running)
            {
                stack.Children.Add(BuildRunningInstanceCard(pal, inst, running.Count > 1));
            }
        }

        // 4. Offline Drawer
        if (_vm.OfflineInstances.Count > 0)
        {
            stack.Children.Add(BuildOfflineDrawer(pal, _vm.OfflineInstances));
        }

        return stack;
    }

    private static string SummarySubDetail(long output, double? cacheHit)
    {
        var outStr = $"输出 {Formatters.CompactTokens(output)}";
        return cacheHit is double hit ? $"{outStr} · 缓存 {(int)Math.Round(hit)}%" : outStr;
    }

    private static UIElement BuildTokenSummaryTile(
        HubPalette pal,
        string title,
        string scope,
        string value,
        string subDetail,
        string glyph,
        Brush accent)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(9) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var accentColor = accent is SolidColorBrush scb ? scb.Color : Colors.SkyBlue;
        var iconBg = new SolidColorBrush(Color.FromArgb(
            (byte)Math.Round((pal.IsDark ? 0.14 : 0.12) * 255),
            accentColor.R, accentColor.G, accentColor.B));

        var iconBox = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(7),
            Background = iconBg,
            VerticalAlignment = WpfVerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = glyph,
                FontSize = 13,
                Foreground = accent,
                HorizontalAlignment = WpfHorizontalAlignment.Center,
                VerticalAlignment = WpfVerticalAlignment.Center
            }
        };
        Grid.SetColumn(iconBox, 0);
        row.Children.Add(iconBox);

        var col = new StackPanel { Orientation = WpfOrientation.Vertical };
        col.Children.Add(new TextBlock { Text = title, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = pal.TextPrimary });
        col.Children.Add(new TextBlock { Text = scope, FontSize = 8.5, Foreground = pal.TextMuted });
        col.Children.Add(new TextBlock { Text = value, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = pal.TextPrimary, Margin = new Thickness(0, 1, 0, 0) });
        col.Children.Add(new TextBlock { Text = subDetail, FontSize = 9, Foreground = pal.TextMuted, TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(col, 2);
        row.Children.Add(col);

        return new Border
        {
            Padding = new Thickness(10, 9, 10, 9),
            CornerRadius = new CornerRadius(10),
            Background = pal.CardSurface,
            BorderBrush = pal.SubtleBorder,
            BorderThickness = new Thickness(1),
            Child = row
        };
    }

    private UIElement BuildSevenDaySparklineCard(HubPalette pal, List<DailyTokenPoint> points)
    {
        var maxVal = Math.Max(1L, points.Max(p => p.TotalTokens));
        var weekTotal = points.Sum(p => p.TotalTokens);

        var cardStack = new StackPanel { Orientation = WpfOrientation.Vertical };

        var header = new Grid { Margin = new Thickness(0, 0, 0, 7) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftTitle = new StackPanel { Orientation = WpfOrientation.Horizontal, VerticalAlignment = WpfVerticalAlignment.Center };
        leftTitle.Children.Add(new TextBlock
        {
            Text = "近 7 天 Token 趋势",
            FontSize = 10.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = pal.TextPrimary,
            Margin = new Thickness(0, 0, 4, 0)
        });
        leftTitle.Children.Add(new TextBlock
        {
            Text = "(按自然日)",
            FontSize = 9,
            Foreground = pal.TextMuted,
            VerticalAlignment = WpfVerticalAlignment.Center
        });
        Grid.SetColumn(leftTitle, 0);
        header.Children.Add(leftTitle);

        var weekTxt = new TextBlock
        {
            Text = $"7日 {Formatters.CompactTokens(weekTotal)}",
            FontSize = 9.5,
            FontWeight = FontWeights.Medium,
            Foreground = pal.TextMuted,
            VerticalAlignment = WpfVerticalAlignment.Center
        };
        Grid.SetColumn(weekTxt, 2);
        header.Children.Add(weekTxt);

        var reportBtn = CreateGradientPillButton(
            "✦ 本月战报",
            pal,
            "#F59E0B",
            "#D97706",
            pal.IsDark ? Brushes.Black : Brushes.White,
            "一键生成高清「本月 AI 算力战报」分享图（自动保存桌面并复制到剪贴板）",
            () => _vm.ExportMonthlyReportCard());
        Grid.SetColumn(reportBtn, 4);
        header.Children.Add(reportBtn);
        cardStack.Children.Add(header);

        var barsGrid = new Grid { Height = 62 };
        for (var i = 0; i < points.Count; i++)
        {
            barsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var pt = points[i];
            var ratio = (double)pt.TotalTokens / maxVal;
            var barH = pt.TotalTokens > 0 ? Math.Max(5.0, ratio * 34.0) : 3.0;

            var pastTop = pal.IsDark
                ? HubPalette.FromHex("#FFFFFF", pt.TotalTokens > 0 ? 0.34 : 0.09)
                : HubPalette.FromHex("#94A3B8", pt.TotalTokens > 0 ? 0.65 : 0.22);
            var pastBot = pal.IsDark
                ? HubPalette.FromHex("#FFFFFF", pt.TotalTokens > 0 ? 0.16 : 0.05)
                : HubPalette.FromHex("#CBD5E1", pt.TotalTokens > 0 ? 0.65 : 0.20);

            var col = new StackPanel
            {
                Orientation = WpfOrientation.Vertical,
                VerticalAlignment = WpfVerticalAlignment.Bottom,
                Margin = new Thickness(4, 0, 4, 0),
                ToolTip = $"{pt.Id}：总 Token {Formatters.CompactTokens(pt.TotalTokens)}（输出 {Formatters.CompactTokens(pt.OutputTokens)}）"
            };
            col.Children.Add(new TextBlock
            {
                Text = pt.TotalTokens > 0 ? Formatters.CompactTokens(pt.TotalTokens) : "-",
                FontSize = 8,
                Foreground = pt.IsToday ? pal.SkyAccent : pal.TextMuted,
                HorizontalAlignment = WpfHorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 3)
            });
            col.Children.Add(new Border
            {
                Height = barH,
                CornerRadius = new CornerRadius(3),
                Background = pt.IsToday
                    ? new LinearGradientBrush(pal.SkyAccent.Color, HubPalette.FromHex("#6366F1"), 90)
                    : new LinearGradientBrush(pastTop, pastBot, 90),
                Margin = new Thickness(0, 0, 0, 3)
            });
            col.Children.Add(new TextBlock
            {
                Text = pt.Label,
                FontSize = 8.5,
                FontWeight = pt.IsToday ? FontWeights.Bold : FontWeights.Regular,
                Foreground = pt.IsToday ? pal.TextPrimary : pal.TextMuted,
                HorizontalAlignment = WpfHorizontalAlignment.Center
            });

            Grid.SetColumn(col, i);
            barsGrid.Children.Add(col);
        }
        cardStack.Children.Add(barsGrid);

        return new Border
        {
            Margin = new Thickness(0, 0, 0, 11),
            Padding = new Thickness(11, 9, 11, 9),
            CornerRadius = new CornerRadius(10),
            Background = pal.CardSurface,
            BorderBrush = pal.SubtleBorder,
            BorderThickness = new Thickness(1),
            Child = cardStack
        };
    }

    private static UIElement BuildEmptyRunningState(HubPalette pal)
    {
        var stack = new StackPanel
        {
            Orientation = WpfOrientation.Vertical,
            HorizontalAlignment = WpfHorizontalAlignment.Center
        };
        stack.Children.Add(new TextBlock
        {
            Text = "💤",
            FontSize = 24,
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 6)
        });
        stack.Children.Add(new TextBlock
        {
            Text = "当前没有运行中的 Antigravity 客户端",
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = pal.TextPrimary,
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 4)
        });
        stack.Children.Add(new TextBlock
        {
            Text = "启动任意一个 Antigravity 窗口后，这里会自动识别并展示官方实时额度",
            FontSize = 10.5,
            Foreground = pal.TextMuted,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            MaxWidth = 340
        });

        return new Border
        {
            Margin = new Thickness(0, 0, 0, 11),
            Padding = new Thickness(16, 24, 16, 24),
            CornerRadius = new CornerRadius(12),
            Background = pal.CardSurface,
            BorderBrush = pal.SubtleBorder,
            BorderThickness = new Thickness(1),
            Child = stack
        };
    }

    private UIElement BuildRunningInstanceCard(HubPalette pal, AntigravityInstanceState inst, bool isMultiRunning)
    {
        var q = inst.OfficialQuota;
        var accentColor = HubPalette.FromHex(inst.AccentHex);
        var accentBrush = HubPalette.Brush(inst.AccentHex);
        var showMultiExtras = _vm.Settings.EnableMultiAccountEnhancements && isMultiRunning;
        var isRecommended = _vm.RecommendedInstanceId == inst.Id;

        var cardStack = new StackPanel { Orientation = WpfOrientation.Vertical };

        // Top row
        var topGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftCol = new StackPanel { Orientation = WpfOrientation.Vertical };
        var titleRow = new StackPanel { Orientation = WpfOrientation.Horizontal, VerticalAlignment = WpfVerticalAlignment.Center };
        titleRow.Children.Add(new Ellipse
        {
            Width = 7.5,
            Height = 7.5,
            Fill = pal.GreenStatus,
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = WpfVerticalAlignment.Center
        });
        titleRow.Children.Add(new TextBlock
        {
            Text = inst.AppDisplayName,
            FontSize = 13.5,
            FontWeight = FontWeights.Bold,
            Foreground = pal.TextPrimary,
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = WpfVerticalAlignment.Center
        });

        if (!string.IsNullOrEmpty(q.PlanDisplayName))
        {
            titleRow.Children.Add(new Border
            {
                Background = accentBrush,
                CornerRadius = new CornerRadius(999),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 0, 5, 0),
                Child = new TextBlock
                {
                    Text = q.PlanDisplayName,
                    FontSize = 9.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.Black
                }
            });
        }
        else if (q.Status == OfficialQuotaStatusKind.Loading)
        {
            titleRow.Children.Add(new Border
            {
                Background = pal.ControlSurface,
                CornerRadius = new CornerRadius(999),
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 5, 0),
                Child = new TextBlock
                {
                    Text = "识别中",
                    FontSize = 9,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = pal.TextSecondary
                }
            });
        }

        if (showMultiExtras && isRecommended)
        {
            titleRow.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(38, pal.GreenStatus.Color.R, pal.GreenStatus.Color.G, pal.GreenStatus.Color.B)),
                CornerRadius = new CornerRadius(999),
                Padding = new Thickness(6, 1.5, 6, 1.5),
                Child = new TextBlock
                {
                    Text = "推荐主力",
                    FontSize = 8.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = pal.GreenStatus
                }
            });
        }
        leftCol.Children.Add(titleRow);

        var subRow = new StackPanel
        {
            Orientation = WpfOrientation.Horizontal,
            Margin = new Thickness(0, 3, 0, 0)
        };
        if (inst.DisplayEmail(_vm.Settings.MaskEmailForPrivacy) is string email)
        {
            subRow.Children.Add(new TextBlock
            {
                Text = email,
                FontSize = 10.5,
                FontFamily = new FontFamily("Consolas"),
                Foreground = pal.TextSecondary,
                Margin = new Thickness(0, 0, 6, 0)
            });
        }
        else if (q.Status == OfficialQuotaStatusKind.Loading)
        {
            subRow.Children.Add(new TextBlock
            {
                Text = "正在通过官方 CLI 同步官方额度...",
                FontSize = 10,
                Foreground = pal.TextMuted,
                Margin = new Thickness(0, 0, 6, 0)
            });
        }

        if (showMultiExtras)
        {
            subRow.Children.Add(new TextBlock
            {
                Text = inst.Metrics.ActivityBadgeText,
                FontSize = 9,
                FontWeight = FontWeights.SemiBold,
                Foreground = inst.Metrics.IsRecentlyGenerating ? pal.SkyAccent : pal.TextMuted,
                VerticalAlignment = WpfVerticalAlignment.Center
            });
        }
        if (subRow.Children.Count > 0) leftCol.Children.Add(subRow);
        Grid.SetColumn(leftCol, 0);
        topGrid.Children.Add(leftCol);

        var rightCol = new StackPanel
        {
            Orientation = WpfOrientation.Vertical,
            HorizontalAlignment = WpfHorizontalAlignment.Right
        };
        if (isMultiRunning)
        {
            var focusBtn = CreateSimpleButton(
                "↗ 切窗口",
                pal,
                accentBrush,
                Brushes.Black,
                6,
                new Thickness(8, 3.5, 8, 3.5),
                () => _vm.FocusOrLaunch(inst),
                ButtonTone.Vibrant);
            focusBtn.HorizontalAlignment = WpfHorizontalAlignment.Right;
            rightCol.Children.Add(focusBtn);
        }
        else
        {
            var statusPill = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(30, pal.GreenStatus.Color.R, pal.GreenStatus.Color.G, pal.GreenStatus.Color.B)),
                CornerRadius = new CornerRadius(999),
                Padding = new Thickness(7, 3, 7, 3),
                HorizontalAlignment = WpfHorizontalAlignment.Right,
                Child = new StackPanel
                {
                    Orientation = WpfOrientation.Horizontal,
                    Children =
                    {
                        new Ellipse { Width = 5.5, Height = 5.5, Fill = pal.GreenStatus, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = WpfVerticalAlignment.Center },
                        new TextBlock { Text = "运行中", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = pal.GreenStatus }
                    }
                }
            };
            rightCol.Children.Add(statusPill);
        }

        var ramMetaBlock = new TextBlock
        {
            Text = $"{inst.MemoryMB} MB · {Formatters.RelativeMinutes(q.FetchedAt)}",
            FontSize = 9,
            Foreground = pal.TextMuted,
            HorizontalAlignment = WpfHorizontalAlignment.Right,
            Margin = new Thickness(0, 4, 0, 0)
        };
        _ramMetaTextBlocks[inst.Id] = ramMetaBlock;
        rightCol.Children.Add(ramMetaBlock);
        Grid.SetColumn(rightCol, 1);
        topGrid.Children.Add(rightCol);
        cardStack.Children.Add(topGrid);

        cardStack.Children.Add(new Border { Height = 1, Background = pal.DividerBrush, Margin = new Thickness(0, 0, 0, 9) });

        // Quota Section
        switch (q.Status)
        {
            case OfficialQuotaStatusKind.Loaded:
                var rows = new StackPanel { Orientation = WpfOrientation.Vertical };
                if (q.Gemini5h != null) rows.Children.Add(BuildOfficialQuotaRow(pal, "Gemini 5-hour", q.Gemini5h, 5 * 3600));
                if (q.GeminiWeekly != null) rows.Children.Add(BuildOfficialQuotaRow(pal, "Gemini Weekly", q.GeminiWeekly, 7 * 86400));
                if (q.ClaudeGpt5h != null) rows.Children.Add(BuildOfficialQuotaRow(pal, "Claude/GPT 5-hour", q.ClaudeGpt5h, 5 * 3600));
                if (q.ClaudeGptWeekly != null) rows.Children.Add(BuildOfficialQuotaRow(pal, "Claude/GPT Weekly", q.ClaudeGptWeekly, 7 * 86400));
                cardStack.Children.Add(rows);
                break;

            case OfficialQuotaStatusKind.Loading:
                cardStack.Children.Add(new TextBlock
                {
                    Text = "⏳ 正在同步官方 5-hour 与 Weekly 剩余额度...",
                    FontSize = 11,
                    Foreground = pal.TextSecondary,
                    Margin = new Thickness(0, 6, 0, 10)
                });
                break;

            case OfficialQuotaStatusKind.NeedsLogin:
                var loginBox = new Grid();
                loginBox.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                loginBox.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var warnText = new StackPanel { Orientation = WpfOrientation.Vertical };
                warnText.Children.Add(new TextBlock { Text = "该客户端尚未登录 Google 账号", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = pal.AmberAccent });
                warnText.Children.Add(new TextBlock { Text = "在客户端内登录 Google 账号后，Hub 将全自动同步官方额度", FontSize = 9.5, Foreground = pal.TextMuted, TextWrapping = TextWrapping.Wrap });
                Grid.SetColumn(warnText, 0);
                loginBox.Children.Add(warnText);

                var openLoginBtn = CreateSimpleButton("打开登录", pal, HubPalette.Brush("#F59E0B"), Brushes.Black, 6, new Thickness(9, 5, 9, 5), () => _vm.OpenLoginForInstance(inst), ButtonTone.Vibrant);
                Grid.SetColumn(openLoginBtn, 1);
                loginBox.Children.Add(openLoginBtn);

                cardStack.Children.Add(new Border
                {
                    Margin = new Thickness(0, 0, 0, 8),
                    Padding = new Thickness(8),
                    CornerRadius = new CornerRadius(8),
                    Background = HubPalette.Brush("#F59E0B", 0.12),
                    Child = loginBox
                });
                break;

            case OfficialQuotaStatusKind.CliNotFound:
            case OfficialQuotaStatusKind.CliOutdated:
                cardStack.Children.Add(new TextBlock
                {
                    Text = q.StatusMessage ?? "未检测到兼容的 agy CLI，请在终端运行 agy update",
                    FontSize = 10.5,
                    Foreground = pal.CrimsonAccent,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 8)
                });
                break;

            default:
                var errGrid = new Grid { Margin = new Thickness(0, 4, 0, 8) };
                errGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                errGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var errTxt = new TextBlock
                {
                    Text = $"官方额度暂不可用：{q.StatusMessage ?? "正在重连"}",
                    FontSize = 10.5,
                    Foreground = pal.TextMuted,
                    VerticalAlignment = WpfVerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap
                };
                Grid.SetColumn(errTxt, 0);
                errGrid.Children.Add(errTxt);
                var retryBtn = CreateSimpleButton("重试", pal, pal.ControlSurface, pal.TextPrimary, 5, new Thickness(8, 3.5, 8, 3.5), () => _vm.RefreshOfficialQuotas(force: true));
                Grid.SetColumn(retryBtn, 1);
                errGrid.Children.Add(retryBtn);
                cardStack.Children.Add(errGrid);
                break;
        }

        // Model & Cache Strip
        var share = inst.Metrics.TodayModelShare.HasData ? inst.Metrics.TodayModelShare : inst.Metrics.MonthModelShare;
        var shareLabel = inst.Metrics.TodayModelShare.HasData ? "今日模型" : "本月模型";
        var cacheHit = inst.Metrics.TodayCacheHitPercent ?? inst.Metrics.MonthCacheHitPercent;
        if (share.HasData || cacheHit != null)
        {
            cardStack.Children.Add(BuildModelAndCacheStrip(pal, shareLabel, share, cacheHit));
        }

        cardStack.Children.Add(new Border { Height = 1, Background = pal.DividerBrush, Margin = new Thickness(0, 8, 0, 8) });

        // 3 Token Stat Pills
        var statsGrid = new Grid();
        statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
        statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
        statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var p1 = BuildTokenStatPill(pal, "今日 Token", "(自然日)", Formatters.CompactTokens(inst.Metrics.TodayTotalIO), $"输出 {Formatters.CompactTokens(inst.Metrics.TodayOutput)}", pal.SkyAccent);
        var p2 = BuildTokenStatPill(pal, "本月 Token", "(自然月)", Formatters.CompactTokens(inst.Metrics.MonthTotalIO), $"输出 {Formatters.CompactTokens(inst.Metrics.MonthOutput)}", pal.AmberAccent);
        var p3 = BuildTokenStatPill(pal, "累计 Token", "(历史总计)", Formatters.CompactTokens(inst.Metrics.AllTimeTotalIO), $"{inst.Metrics.AllTimeTurns} 轮对话", pal.PurpleAccent);

        Grid.SetColumn(p1, 0);
        Grid.SetColumn(p2, 2);
        Grid.SetColumn(p3, 4);
        statsGrid.Children.Add(p1);
        statsGrid.Children.Add(p2);
        statsGrid.Children.Add(p3);
        cardStack.Children.Add(statsGrid);

        return new Border
        {
            Margin = new Thickness(0, 0, 0, 11),
            Padding = new Thickness(13),
            CornerRadius = new CornerRadius(12),
            Background = pal.CardSurface,
            BorderBrush = inst.IsFrontmostAntigravity
                ? new SolidColorBrush(Color.FromArgb(
                    (byte)Math.Round((pal.IsDark ? 0.70 : 0.85) * 255),
                    accentColor.R, accentColor.G, accentColor.B))
                : pal.Border,
            BorderThickness = new Thickness(inst.IsFrontmostAntigravity ? 1.4 : 1.0),
            Child = cardStack
        };
    }

    private static UIElement BuildOfficialQuotaRow(HubPalette pal, string title, QuotaBucket bucket, double windowSeconds)
    {
        var barColor = pal.QuotaColor(bucket.RemainingPercent);
        var frac = Math.Clamp(bucket.RemainingPercent / 100.0, 0.0, 1.0);
        var pacing = Formatters.QuotaPacing(bucket, windowSeconds);

        var stack = new StackPanel { Orientation = WpfOrientation.Vertical, Margin = new Thickness(0, 0, 0, 8) };

        var header = new Grid { Margin = new Thickness(0, 0, 0, 3.5) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftTxt = new TextBlock
        {
            Text = $"{title} 剩余 {Formatters.QuotaPercentPrecise(bucket.RemainingPercent)}",
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = pal.TextPrimary
        };
        Grid.SetColumn(leftTxt, 0);
        header.Children.Add(leftTxt);

        var rightTxt = new TextBlock
        {
            Text = bucket.ResetText,
            FontSize = 10,
            Foreground = pal.TextMuted,
            VerticalAlignment = WpfVerticalAlignment.Center
        };
        Grid.SetColumn(rightTxt, 2);
        header.Children.Add(rightTxt);
        stack.Children.Add(header);

        // Progress bar
        var barGrid = new Grid { Height = 6, Margin = new Thickness(0, 0, 0, 3) };
        barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.015, frac), GridUnitType.Star) });
        barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, 1.0 - frac), GridUnitType.Star) });
        var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = pal.BarTrack };
        Grid.SetColumnSpan(track, 2);
        barGrid.Children.Add(track);
        if (frac > 0)
        {
            var fill = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = barColor };
            Grid.SetColumn(fill, 0);
            barGrid.Children.Add(fill);
        }
        stack.Children.Add(barGrid);

        stack.Children.Add(new TextBlock
        {
            Text = pacing.Summary,
            FontSize = 9.5,
            FontWeight = FontWeights.Medium,
            Foreground = pal.PacingColor(pacing.ColorHex)
        });
        return stack;
    }

    private static UIElement BuildModelAndCacheStrip(HubPalette pal, string shareLabel, ModelFamilyShare share, double? cacheHit)
    {
        var stack = new StackPanel { Orientation = WpfOrientation.Vertical };
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        if (share.HasData)
        {
            var gPct = (int)Math.Round(share.GeminiRatio * 100.0);
            var cPct = (int)Math.Round(share.ClaudeRatio * 100.0);
            var oPct = Math.Max(0, 100 - gPct - cPct);

            var mixRow = new StackPanel { Orientation = WpfOrientation.Horizontal };
            mixRow.Children.Add(new TextBlock { Text = $"{shareLabel}：", FontSize = 9.5, Foreground = pal.TextMuted });
            if (gPct > 0) mixRow.Children.Add(new TextBlock { Text = $"Gemini {gPct}% ", FontSize = 9.5, FontWeight = FontWeights.Medium, Foreground = pal.SkyAccent });
            if (cPct > 0) mixRow.Children.Add(new TextBlock { Text = $"Claude {cPct}% ", FontSize = 9.5, FontWeight = FontWeights.Medium, Foreground = pal.PurpleAccent });
            if (oPct > 0 && gPct + cPct < 100) mixRow.Children.Add(new TextBlock { Text = $"其他 {oPct}%", FontSize = 9.5, Foreground = pal.TextMuted });
            Grid.SetColumn(mixRow, 0);
            row.Children.Add(mixRow);
        }

        if (cacheHit is double hit)
        {
            var hitTxt = new TextBlock
            {
                Text = string.Create(CultureInfo.InvariantCulture, $"缓存命中 {hit:F1}%"),
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.EmeraldAccent
            };
            Grid.SetColumn(hitTxt, 1);
            row.Children.Add(hitTxt);
        }
        stack.Children.Add(row);

        if (share.HasData)
        {
            var barGrid = new Grid { Height = 3.5, Margin = new Thickness(0, 5, 0, 0) };
            var gRatio = share.GeminiRatio;
            var cRatio = share.ClaudeRatio;
            var oRatio = Math.Max(0.0, 1.0 - gRatio - cRatio);

            if (gRatio > 0)
            {
                barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gRatio, GridUnitType.Star) });
                var b = new Border { Height = 3.5, CornerRadius = new CornerRadius(1.75), Background = pal.SkyAccent, Margin = new Thickness(0, 0, 1, 0) };
                Grid.SetColumn(b, barGrid.ColumnDefinitions.Count - 1);
                barGrid.Children.Add(b);
            }
            if (cRatio > 0)
            {
                barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(cRatio, GridUnitType.Star) });
                var b = new Border { Height = 3.5, CornerRadius = new CornerRadius(1.75), Background = pal.PurpleAccent, Margin = new Thickness(0, 0, 1, 0) };
                Grid.SetColumn(b, barGrid.ColumnDefinitions.Count - 1);
                barGrid.Children.Add(b);
            }
            if (oRatio > 0.005)
            {
                barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(oRatio, GridUnitType.Star) });
                var b = new Border { Height = 3.5, CornerRadius = new CornerRadius(1.75), Background = pal.TextFaint };
                Grid.SetColumn(b, barGrid.ColumnDefinitions.Count - 1);
                barGrid.Children.Add(b);
            }
            stack.Children.Add(barGrid);
        }

        return new Border
        {
            Margin = new Thickness(0, 2, 0, 0),
            Padding = new Thickness(9, 6.5, 9, 6.5),
            CornerRadius = new CornerRadius(7),
            Background = pal.InnerSurface,
            Child = stack
        };
    }

    private static UIElement BuildTokenStatPill(HubPalette pal, string title, string scope, string primary, string secondary, Brush color)
    {
        var stack = new StackPanel { Orientation = WpfOrientation.Vertical };
        stack.Children.Add(new TextBlock { Text = title, FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = pal.TextSecondary });
        stack.Children.Add(new TextBlock { Text = scope, FontSize = 8.5, Foreground = pal.TextMuted });
        stack.Children.Add(new TextBlock { Text = primary, FontSize = 13, FontWeight = FontWeights.Bold, Foreground = color, Margin = new Thickness(0, 1, 0, 0) });
        stack.Children.Add(new TextBlock { Text = secondary, FontSize = 8.5, Foreground = pal.TextMuted, TextTrimming = TextTrimming.CharacterEllipsis });

        return new Border
        {
            Padding = new Thickness(8, 6.5, 8, 6.5),
            CornerRadius = new CornerRadius(7),
            Background = pal.InnerSurface,
            Child = stack
        };
    }

    private UIElement BuildOfflineDrawer(HubPalette pal, IReadOnlyList<AntigravityInstanceState> offline)
    {
        var stack = new StackPanel { Orientation = WpfOrientation.Vertical };

        var toggleContent = new StackPanel
        {
            Orientation = WpfOrientation.Horizontal,
            Children =
            {
                new TextBlock
                {
                    Text = _showOfflineDrawer ? "▾" : "▸",
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = pal.TextMuted,
                    Margin = new Thickness(0, 0, 5, 0)
                },
                new TextBlock
                {
                    Text = $"未启动的隔离客户端 ({offline.Count}) · 需要多开时点击启动",
                    FontSize = 10.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = pal.TextMuted
                }
            }
        };
        var toggleBtn = UiChromeHelper.CreateShapeButton(
            toggleContent,
            pal,
            Brushes.Transparent,
            new CornerRadius(6),
            new Thickness(4, 3, 4, 3),
            () =>
            {
                _showOfflineDrawer = !_showOfflineDrawer;
                RefreshUI();
            },
            ButtonTone.Neutral,
            stretchHorizontal: true);
        stack.Children.Add(toggleBtn);

        if (_showOfflineDrawer)
        {
            foreach (var inst in offline)
            {
                var rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var info = new StackPanel { Orientation = WpfOrientation.Horizontal, VerticalAlignment = WpfVerticalAlignment.Center };
                info.Children.Add(new Ellipse { Width = 6.5, Height = 6.5, Fill = pal.TextFaint, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = WpfVerticalAlignment.Center });
                info.Children.Add(new TextBlock { Text = inst.AppDisplayName, FontSize = 11.5, FontWeight = FontWeights.Medium, Foreground = pal.TextPrimary, Margin = new Thickness(0, 0, 6, 0) });
                info.Children.Add(new TextBlock { Text = $"本月 {Formatters.CompactTokens(inst.Metrics.MonthTotalIO)}", FontSize = 10, Foreground = pal.TextMuted, VerticalAlignment = WpfVerticalAlignment.Center });
                Grid.SetColumn(info, 0);
                rowGrid.Children.Add(info);

                var actions = new StackPanel { Orientation = WpfOrientation.Horizontal, VerticalAlignment = WpfVerticalAlignment.Center };
                var startBtn = CreateSimpleButton("▶ 启动", pal, pal.ControlSurface, pal.TextPrimary, 6, new Thickness(9, 4, 9, 4), () => _vm.FocusOrLaunch(inst));
                actions.Children.Add(startBtn);

                if (inst.Id != "primary")
                {
                    var delBtn = CreateIconButton("🗑", pal, pal.ControlSurface, pal.TextMuted, 24, 24, 6, "安全移除启动器（可选保留沙盒数据）", () =>
                    {
                        _pendingUninstallInstance = inst;
                        RefreshUI();
                    });
                    delBtn.Margin = new Thickness(6, 0, 0, 0);
                    actions.Children.Add(delBtn);
                }
                Grid.SetColumn(actions, 2);
                rowGrid.Children.Add(actions);

                stack.Children.Add(new Border
                {
                    Margin = new Thickness(0, 7, 0, 0),
                    Padding = new Thickness(10, 7, 10, 7),
                    CornerRadius = new CornerRadius(8),
                    Background = pal.InnerSurface,
                    Child = rowGrid
                });
            }
        }

        return new Border
        {
            Padding = new Thickness(11),
            CornerRadius = new CornerRadius(10),
            Background = pal.SubtleCardSurface,
            BorderBrush = pal.SubtleBorder,
            BorderThickness = new Thickness(1),
            Child = stack
        };
    }

    // MARK: - Tab 1: Settings

    private UIElement BuildSettingsTab(HubPalette pal)
    {
        var stack = new StackPanel
        {
            Orientation = WpfOrientation.Vertical,
            Margin = new Thickness(16, 11, 16, 11)
        };

        // 1. Theme Switcher
        var themeGrid = new Grid();
        themeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        themeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        themeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        themeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        themeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var modes = new[] { (AppAppearanceMode.System, "◐"), (AppAppearanceMode.Dark, "🌙"), (AppAppearanceMode.Light, "☀") };
        for (var i = 0; i < modes.Length; i++)
        {
            var (m, glyph) = modes[i];
            var selected = _vm.Settings.AppearanceMode == m;
            var tile = BuildOptionTile(pal, glyph, m.TitleCN(), selected, () =>
            {
                _vm.Settings.AppearanceMode = m;
                _vm.NotifyHudSettingsChanged();
            });
            Grid.SetColumn(tile, i * 2);
            themeGrid.Children.Add(tile);
        }
        stack.Children.Add(BuildSectionCard(pal, "界面配色主题（工作台与悬浮窗同步切换）", themeGrid));

        // 2. Floating HUD Style & Position
        var hudStack = new StackPanel { Orientation = WpfOrientation.Vertical };
        var hudModeGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        hudModeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hudModeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        hudModeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hudModeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        hudModeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var hudModes = new[] { (HudMode.DynamicIsland, "⬒"), (HudMode.SideRail, "◫"), (HudMode.Hidden, "▾") };
        for (var i = 0; i < hudModes.Length; i++)
        {
            var (hm, glyph) = hudModes[i];
            var selected = _vm.Settings.HudMode == hm;
            var tile = BuildOptionTile(pal, glyph, hm.TitleCN(), selected, () =>
            {
                _vm.HudExpanded = false;
                _vm.Settings.HudMode = hm;
                _vm.NotifyHudSettingsChanged();
            });
            Grid.SetColumn(tile, i * 2);
            hudModeGrid.Children.Add(tile);
        }
        hudStack.Children.Add(hudModeGrid);

        if (_vm.Settings.HudMode == HudMode.DynamicIsland)
        {
            var styleRow = new Grid { Margin = new Thickness(0, 2, 0, 8) };
            styleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            styleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var styleLbl = new TextBlock { Text = "横幅背景风格", FontSize = 11, Foreground = pal.TextSecondary, VerticalAlignment = WpfVerticalAlignment.Center };
            Grid.SetColumn(styleLbl, 0);
            styleRow.Children.Add(styleLbl);

            var pillsGrid = new Grid { Width = 176 };
            pillsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pillsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            pillsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var styleChoices = new[]
            {
                (HudBannerStyle.Solid, "纯色（推荐）"),
                (HudBannerStyle.Gradient, "流光渐变")
            };
            for (var i = 0; i < styleChoices.Length; i++)
            {
                var (bs, label) = styleChoices[i];
                var selected = _vm.Settings.HudBannerStyle == bs;
                var pillBtn = UiChromeHelper.CreateTextButton(
                    label,
                    pal,
                    selected ? pal.IndigoTabFill : pal.InnerSurface,
                    selected ? pal.IndigoTabText : pal.TextMuted,
                    new CornerRadius(7),
                    new Thickness(6, 4.5, 6, 4.5),
                    () =>
                    {
                        _vm.Settings.HudBannerStyle = bs;
                        _vm.NotifyHudSettingsChanged();
                    },
                    fontSize: 10,
                    fontWeight: selected ? FontWeights.Bold : FontWeights.Medium,
                    borderBrush: selected ? pal.IndigoTabStroke : pal.SubtleBorder,
                    borderThickness: 1,
                    stretchHorizontal: true);
                Grid.SetColumn(pillBtn, i * 2);
                pillsGrid.Children.Add(pillBtn);
            }
            Grid.SetColumn(pillsGrid, 1);
            styleRow.Children.Add(pillsGrid);
            hudStack.Children.Add(styleRow);

            var anchorRow = new Grid { Margin = new Thickness(0, 2, 0, 8) };
            anchorRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            anchorRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var lbl = new TextBlock { Text = "横幅吸附位置", FontSize = 11, Foreground = pal.TextSecondary, VerticalAlignment = WpfVerticalAlignment.Center };
            Grid.SetColumn(lbl, 0);
            anchorRow.Children.Add(lbl);

            var cb = BuildStyledComboBox(
                pal,
                Enum.GetValues<IslandAnchor>().Select(a => (a, a.TitleCN())),
                _vm.Settings.IslandAnchor,
                val =>
                {
                    _vm.Settings.IslandAnchor = val;
                    _vm.NotifyHudSettingsChanged();
                });
            cb.Width = 148;
            Grid.SetColumn(cb, 1);
            anchorRow.Children.Add(cb);
            hudStack.Children.Add(anchorRow);
        }
        else if (_vm.Settings.HudMode == HudMode.SideRail)
        {
            var edgeRow = new Grid { Margin = new Thickness(0, 2, 0, 8) };
            edgeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            edgeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var lbl = new TextBlock { Text = "侧边面板吸附位置", FontSize = 11, Foreground = pal.TextSecondary, VerticalAlignment = WpfVerticalAlignment.Center };
            Grid.SetColumn(lbl, 0);
            edgeRow.Children.Add(lbl);

            var cb = BuildStyledComboBox(
                pal,
                Enum.GetValues<SideRailEdge>().Select(e => (e, e.TitleCN())),
                _vm.Settings.SideRailEdge,
                val =>
                {
                    _vm.Settings.SideRailEdge = val;
                    _vm.NotifyHudSettingsChanged();
                });
            cb.Width = 148;
            Grid.SetColumn(cb, 1);
            edgeRow.Children.Add(cb);
            hudStack.Children.Add(edgeRow);
        }

        hudStack.Children.Add(BuildCheckRow(
            pal,
            "在系统托盘悬浮提示显示精简额度（随切窗自动变）",
            _vm.Settings.ShowTrayTooltipQuota,
            v =>
            {
                _vm.Settings.ShowTrayTooltipQuota = v;
                _vm.NotifyHudSettingsChanged();
            }));

        var resetGrid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        resetGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        resetGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var resetHint = new TextBlock { Text = "如果悬浮框或工作台被拖偏，可一键复位", FontSize = 10, Foreground = pal.TextMuted, VerticalAlignment = WpfVerticalAlignment.Center };
        Grid.SetColumn(resetHint, 0);
        resetGrid.Children.Add(resetHint);
        var resetBtn = CreateSimpleButton("重置全部位置", pal, pal.ControlSurface, pal.TextPrimary, 6, new Thickness(9, 4.5, 9, 4.5), () =>
        {
            _vm.Settings.ResetAllWindowPositions();
            PositionSafely();
            _vm.NotifyHudSettingsChanged();
            _vm.ShowToast("已重置工作台与悬浮框位置至屏幕可视区域");
        });
        Grid.SetColumn(resetBtn, 1);
        resetGrid.Children.Add(resetBtn);
        hudStack.Children.Add(resetGrid);

        stack.Children.Add(BuildSectionCard(pal, "悬浮展示框样式（支持直接按住自由拖动）", hudStack));

        // 3. Visibility Policy
        var policyStack = new StackPanel { Orientation = WpfOrientation.Vertical };
        foreach (var policy in Enum.GetValues<HudVisibilityPolicy>())
        {
            var selected = _vm.Settings.HudVisibilityPolicy == policy;
            var pCard = BuildPolicyOptionCard(pal, policy, selected, () =>
            {
                _vm.Settings.HudVisibilityPolicy = policy;
                _vm.NotifyHudSettingsChanged();
            });
            policyStack.Children.Add(pCard);
        }
        stack.Children.Add(BuildSectionCard(pal, "悬浮框显示策略（窗口跟随 vs 全局顶层常驻）", policyStack));

        // 4. Launch & Antigravity Auto-Binding Mode
        var runModeStack = new StackPanel { Orientation = WpfOrientation.Vertical };
        foreach (var rm in Enum.GetValues<HubRunMode>())
        {
            var selected = _vm.Settings.RunMode == rm;
            runModeStack.Children.Add(BuildRunModeOptionCard(pal, rm, selected, () => _vm.SetRunMode(rm)));
        }

        if (_vm.Settings.RunMode == HubRunMode.BundledWithAntigravity)
        {
            var bindRow = new Grid { Margin = new Thickness(0, 2, 0, 0) };
            bindRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bindRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var (statusText, statusBrush, btnLabel, btnBg, btnFg, tone) = _vm.BindingStatus switch
            {
                AntigravityBindingStatus.Bound => (
                    "✓ 已自动绑定 Antigravity 快捷方式（打开即启、全关自动退出）",
                    pal.GreenStatus,
                    "重新绑定",
                    pal.ControlSurface,
                    pal.TextPrimary,
                    ButtonTone.Neutral),
                AntigravityBindingStatus.OfficialNotFound => (
                    "⚠ 暂未检测到官方 Antigravity 客户端，安装后可一键绑定",
                    pal.AmberAccent,
                    "重新检测",
                    pal.ControlSurface,
                    pal.TextPrimary,
                    ButtonTone.Neutral),
                _ => (
                    "⚠ 快捷方式尚未绑定（点击右侧一键自动绑定）",
                    pal.AmberAccent,
                    "一键绑定",
                    HubPalette.Brush("#6366F1"),
                    Brushes.White,
                    ButtonTone.Vibrant)
            };

            var statusLbl = new TextBlock
            {
                Text = statusText,
                FontSize = 10,
                FontWeight = FontWeights.Medium,
                Foreground = statusBrush,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = WpfVerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            Grid.SetColumn(statusLbl, 0);
            bindRow.Children.Add(statusLbl);

            var bindBtn = CreateSimpleButton(
                btnLabel,
                pal,
                btnBg,
                btnFg,
                6,
                new Thickness(9, 4.5, 9, 4.5),
                () => _vm.RebindAntigravityShortcuts(),
                tone);
            Grid.SetColumn(bindBtn, 1);
            bindRow.Children.Add(bindBtn);
            runModeStack.Children.Add(bindRow);
        }
        stack.Children.Add(BuildSectionCard(pal, "🔗 启动方式与 Antigravity 自动绑定", runModeStack));

        // 5. System Behavior, Alerts & Privacy
        var sysStack = new StackPanel { Orientation = WpfOrientation.Vertical };
        if (_vm.Settings.RunMode == HubRunMode.AlwaysResident)
        {
            sysStack.Children.Add(BuildCheckRow(
                pal,
                "开机自动启动 Antigravity Hub（登录 Windows 自动常驻托盘）",
                _vm.Settings.LaunchAtLogin,
                v =>
                {
                    _vm.Settings.LaunchAtLogin = v;
                    _vm.ShowToast(v ? "已开启开机自动启动" : "已关闭开机自动启动");
                }));
        }
        else
        {
            sysStack.Children.Add(new TextBlock
            {
                Text = "✓ 当前为捆绑启停模式，已自动关闭开机自启（未打开 Antigravity 时 0 后台进程）",
                FontSize = 10,
                Foreground = pal.GreenStatus,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 4)
            });
        }

        var alertGrid = new Grid { Margin = new Thickness(0, 6, 0, 6) };
        alertGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        alertGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var alertCheck = BuildCheckRow(
            pal,
            "低额度预警横幅（5h 或周额度 ≤ 15% / 5% 滑入提醒）",
            _vm.Settings.EnableLowQuotaAlerts,
            v => _vm.Settings.EnableLowQuotaAlerts = v);
        Grid.SetColumn(alertCheck, 0);
        alertGrid.Children.Add(alertCheck);

        var testAlertBtn = CreateSimpleButton("测试通知", pal, pal.ControlSurface, pal.TextPrimary, 5, new Thickness(8, 3.5, 8, 3.5), () => _vm.SendTestLowQuotaAlert());
        testAlertBtn.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(testAlertBtn, 1);
        alertGrid.Children.Add(testAlertBtn);
        sysStack.Children.Add(alertGrid);

        sysStack.Children.Add(BuildCheckRow(
            pal,
            "隐私模式：自动打码账号邮箱（录屏 / 截图推荐）",
            _vm.Settings.MaskEmailForPrivacy,
            v =>
            {
                _vm.Settings.MaskEmailForPrivacy = v;
                _vm.NotifyHudSettingsChanged();
            }));

        sysStack.Children.Add(new TextBlock
        {
            Text = "• 官方额度与会员等级：官方 agy CLI (/usage) 实时同步（0 Token 消耗）\n• 今日 Token (自然日)：本地 00:00 至今总 Token；本月 Token (自然月)：当月 1 日至今汇总",
            FontSize = 9.5,
            Foreground = pal.TextMuted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0)
        });

        stack.Children.Add(BuildSectionCard(pal, "系统行为、低额度预警与隐私", sysStack));
        return stack;
    }

    // MARK: - Tab 2: Extensions & Multi-Account

    private UIElement BuildModulesTab(HubPalette pal)
    {
        var stack = new StackPanel
        {
            Orientation = WpfOrientation.Vertical,
            Margin = new Thickness(16, 11, 16, 11)
        };

        stack.Children.Add(new TextBlock
        {
            Text = "单账号用户保持默认即可；需要多开账号或进阶协作时，在这里一键按需启用。",
            FontSize = 10.5,
            Foreground = pal.TextMuted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        });

        // 1. Multi-Instance Creator
        var createStack = new StackPanel { Orientation = WpfOrientation.Vertical };
        var inputRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var nameBox = new TextBox
        {
            Text = _newInstanceName,
            FontSize = 11.5,
            Foreground = pal.TextPrimary,
            CaretBrush = pal.TextPrimary,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalContentAlignment = WpfVerticalAlignment.Center,
            ToolTip = "输入名称，如 Work、Pro 2、副号"
        };
        nameBox.LostKeyboardFocus += (_, _) => FlushDeferredRefreshIfNeeded();

        var placeholder = new TextBlock
        {
            Text = "输入名称，如 Work、Pro 2、副号",
            FontSize = 11,
            Foreground = pal.TextFaint,
            IsHitTestVisible = false,
            VerticalAlignment = WpfVerticalAlignment.Center,
            Visibility = string.IsNullOrEmpty(_newInstanceName) ? Visibility.Visible : Visibility.Collapsed
        };
        nameBox.TextChanged += (_, _) =>
        {
            _newInstanceName = nameBox.Text;
            placeholder.Visibility = string.IsNullOrEmpty(nameBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        };

        var boxOverlay = new Grid();
        boxOverlay.Children.Add(placeholder);
        boxOverlay.Children.Add(nameBox);

        var boxBorder = new Border
        {
            Padding = new Thickness(9, 5.5, 9, 5.5),
            CornerRadius = new CornerRadius(7),
            Background = pal.InnerSurface,
            BorderBrush = pal.Border,
            BorderThickness = new Thickness(1),
            Child = boxOverlay
        };
        Grid.SetColumn(boxBorder, 0);
        inputRow.Children.Add(boxBorder);

        var createBtn = CreateSimpleButton(
            _vm.IsCreatingInstance ? "创建中..." : "＋ 一键创建",
            pal,
            HubPalette.Brush("#6366F1"),
            Brushes.White,
            7,
            new Thickness(11, 6.5, 11, 6.5),
            async () =>
            {
                var ok = await _vm.CreateIsolatedInstanceAsync(_newInstanceName, _newInstanceCreateShortcuts);
                if (ok)
                {
                    _newInstanceName = string.Empty;
                    _lastTabBodyKey = null;
                    RefreshUI();
                }
            },
            ButtonTone.Vibrant);
        createBtn.IsEnabled = !_vm.IsCreatingInstance;
        Grid.SetColumn(createBtn, 2);
        inputRow.Children.Add(createBtn);
        createStack.Children.Add(inputRow);

        createStack.Children.Add(BuildCheckRow(
            pal,
            "创建后自动生成桌面与开始菜单快捷方式",
            _newInstanceCreateShortcuts,
            v => _newInstanceCreateShortcuts = v));

        createStack.Children.Add(new TextBlock
        {
            Text = "自动生成独立沙盒目录（--user-data-dir 与独立环境变量隔离）及无黑框启动器，双号并发在线互不干扰。",
            FontSize = 9.5,
            Foreground = pal.TextMuted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0)
        });
        stack.Children.Add(BuildSectionCard(pal, "➕ 新增隔离多开客户端（全自动隔离 · 桌面快捷启动）", createStack));

        // 2. Multi-Account Collaboration Toggle
        var collabStack = new StackPanel { Orientation = WpfOrientation.Vertical };
        collabStack.Children.Add(BuildCheckRow(
            pal,
            "显示多窗口后台活跃状态与「推荐主力」切号标签",
            _vm.Settings.EnableMultiAccountEnhancements,
            v =>
            {
                _vm.Settings.EnableMultiAccountEnhancements = v;
                _vm.NotifyHudSettingsChanged();
            }));
        collabStack.Children.Add(new TextBlock
        {
            Text = "同时运行 2 个及以上客户端时生效，一眼看清后台窗口是否写完代码",
            FontSize = 9.5,
            Foreground = pal.TextMuted,
            Margin = new Thickness(22, 2, 0, 0)
        });
        stack.Children.Add(BuildSectionCard(pal, "⚡ 多开协作增强（默认关闭 · 按需开启）", collabStack));

        // 3. Smart OAuth URL Router
        var routerGrid = new Grid();
        routerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        routerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        routerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var rInfo = new StackPanel { Orientation = WpfOrientation.Vertical };
        switch (_vm.RouterStatus)
        {
            case SmartRouterStatus.Active:
                rInfo.Children.Add(new TextBlock { Text = "状态：已启用 · 正在接管 antigravity:// (HKCU)", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = pal.GreenStatus });
                rInfo.Children.Add(new TextBlock { Text = "多开授权完成后自动精准跳回发起登录的对应窗口", FontSize = 9.5, Foreground = pal.TextMuted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
                var pauseBtn = CreateSimpleButton("暂停路由", pal, pal.ControlSurface, pal.TextSecondary, 6, new Thickness(8, 4.5, 8, 4.5), () => _vm.RestoreOfficialRouterHandler());
                Grid.SetColumn(pauseBtn, 2);
                routerGrid.Children.Add(pauseBtn);
                break;

            case SmartRouterStatus.InstalledInactive:
                rInfo.Children.Add(new TextBlock { Text = "状态：已就绪，当前为官方默认协议", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = pal.AmberAccent });
                rInfo.Children.Add(new TextBlock { Text = "点击右侧按钮免管理员权限一键接管 antigravity://", FontSize = 9.5, Foreground = pal.TextMuted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
                var actBtn = CreateSimpleButton("一键激活", pal, pal.GreenStatus, Brushes.White, 6, new Thickness(10, 5, 10, 5), () => _vm.ActivateSmartRouter(), ButtonTone.Vibrant);
                Grid.SetColumn(actBtn, 2);
                routerGrid.Children.Add(actBtn);
                break;

            default:
                rInfo.Children.Add(new TextBlock { Text = "状态：未找到 AntigravityRouter.exe", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = pal.AmberAccent });
                rInfo.Children.Add(new TextBlock { Text = "请确保 AntigravityRouter.exe 与主程序位于同一目录", FontSize = 9.5, Foreground = pal.TextMuted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
                var warnLbl = new TextBlock { Text = "⚠", FontSize = 14, Foreground = pal.AmberAccent, VerticalAlignment = WpfVerticalAlignment.Center };
                Grid.SetColumn(warnLbl, 2);
                routerGrid.Children.Add(warnLbl);
                break;
        }
        Grid.SetColumn(rInfo, 0);
        routerGrid.Children.Add(rInfo);
        stack.Children.Add(BuildSectionCard(pal, "🧭 智能 OAuth 回调路由（免管理员 HKCU）", routerGrid));

        // 4. Zero-Quota Lossless Handover
        var handoverStack = new StackPanel { Orientation = WpfOrientation.Vertical };
        handoverStack.Children.Add(new TextBlock
        {
            Text = "直接从本地对话日志秒级提取需求脉络、最新进展与改过的文件——旧号彻底说不了话也不用再发消息，复制后直接切新窗口 Ctrl+V 粘贴续跑！",
            FontSize = 9.5,
            Foreground = pal.TextMuted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        });

        if (_vm.RecentConversations.Count > 0)
        {
            var pickerRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            pickerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            pickerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            pickerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pickerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            pickerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var srcLbl = new TextBlock { Text = "来源对话", FontSize = 10, FontWeight = FontWeights.Medium, Foreground = pal.TextSecondary, VerticalAlignment = WpfVerticalAlignment.Center };
            Grid.SetColumn(srcLbl, 0);
            pickerRow.Children.Add(srcLbl);

            var convCb = BuildStyledComboBox(
                pal,
                _vm.RecentConversations.Select(c => (c.Id, c.DisplayLabel)),
                _vm.SelectedHandoverConversationId,
                val => _vm.SelectedHandoverConversationId = val);
            Grid.SetColumn(convCb, 2);
            pickerRow.Children.Add(convCb);

            var refBtn = CreateIconButton("↻", pal, pal.ControlSurface, pal.TextSecondary, 24, 24, 6, "刷新最近对话列表", () => _ = _vm.RefreshRecentConversationsAsync());
            Grid.SetColumn(refBtn, 4);
            pickerRow.Children.Add(refBtn);
            handoverStack.Children.Add(pickerRow);
        }

        var handoverBtns = new Grid();
        handoverBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        handoverBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        handoverBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var genBtn = CreateGradientPillButton(
            "⚡ 零额度直出交接包（粘贴给新号）",
            pal,
            "#6366F1",
            "#3B82F6",
            Brushes.White,
            "纯本地离线提取交接包并复制到剪贴板",
            () => _ = _vm.GenerateZeroQuotaHandoverAsync(),
            cornerRadius: 7,
            padding: new Thickness(11, 6, 11, 6),
            fontSize: 10.5);
        Grid.SetColumn(genBtn, 0);
        handoverBtns.Children.Add(genBtn);

        if (!string.IsNullOrEmpty(_vm.LastHandoverFilePath))
        {
            var openSnapBtn = CreateSimpleButton("查看快照", pal, pal.ControlSurface, pal.TextSecondary, 6, new Thickness(8, 5, 8, 5), _vm.OpenLastHandoverInExplorer);
            Grid.SetColumn(openSnapBtn, 2);
            handoverBtns.Children.Add(openSnapBtn);
        }
        else
        {
            var legacyBtn = CreateSimpleButton("旧窗总结口令", pal, pal.ControlSurface, pal.TextSecondary, 6, new Thickness(8, 5, 8, 5), _vm.CopyLegacyHandoverPrompt);
            legacyBtn.ToolTip = "当旧账号还有余额时，可复制口令让旧 Agent 自己先整理提交";
            Grid.SetColumn(legacyBtn, 2);
            handoverBtns.Children.Add(legacyBtn);
        }
        handoverStack.Children.Add(handoverBtns);
        stack.Children.Add(BuildSectionCard(pal, "📋 零额度无损交接助手（旧号额度归零也能救急！）", handoverStack));

        // 5. Cross-Sandbox Safe Skills & MCP Sync
        var syncStack = new StackPanel { Orientation = WpfOrientation.Vertical };
        var countsWrap = new WrapPanel { Orientation = WpfOrientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        foreach (var inst in _vm.Instances)
        {
            var item = new StackPanel { Orientation = WpfOrientation.Vertical, Margin = new Thickness(0, 0, 14, 4) };
            item.Children.Add(new TextBlock
            {
                Text = inst.AppDisplayName,
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = HubPalette.Brush(inst.AccentHex)
            });
            item.Children.Add(new TextBlock
            {
                Text = $"{_vm.CountSkills(inst.HomePath)} Skills · {_vm.CountMcpServers(inst.HomePath)} MCP",
                FontSize = 10,
                Foreground = pal.TextPrimary
            });
            countsWrap.Children.Add(item);
        }
        syncStack.Children.Add(countsWrap);

        var syncRow = new Grid();
        syncRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        syncRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        syncRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
        syncRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var syncHint = new TextBlock
        {
            Text = "绝不触碰登录凭据，同步 MCP 前自动备份旧配置",
            FontSize = 9,
            Foreground = pal.TextMuted,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = WpfVerticalAlignment.Center
        };
        Grid.SetColumn(syncHint, 0);
        syncRow.Children.Add(syncHint);

        var skillsBtn = CreateSimpleButton("同步 Skills", pal, pal.GreenStatus, Brushes.White, 6, new Thickness(9, 5, 9, 5), () => _vm.SyncSkillsFromPrimaryToSandboxes(), ButtonTone.Vibrant);
        Grid.SetColumn(skillsBtn, 1);
        syncRow.Children.Add(skillsBtn);

        var mcpBtn = CreateSimpleButton("同步 MCP", pal, pal.SkyAccent, Brushes.White, 6, new Thickness(9, 5, 9, 5), () => _vm.SyncMcpConfigFromPrimaryToSandboxes(), ButtonTone.Vibrant);
        Grid.SetColumn(mcpBtn, 3);
        syncRow.Children.Add(mcpBtn);

        syncStack.Children.Add(syncRow);
        stack.Children.Add(BuildSectionCard(pal, "🔄 Skills 与 MCP 跨沙盒安全同步（手动按需）", syncStack));

        return stack;
    }

    // MARK: - Footer with Brand Logo

    private UIElement BuildFooterBar(HubPalette pal)
    {
        var grid = new Grid { Margin = new Thickness(14, 9, 14, 9) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Quick HUD mode switcher
        var modeSwitch = new StackPanel { Orientation = WpfOrientation.Horizontal };
        var hudButtons = new[] { (HudMode.DynamicIsland, "⬒"), (HudMode.SideRail, "◫"), (HudMode.Hidden, "▾") };
        foreach (var (m, glyph) in hudButtons)
        {
            var active = _vm.Settings.HudMode == m;
            var btn = CreateIconButton(
                glyph,
                pal,
                active ? pal.IndigoTabFill : Brushes.Transparent,
                active ? pal.IndigoTabText : pal.TextMuted,
                24, 22, 5,
                m.TitleCN(),
                () =>
                {
                    _vm.HudExpanded = false;
                    _vm.Settings.HudMode = m;
                    _vm.NotifyHudSettingsChanged();
                });
            btn.Margin = new Thickness(1, 0, 1, 0);
            modeSwitch.Children.Add(btn);
        }
        var modeWrap = new Border
        {
            Padding = new Thickness(2),
            CornerRadius = new CornerRadius(7),
            Background = pal.ControlSurface,
            Child = modeSwitch
        };
        Grid.SetColumn(modeWrap, 0);
        grid.Children.Add(modeWrap);

        // Centered Brand Logo ("小孔的AI奇异点")
        var brandPanel = new StackPanel
        {
            Orientation = WpfOrientation.Horizontal,
            VerticalAlignment = WpfVerticalAlignment.Center,
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            ToolTip = "出品：小孔的AI奇异点（抖音同名）"
        };
        var logoEl = ReportCardExporter.TryBuildBrandLogoElement(pal.IsDark, 15);
        if (logoEl != null)
        {
            brandPanel.Children.Add(new TextBlock
            {
                Text = "by ",
                FontSize = 9,
                FontWeight = FontWeights.Medium,
                Foreground = pal.TextFaint,
                VerticalAlignment = WpfVerticalAlignment.Center
            });
            logoEl.Opacity = pal.IsDark ? 0.92 : 0.88;
            brandPanel.Children.Add(logoEl);
        }
        else
        {
            brandPanel.Children.Add(new TextBlock
            {
                Text = "小孔的AI奇异点",
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.TextMuted
            });
        }
        Grid.SetColumn(brandPanel, 2);
        grid.Children.Add(brandPanel);

        // Refresh + Quit
        var rightBtns = new StackPanel { Orientation = WpfOrientation.Horizontal, VerticalAlignment = WpfVerticalAlignment.Center };
        var refreshBtn = CreateSimpleButton(
            _vm.IsFetchingOfficialQuotas ? "⏳ 同步中" : "↻ 刷新额度",
            pal,
            pal.ControlSurface,
            pal.TextPrimary,
            6,
            new Thickness(9, 5, 9, 5),
            () =>
            {
                _ = _vm.RefreshLocalStateAsync(forceRescanInstances: true, triggerQuotaFetch: true);
                _vm.ShowToast("正在同步官方额度...");
            });
        refreshBtn.Margin = new Thickness(0, 0, 6, 0);
        rightBtns.Children.Add(refreshBtn);

        var quitBtn = CreateSimpleButton("退出", pal, pal.ControlSurface, pal.TextSecondary, 6, new Thickness(10, 5, 10, 5), _onQuit);
        rightBtns.Children.Add(quitBtn);

        Grid.SetColumn(rightBtns, 4);
        grid.Children.Add(rightBtns);
        return grid;
    }

    // MARK: - Dual-Mode Uninstall Modal

    private UIElement BuildUninstallConfirmOverlay(HubPalette pal, AntigravityInstanceState inst)
    {
        var modalStack = new StackPanel { Orientation = WpfOrientation.Vertical };
        modalStack.Children.Add(new TextBlock
        {
            Text = $"移除隔离客户端：{inst.AppDisplayName}",
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            Foreground = pal.TextPrimary,
            Margin = new Thickness(0, 0, 0, 6)
        });
        modalStack.Children.Add(new TextBlock
        {
            Text =
                $"请选择移除方式：\n" +
                $"• 仅移除启动器：删除桌面/开始菜单快捷方式与启动脚本，保留 .antigravity-{inst.Id}-home 备份数据（Hub 将立即不再显示）。\n" +
                $"• 彻底删除：同时删除启动器与沙盒目录内的全部历史数据。",
            FontSize = 10.5,
            Foreground = pal.TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 14)
        });

        var keepBtn = CreateSimpleButton(
            "仅移除启动器（保留数据）",
            pal,
            HubPalette.Brush("#6366F1"),
            Brushes.White,
            7,
            new Thickness(10, 7, 10, 7),
            async () =>
            {
                var target = _pendingUninstallInstance;
                _pendingUninstallInstance = null;
                if (target != null) await _vm.RemoveSandboxInstanceAsync(target, purgeData: false);
                RefreshUI();
            },
            ButtonTone.Vibrant,
            stretchHorizontal: true);
        keepBtn.Margin = new Thickness(0, 0, 0, 7);
        modalStack.Children.Add(keepBtn);

        var purgeBtn = CreateSimpleButton(
            "彻底删除（含沙盒数据）",
            pal,
            pal.CrimsonAccent,
            Brushes.White,
            7,
            new Thickness(10, 7, 10, 7),
            async () =>
            {
                var target = _pendingUninstallInstance;
                _pendingUninstallInstance = null;
                if (target != null) await _vm.RemoveSandboxInstanceAsync(target, purgeData: true);
                RefreshUI();
            },
            ButtonTone.Vibrant,
            stretchHorizontal: true);
        purgeBtn.Margin = new Thickness(0, 0, 0, 7);
        modalStack.Children.Add(purgeBtn);

        var cancelBtn = CreateSimpleButton(
            "取消",
            pal,
            pal.ControlSurface,
            pal.TextPrimary,
            7,
            new Thickness(10, 6, 10, 6),
            () =>
            {
                _pendingUninstallInstance = null;
                RefreshUI();
            },
            stretchHorizontal: true);
        modalStack.Children.Add(cancelBtn);

        return new Border
        {
            Background = HubPalette.Brush("#000000", 0.58),
            CornerRadius = new CornerRadius(14),
            Child = new Border
            {
                Width = 352,
                Padding = new Thickness(16),
                CornerRadius = new CornerRadius(12),
                Background = pal.IsDark ? HubPalette.Brush("#131A2B") : Brushes.White,
                BorderBrush = pal.Border,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = WpfHorizontalAlignment.Center,
                VerticalAlignment = WpfVerticalAlignment.Center,
                Child = modalStack
            }
        };
    }

    // MARK: - Reusable Builders

    private static UIElement BuildSectionCard(HubPalette pal, string title, UIElement body)
    {
        var stack = new StackPanel { Orientation = WpfOrientation.Vertical };
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 11.5,
            FontWeight = FontWeights.Bold,
            Foreground = pal.TextPrimary,
            Margin = new Thickness(0, 0, 0, 8)
        });
        stack.Children.Add(body);

        return new Border
        {
            Margin = new Thickness(0, 0, 0, 11),
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(10),
            Background = pal.CardSurface,
            BorderBrush = pal.SubtleBorder,
            BorderThickness = new Thickness(1),
            Child = stack
        };
    }

    private static UIElement BuildOptionTile(HubPalette pal, string glyph, string title, bool selected, Action onClick)
    {
        var innerStack = new StackPanel
        {
            Orientation = WpfOrientation.Vertical,
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            Children =
            {
                new TextBlock
                {
                    Text = glyph,
                    FontSize = 14,
                    Foreground = selected ? pal.IndigoTabText : pal.TextMuted,
                    HorizontalAlignment = WpfHorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 4)
                },
                new TextBlock
                {
                    Text = title,
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = selected ? pal.IndigoTabText : pal.TextMuted,
                    HorizontalAlignment = WpfHorizontalAlignment.Center
                }
            }
        };

        return UiChromeHelper.CreateShapeButton(
            innerStack,
            pal,
            selected ? pal.IndigoTabFill : pal.InnerSurface,
            new CornerRadius(8),
            new Thickness(6, 9, 6, 9),
            onClick,
            ButtonTone.Neutral,
            borderBrush: selected ? pal.IndigoTabStroke : pal.SubtleBorder,
            borderThickness: 1,
            stretchHorizontal: true);
    }

    private static UIElement BuildPolicyOptionCard(HubPalette pal, HudVisibilityPolicy policy, bool selected, Action onClick)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = new TextBlock
        {
            Text = policy == HudVisibilityPolicy.FollowAntigravity ? "▣" : "📌",
            FontSize = 13,
            Foreground = selected ? pal.SkyAccent : pal.TextMuted,
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            VerticalAlignment = WpfVerticalAlignment.Center
        };
        Grid.SetColumn(icon, 0);
        row.Children.Add(icon);

        var texts = new StackPanel { Orientation = WpfOrientation.Vertical };
        texts.Children.Add(new TextBlock
        {
            Text = policy.TitleCN(),
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Foreground = selected ? pal.TextPrimary : pal.TextSecondary
        });
        texts.Children.Add(new TextBlock
        {
            Text = policy.SubtitleCN(),
            FontSize = 9.5,
            Foreground = pal.TextMuted,
            Margin = new Thickness(0, 2, 0, 0)
        });
        Grid.SetColumn(texts, 2);
        row.Children.Add(texts);

        var check = new TextBlock
        {
            Text = selected ? "●" : "○",
            FontSize = 14,
            Foreground = selected ? pal.GreenStatus : pal.TextFaint,
            VerticalAlignment = WpfVerticalAlignment.Center
        };
        Grid.SetColumn(check, 3);
        row.Children.Add(check);

        var skyColor = pal.SkyAccent.Color;
        var bg = selected
            ? new SolidColorBrush(Color.FromArgb((byte)Math.Round((pal.IsDark ? 0.14 : 0.10) * 255), skyColor.R, skyColor.G, skyColor.B))
            : pal.InnerSurface;
        var stroke = selected
            ? new SolidColorBrush(Color.FromArgb(166, skyColor.R, skyColor.G, skyColor.B))
            : pal.SubtleBorder;

        var btn = UiChromeHelper.CreateShapeButton(
            row,
            pal,
            bg,
            new CornerRadius(8),
            new Thickness(10, 8, 10, 8),
            onClick,
            ButtonTone.Neutral,
            borderBrush: stroke,
            borderThickness: 1,
            stretchHorizontal: true);
        btn.Margin = new Thickness(0, 0, 0, 7);
        return btn;
    }

    private static UIElement BuildRunModeOptionCard(HubPalette pal, HubRunMode runMode, bool selected, Action onClick)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = new TextBlock
        {
            Text = runMode == HubRunMode.BundledWithAntigravity ? "🔗" : "📌",
            FontSize = 13,
            Foreground = selected ? pal.SkyAccent : pal.TextMuted,
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            VerticalAlignment = WpfVerticalAlignment.Center
        };
        Grid.SetColumn(icon, 0);
        row.Children.Add(icon);

        var texts = new StackPanel { Orientation = WpfOrientation.Vertical };
        texts.Children.Add(new TextBlock
        {
            Text = runMode.TitleCN(),
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Foreground = selected ? pal.TextPrimary : pal.TextSecondary
        });
        texts.Children.Add(new TextBlock
        {
            Text = runMode.SubtitleCN(),
            FontSize = 9.5,
            Foreground = pal.TextMuted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0)
        });
        Grid.SetColumn(texts, 2);
        row.Children.Add(texts);

        var check = new TextBlock
        {
            Text = selected ? "●" : "○",
            FontSize = 14,
            Foreground = selected ? pal.GreenStatus : pal.TextFaint,
            VerticalAlignment = WpfVerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0)
        };
        Grid.SetColumn(check, 3);
        row.Children.Add(check);

        var skyColor = pal.SkyAccent.Color;
        var bg = selected
            ? new SolidColorBrush(Color.FromArgb((byte)Math.Round((pal.IsDark ? 0.14 : 0.10) * 255), skyColor.R, skyColor.G, skyColor.B))
            : pal.InnerSurface;
        var stroke = selected
            ? new SolidColorBrush(Color.FromArgb(166, skyColor.R, skyColor.G, skyColor.B))
            : pal.SubtleBorder;

        var btn = UiChromeHelper.CreateShapeButton(
            row,
            pal,
            bg,
            new CornerRadius(8),
            new Thickness(10, 8, 10, 8),
            onClick,
            ButtonTone.Neutral,
            borderBrush: stroke,
            borderThickness: 1,
            stretchHorizontal: true);
        btn.Margin = new Thickness(0, 0, 0, 7);
        return btn;
    }

    private static CheckBox BuildCheckRow(HubPalette pal, string label, bool isChecked, Action<bool> onToggle) =>
        UiChromeHelper.BuildSwitchRow(pal, label, isChecked, onToggle);

    private ComboBox BuildStyledComboBox<T>(
        HubPalette pal,
        IEnumerable<(T value, string label)> items,
        T selectedValue,
        Action<T> onChanged) =>
        UiChromeHelper.BuildThemeComboBox(pal, items, selectedValue, onChanged, FlushDeferredRefreshIfNeeded);

    private static WpfButton CreateSimpleButton(
        string text,
        HubPalette pal,
        Brush bg,
        Brush fg,
        double radius,
        Thickness padding,
        Action onClick,
        ButtonTone tone = ButtonTone.Neutral,
        bool stretchHorizontal = false) =>
        UiChromeHelper.CreateTextButton(
            text,
            pal,
            bg,
            fg,
            new CornerRadius(radius),
            padding,
            onClick,
            fontSize: 10,
            tone: tone,
            stretchHorizontal: stretchHorizontal);

    private static WpfButton CreateIconButton(
        string glyph,
        HubPalette pal,
        Brush bg,
        Brush fg,
        double width,
        double height,
        double radius,
        string tooltip,
        Action onClick,
        ButtonTone tone = ButtonTone.Neutral) =>
        UiChromeHelper.CreateIconButton(glyph, pal, bg, fg, width, height, radius, tooltip, onClick, fontSize: 11, tone: tone);

    private static WpfButton CreateGradientPillButton(
        string text,
        HubPalette pal,
        string startHex,
        string endHex,
        Brush fg,
        string tooltip,
        Action onClick,
        double cornerRadius = 999,
        Thickness? padding = null,
        double fontSize = 9.5) =>
        UiChromeHelper.CreateGradientPillButton(text, pal, startHex, endHex, fg, tooltip, onClick, cornerRadius, padding, fontSize);
}
