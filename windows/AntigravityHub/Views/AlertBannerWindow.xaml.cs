using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AntigravityHub.Models;
using AntigravityHub.Services;

namespace AntigravityHub.Views;

public partial class AlertBannerWindow : Window
{
    private readonly DispatcherTimer _autoDismissTimer;
    private bool _isClosing;

    public event Action<AlertBannerWindow>? BannerClosed;

    public AlertBannerWindow()
    {
        InitializeComponent();
        _autoDismissTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5.5) };
        _autoDismissTimer.Tick += (_, _) =>
        {
            _autoDismissTimer.Stop();
            DismissAnimated();
        };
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

    public void Configure(string title, string body, bool isCritical)
    {
        var accentHex = isCritical ? "#F43F5E" : "#F59E0B";
        CardBorder.BorderBrush = HubPalette.Brush(accentHex, 0.72);
        IconBadge.Background = HubPalette.Brush(accentHex, 0.20);
        IconGlyph.Foreground = HubPalette.Brush(accentHex);
        IconGlyph.Text = isCritical ? "!" : "🔔";
        TitleText.Text = title;
        BodyText.Text = body;
    }

    public void ShowAnimated(Rect workArea)
    {
        Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = Math.Max(376, DesiredSize.Width);
        var targetLeft = workArea.Right - width - 6;
        var targetTop = workArea.Top + 6;
        var startLeft = workArea.Right + 10;

        Left = startLeft;
        Top = targetTop;
        Opacity = 0;
        Show();
        Topmost = true;

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var slideAnim = new DoubleAnimation(startLeft, targetLeft, TimeSpan.FromMilliseconds(280))
        {
            EasingFunction = ease
        };
        var fadeAnim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260))
        {
            EasingFunction = ease
        };

        BeginAnimation(LeftProperty, slideAnim);
        BeginAnimation(OpacityProperty, fadeAnim);

        _autoDismissTimer.Stop();
        _autoDismissTimer.Start();
    }

    public void DismissAnimated()
    {
        if (_isClosing) return;
        _isClosing = true;
        _autoDismissTimer.Stop();

        var fadeOut = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(220));
        fadeOut.Completed += (_, _) =>
        {
            try { Close(); } catch { }
            BannerClosed?.Invoke(this);
        };
        BeginAnimation(OpacityProperty, fadeOut);
    }

    private void OnCloseClicked(object sender, RoutedEventArgs e) => DismissAnimated();
}
