using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows;
using AntigravityHub.Models;
using AntigravityHub.Services;
using AntigravityHub.ViewModels;
using AntigravityHub.Views;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace AntigravityHub;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = @"Local\AntigravityHub_SingleInstance_Mutex";
    private const string ShowUiEventName = @"Local\AntigravityHub_ShowControlCenter_Event";

    private Mutex? _singleInstanceMutex;
    private bool _ownsSingleInstanceMutex;
    private EventWaitHandle? _showUiEvent;
    private CancellationTokenSource? _showUiListenerCts;
    private bool _launchedViaAntigravityBridge;
    private bool _silentTrayStartup;
    private BundledAutoExitEvaluator? _autoExitEvaluator;
    private Forms.NotifyIcon? _trayIcon;
    private Icon? _trayBitmapIcon;
    private HubViewModel? _vm;
    private FloatingHudWindow? _hudWindow;
    private ControlCenterWindow? _controlCenterWindow;

    private Forms.ToolStripMenuItem? _statusMenuItem;
    private Forms.ToolStripMenuItem? _modeIslandItem;
    private Forms.ToolStripMenuItem? _modeSideItem;
    private Forms.ToolStripMenuItem? _modeHiddenItem;
    private Forms.ToolStripMenuItem? _bannerSolidItem;
    private Forms.ToolStripMenuItem? _bannerGradientItem;
    private Forms.ToolStripMenuItem? _runModeBundledItem;
    private Forms.ToolStripMenuItem? _runModeResidentItem;
    private Forms.ToolStripMenuItem? _policyFollowItem;
    private Forms.ToolStripMenuItem? _policyTopItem;
    private Forms.ToolStripMenuItem? _themeSystemItem;
    private Forms.ToolStripMenuItem? _themeDarkItem;
    private Forms.ToolStripMenuItem? _themeLightItem;

    protected override void OnStartup(StartupEventArgs e)
    {
        var launchBridgeIdx = Array.FindIndex(e.Args, a => string.Equals(a, "--launch-antigravity", StringComparison.OrdinalIgnoreCase));
        if (launchBridgeIdx >= 0)
        {
            var forwarded = e.Args.Skip(launchBridgeIdx + 1).ToArray();
            new AntigravityBindingManager().LaunchOfficialAntigravityDirect(forwarded);
            _launchedViaAntigravityBridge = true;
        }
        else if (e.Args.Any(a => string.Equals(a, "--launched-from-sandbox", StringComparison.OrdinalIgnoreCase)))
        {
            _launchedViaAntigravityBridge = true;
        }
        else if (e.Args.Any(a => string.Equals(a, "--startup-tray", StringComparison.OrdinalIgnoreCase)))
        {
            _silentTrayStartup = true;
        }

        if (e.Args.Any(a => string.Equals(a, "--install-bind", StringComparison.OrdinalIgnoreCase)))
        {
            AttachStdoutIfNeeded();
            var mgr = new AntigravityBindingManager();
            var (instOk, instMsg) = mgr.EnsureInstalledInCanonicalDir();
            var (bindOk, count, bindMsg) = mgr.BindShortcuts();
            SettingsStore.Shared.RunMode = HubRunMode.BundledWithAntigravity;
            StartupManager.SetEnabled(false);
            SettingsStore.Shared.HasCompletedFirstRunAutoBind = true;
            Console.WriteLine($"InstallDir: {(instOk ? "OK" : "FAIL")} ({instMsg})");
            Console.WriteLine($"Binding: {(bindOk ? "OK" : "WARN")} (count={count}, {bindMsg})");
            Environment.Exit(instOk ? 0 : 1);
            return;
        }

        if (e.Args.Any(a => string.Equals(a, "--unbind", StringComparison.OrdinalIgnoreCase)))
        {
            AttachStdoutIfNeeded();
            var mgr = new AntigravityBindingManager();
            var (_, count, msg) = mgr.UnbindAndRestoreShortcuts();
            SettingsStore.Shared.RunMode = HubRunMode.AlwaysResident;
            Console.WriteLine($"Unbound: count={count}, {msg}");
            Environment.Exit(0);
            return;
        }

        if (e.Args.Any(a => string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase)))
        {
            var silent = e.Args.Any(a => string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase));
            AttachStdoutIfNeeded();
            var msg = new AntigravityBindingManager().PerformFullUninstall();
            Console.WriteLine(msg);
            if (!silent)
            {
                System.Windows.MessageBox.Show(msg, "Antigravity Hub 卸载完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            Environment.Exit(0);
            return;
        }

        if (e.Args.Any(a => string.Equals(a, "--cli-report", StringComparison.OrdinalIgnoreCase)))
        {
            AttachStdoutIfNeeded();
            HubDiagnostics.RunCliReport();
            Environment.Exit(0);
            return;
        }

        if (e.Args.Any(a => string.Equals(a, "--self-test", StringComparison.OrdinalIgnoreCase)))
        {
            AttachStdoutIfNeeded();
            var exitCode = RunSelfTests();
            Environment.Exit(exitCode);
            return;
        }

        if (e.Args.Any(a => string.Equals(a, "--sandbox-smoke-test", StringComparison.OrdinalIgnoreCase)))
        {
            AttachStdoutIfNeeded();
            var exitCode = RunSandboxSmokeTest();
            Environment.Exit(exitCode);
            return;
        }

        var renderIdx = Array.FindIndex(e.Args, a => string.Equals(a, "--render-demo-assets", StringComparison.OrdinalIgnoreCase));
        if (renderIdx >= 0 && renderIdx + 1 < e.Args.Length)
        {
            AttachStdoutIfNeeded();
            RenderDemoAssets(e.Args[renderIdx + 1]);
            Environment.Exit(0);
            return;
        }

        var peekIdx = Array.FindIndex(e.Args, a => string.Equals(a, "--peek-banner", StringComparison.OrdinalIgnoreCase));
        if (peekIdx >= 0 && peekIdx + 1 < e.Args.Length)
        {
            var (email, plan) = new OfficialQuotaFetcher().PeekAccountBannerDirect(e.Args[peekIdx + 1]);
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { email, plan }));
            Environment.Exit(0);
            return;
        }

        _singleInstanceMutex = new Mutex(true, SingleInstanceMutexName, out var createdNew);
        _ownsSingleInstanceMutex = createdNew;
        if (!createdNew)
        {
            if (!_launchedViaAntigravityBridge && !_silentTrayStartup)
            {
                try
                {
                    using var evt = EventWaitHandle.OpenExisting(ShowUiEventName);
                    evt.Set();
                }
                catch
                {
                    // Existing instance may not expose wake handle yet
                }
            }
            Environment.Exit(0);
            return;
        }

        base.OnStartup(e);

        _showUiEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowUiEventName);
        _showUiListenerCts = new CancellationTokenSource();
        StartShowUiListener(_showUiEvent, _showUiListenerCts.Token);

        _vm = new HubViewModel();
        _autoExitEvaluator = new BundledAutoExitEvaluator(DateTimeOffset.UtcNow, _launchedViaAntigravityBridge);
        _controlCenterWindow = new ControlCenterWindow(_vm, onQuit: () => Shutdown(0));
        _controlCenterWindow.IsVisibleChanged += (_, _) => EvaluateBundledAutoExit();
        _hudWindow = new FloatingHudWindow(
            _vm,
            onOpenControlCenter: ToggleOrShowControlCenter,
            onToggleExpand: () => _vm.HudExpanded = !_vm.HudExpanded,
            onSwitchMode: newMode =>
            {
                _vm.HudExpanded = false;
                _vm.Settings.HudMode = newMode;
                _vm.NotifyHudSettingsChanged();
            });

        _vm.OnHudLayoutNeedUpdate += () => _hudWindow?.RefreshVisualsAndLayout();
        _vm.OnTrayNeedUpdate += () =>
        {
            UpdateTrayStatusAndMenus();
            EvaluateBundledAutoExit();
        };
        _vm.OnOpenControlCenterRequested += ToggleOrShowControlCenter;

        SetupSystemTray();
        SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;

        if (!_launchedViaAntigravityBridge && !SettingsStore.Shared.HasCompletedFirstRunAutoBind)
        {
            var mgr = new AntigravityBindingManager();
            mgr.EnsureInstalledInCanonicalDir();
            var boundOk = false;
            if (SettingsStore.Shared.RunMode == HubRunMode.BundledWithAntigravity)
            {
                (boundOk, _, _) = mgr.BindShortcuts();
                StartupManager.SetEnabled(false);
            }
            SettingsStore.Shared.HasCompletedFirstRunAutoBind = true;
            _vm.RefreshBindingStatus();
            if (boundOk)
            {
                _controlCenterWindow.ShowAndPositionSafely();
                _vm.ShowToast("已自动绑定到 Antigravity！以后点开 Antigravity 自动随启随关");
            }
        }

        SandboxManager.EnsureExistingSandboxLaunchersTriggerHub();
        _vm.StartMonitoring();
        _hudWindow.RefreshVisualsAndLayout();
        UpdateTrayStatusAndMenus();

        if (!_launchedViaAntigravityBridge && !_silentTrayStartup && !_controlCenterWindow.IsVisible)
        {
            _controlCenterWindow.ShowAndPositionSafely();
        }
    }

    private void StartShowUiListener(EventWaitHandle wakeEvent, CancellationToken token)
    {
        var thread = new Thread(() =>
        {
            WaitHandle[] handles = [wakeEvent, token.WaitHandle];
            while (!token.IsCancellationRequested)
            {
                try
                {
                    var idx = WaitHandle.WaitAny(handles);
                    if (idx == 0 && !token.IsCancellationRequested)
                    {
                        Dispatcher.BeginInvoke(ShowControlCenter);
                    }
                    else
                    {
                        break;
                    }
                }
                catch
                {
                    break;
                }
            }
        })
        {
            IsBackground = true,
            Name = "AntigravityHub_ShowUiListener"
        };
        thread.Start();
    }

    private void EvaluateBundledAutoExit()
    {
        if (_vm == null || _autoExitEvaluator == null) return;
        if (_autoExitEvaluator.ShouldExitNow(
            DateTimeOffset.UtcNow,
            _vm.Settings.RunMode,
            _vm.RunningInstances.Count,
            _controlCenterWindow?.IsVisible == true))
        {
            Shutdown(0);
        }
    }

    private static void AttachStdoutIfNeeded()
    {
        if (!Console.IsOutputRedirected)
            Win32Interop.AttachConsole(-1);
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
    }

    private void OnSystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.VisualStyle)
        {
            Dispatcher.BeginInvoke(() =>
            {
                _hudWindow?.RefreshVisualsAndLayout();
                _controlCenterWindow?.RefreshUI();
            });
        }
    }

    private void SetupSystemTray()
    {
        _trayBitmapIcon = CreateBrandTrayIcon();

        var menu = new Forms.ContextMenuStrip();
        _statusMenuItem = new Forms.ToolStripMenuItem("Antigravity Hub · 同步中...") { Enabled = false };
        menu.Items.Add(_statusMenuItem);
        menu.Items.Add("打开工作台", null, (_, _) => ShowControlCenter());
        menu.Items.Add(new Forms.ToolStripSeparator());

        var modeMenu = new Forms.ToolStripMenuItem("悬浮展示样式");
        _modeIslandItem = new Forms.ToolStripMenuItem("顶部横幅", null, (_, _) => SwitchHudMode(HudMode.DynamicIsland));
        _modeSideItem = new Forms.ToolStripMenuItem("侧边面板", null, (_, _) => SwitchHudMode(HudMode.SideRail));
        _modeHiddenItem = new Forms.ToolStripMenuItem("仅托盘图标", null, (_, _) => SwitchHudMode(HudMode.Hidden));
        modeMenu.DropDownItems.AddRange([_modeIslandItem, _modeSideItem, _modeHiddenItem]);
        menu.Items.Add(modeMenu);

        var bannerStyleMenu = new Forms.ToolStripMenuItem("悬浮横幅背景");
        _bannerSolidItem = new Forms.ToolStripMenuItem("纯色背景（推荐）", null, (_, _) => SwitchBannerStyle(HudBannerStyle.Solid));
        _bannerGradientItem = new Forms.ToolStripMenuItem("流光渐变", null, (_, _) => SwitchBannerStyle(HudBannerStyle.Gradient));
        bannerStyleMenu.DropDownItems.AddRange([_bannerSolidItem, _bannerGradientItem]);
        menu.Items.Add(bannerStyleMenu);

        var policyMenu = new Forms.ToolStripMenuItem("悬浮显示策略");
        _policyFollowItem = new Forms.ToolStripMenuItem("跟随 Antigravity 窗口", null, (_, _) => SwitchPolicy(HudVisibilityPolicy.FollowAntigravity));
        _policyTopItem = new Forms.ToolStripMenuItem("全局始终置顶", null, (_, _) => SwitchPolicy(HudVisibilityPolicy.AlwaysOnTop));
        policyMenu.DropDownItems.AddRange([_policyFollowItem, _policyTopItem]);
        menu.Items.Add(policyMenu);

        var themeMenu = new Forms.ToolStripMenuItem("界面配色主题");
        _themeSystemItem = new Forms.ToolStripMenuItem("跟随系统", null, (_, _) => SwitchAppearance(AppAppearanceMode.System));
        _themeDarkItem = new Forms.ToolStripMenuItem("深色模式", null, (_, _) => SwitchAppearance(AppAppearanceMode.Dark));
        _themeLightItem = new Forms.ToolStripMenuItem("浅色模式", null, (_, _) => SwitchAppearance(AppAppearanceMode.Light));
        themeMenu.DropDownItems.AddRange([_themeSystemItem, _themeDarkItem, _themeLightItem]);
        menu.Items.Add(themeMenu);

        var runModeMenu = new Forms.ToolStripMenuItem("运行与启动方式");
        _runModeBundledItem = new Forms.ToolStripMenuItem("随 Antigravity 一起启停（推荐）", null, (_, _) => _vm?.SetRunMode(HubRunMode.BundledWithAntigravity));
        _runModeResidentItem = new Forms.ToolStripMenuItem("独立托盘常驻（类似 Mac）", null, (_, _) => _vm?.SetRunMode(HubRunMode.AlwaysResident));
        runModeMenu.DropDownItems.AddRange([_runModeBundledItem, _runModeResidentItem]);
        menu.Items.Add(runModeMenu);

        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("刷新官方额度", null, (_, _) => _ = _vm?.RefreshLocalStateAsync(forceRescanInstances: true, triggerQuotaFetch: true));
        menu.Items.Add("重置全部位置", null, (_, _) =>
        {
            _vm?.Settings.ResetAllWindowPositions();
            _controlCenterWindow?.PositionSafely();
            _hudWindow?.RefreshVisualsAndLayout();
        });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出 Antigravity Hub", null, (_, _) => Shutdown(0));

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = _trayBitmapIcon,
            Text = "Antigravity Hub",
            ContextMenuStrip = menu,
            Visible = true
        };

        _trayIcon.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
            {
                ToggleOrShowControlCenter();
            }
        };
    }

    private void SwitchHudMode(HudMode mode)
    {
        if (_vm == null) return;
        _vm.HudExpanded = false;
        _vm.Settings.HudMode = mode;
        _vm.NotifyHudSettingsChanged();
    }

    private void SwitchBannerStyle(HudBannerStyle style)
    {
        if (_vm == null) return;
        _vm.Settings.HudBannerStyle = style;
        _vm.NotifyHudSettingsChanged();
    }

    private void SwitchPolicy(HudVisibilityPolicy policy)
    {
        if (_vm == null) return;
        _vm.Settings.HudVisibilityPolicy = policy;
        _vm.NotifyHudSettingsChanged();
    }

    private void SwitchAppearance(AppAppearanceMode mode)
    {
        if (_vm == null) return;
        _vm.Settings.AppearanceMode = mode;
        _vm.NotifyHudSettingsChanged();
    }

    private void UpdateTrayStatusAndMenus()
    {
        if (_vm == null || _trayIcon == null) return;

        var active = _vm.FocusedRunningInstance;
        if (_vm.Settings.ShowTrayTooltipQuota && active != null)
        {
            var q = active.OfficialQuota;
            var g5 = q.Gemini5h != null ? $"G5h {Formatters.QuotaPercent(q.Gemini5h.RemainingPercent)}" : "";
            var gw = q.GeminiWeekly != null ? $"周 {Formatters.QuotaPercent(q.GeminiWeekly.RemainingPercent)}" : "";
            var cw = q.ClaudeGptWeekly != null ? $"C周 {Formatters.QuotaPercent(q.ClaudeGptWeekly.RemainingPercent)}" : "";
            var parts = new[] { active.TierBadgeText, g5, gw, cw }.Where(s => !string.IsNullOrEmpty(s));
            var text = "Antigravity Hub · " + string.Join(" ", parts);
            _trayIcon.Text = text.Length > 63 ? text[..63] : text;
            if (_statusMenuItem != null) _statusMenuItem.Text = text;
        }
        else
        {
            _trayIcon.Text = "Antigravity Hub";
            if (_statusMenuItem != null) _statusMenuItem.Text = "Antigravity Hub · 等待客户端";
        }

        if (_modeIslandItem != null) _modeIslandItem.Checked = _vm.Settings.HudMode == HudMode.DynamicIsland;
        if (_modeSideItem != null) _modeSideItem.Checked = _vm.Settings.HudMode == HudMode.SideRail;
        if (_modeHiddenItem != null) _modeHiddenItem.Checked = _vm.Settings.HudMode == HudMode.Hidden;

        if (_bannerSolidItem != null) _bannerSolidItem.Checked = _vm.Settings.HudBannerStyle == HudBannerStyle.Solid;
        if (_bannerGradientItem != null) _bannerGradientItem.Checked = _vm.Settings.HudBannerStyle == HudBannerStyle.Gradient;

        if (_policyFollowItem != null) _policyFollowItem.Checked = _vm.Settings.HudVisibilityPolicy == HudVisibilityPolicy.FollowAntigravity;
        if (_policyTopItem != null) _policyTopItem.Checked = _vm.Settings.HudVisibilityPolicy == HudVisibilityPolicy.AlwaysOnTop;

        if (_themeSystemItem != null) _themeSystemItem.Checked = _vm.Settings.AppearanceMode == AppAppearanceMode.System;
        if (_themeDarkItem != null) _themeDarkItem.Checked = _vm.Settings.AppearanceMode == AppAppearanceMode.Dark;
        if (_themeLightItem != null) _themeLightItem.Checked = _vm.Settings.AppearanceMode == AppAppearanceMode.Light;

        if (_runModeBundledItem != null) _runModeBundledItem.Checked = _vm.Settings.RunMode == HubRunMode.BundledWithAntigravity;
        if (_runModeResidentItem != null) _runModeResidentItem.Checked = _vm.Settings.RunMode == HubRunMode.AlwaysResident;
    }

    private void ToggleOrShowControlCenter()
    {
        if (_controlCenterWindow == null) return;
        if (_controlCenterWindow.IsVisible)
            _controlCenterWindow.Hide();
        else
            _controlCenterWindow.ShowAndPositionSafely();
    }

    private void ShowControlCenter() => _controlCenterWindow?.ShowAndPositionSafely();

    private static int RunSelfTests()
    {
        Console.WriteLine("=== Antigravity Hub Windows Self-Test ===");
        var failed = 0;

        void Assert(bool cond, string label)
        {
            if (cond) Console.WriteLine($"[PASS] {label}");
            else { Console.WriteLine($"[FAIL] {label}"); failed++; }
        }

        // 1. ReportCard PNG export (with embedded brand logo)
        var vm = new HubViewModel();
        vm.SeedDemoDataForPreviews();
        var tempPng = Path.Combine(Path.GetTempPath(), $"ahub_selftest_report_{Guid.NewGuid():N}.png");
        try
        {
            var saved = ReportCardExporter.ExportReportCard(vm, customOutputPath: tempPng, copyToClipboard: false);
            var ok = !string.IsNullOrEmpty(saved) && File.Exists(tempPng) && new FileInfo(tempPng).Length > 30_000;
            Assert(ok, $"ReportCardExporter 2x PNG ({(File.Exists(tempPng) ? new FileInfo(tempPng).Length : 0)} bytes)");
        }
        finally
        {
            try { if (File.Exists(tempPng)) File.Delete(tempPng); } catch { }
        }

        // 2. Zero-Quota Handover Extraction on live transcripts
        var tracker = new ProcessTracker();
        var liveInstances = tracker.DiscoverInstalledInstances();
        var extractor = new HandoverExtractor();
        var convs = extractor.DiscoverRecentConversations(liveInstances, limit: 3);
        Assert(convs.Count > 0, $"HandoverExtractor discovered {convs.Count} conversation(s)");
        if (convs.FirstOrDefault() is { } first)
        {
            var res = extractor.GenerateZeroQuotaHandover(first);
            Assert(res != null && File.Exists(res.HandoverFilePath) && res.PastePrompt.Length > 50,
                $"HandoverExtractor snapshot created (turns={res?.UserTurnsExtracted ?? 0}, files={res?.EditedFilesCount ?? 0})");
            if (res != null) { try { File.Delete(res.HandoverFilePath); } catch { } }
        }

        // 3. StartupManager HKCU Run round-trip (restore original state)
        var prevStartup = StartupManager.IsEnabled;
        var setOn = StartupManager.SetEnabled(true);
        var readOn = StartupManager.IsEnabled;
        var runVal = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: false)?.GetValue("AntigravityHub") as string;
        var hasTrayFlag = !string.IsNullOrEmpty(runVal) && runVal.Contains("--startup-tray", StringComparison.OrdinalIgnoreCase);
        var setRestore = StartupManager.SetEnabled(prevStartup);
        var readRestored = StartupManager.IsEnabled == prevStartup;
        Assert(setOn && readOn && hasTrayFlag && setRestore && readRestored, "StartupManager HKCU Run round-trip (--startup-tray)");

        // 4. RouterManager HKCU antigravity:// round-trip (restore exact original command)
        var routerMgr = new RouterManager();
        var routerExe = routerMgr.ResolveRouterExePath();
        Assert(routerExe != null && File.Exists(routerExe), $"RouterManager located AntigravityRouter.exe ({routerExe ?? "null"})");
        if (routerExe != null)
        {
            using var cmdKey = Registry.CurrentUser.OpenSubKey(@"Software\Classes\antigravity\shell\open\command", writable: false);
            var origCmd = cmdKey?.GetValue(null) as string;
            var (actOk, _) = routerMgr.ActivateRouter();
            var activeStatus = routerMgr.GetRouterStatus();
            var (restOk, _) = routerMgr.RestoreOfficialHandler();
            if (!string.IsNullOrEmpty(origCmd))
            {
                using var wKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\antigravity\shell\open\command", writable: true);
                wKey?.SetValue(null, origCmd, RegistryValueKind.String);
            }
            Assert(actOk && activeStatus == SmartRouterStatus.Active && restOk, "RouterManager HKCU antigravity:// round-trip");
        }

        // 5. Window instantiation & ControlCenter UI build
        var prevBannerStyle = vm.Settings.HudBannerStyle;
        var prevHudMode = vm.Settings.HudMode;
        var cc = new ControlCenterWindow(vm, () => { });
        var hud = new FloatingHudWindow(vm, () => { }, () => { }, _ => { });
        var alert = new AlertBannerWindow();
        alert.Configure("Test", "Body", false);
        Assert(cc != null && hud != null && alert != null, "WPF Windows (ControlCenter / FloatingHUD / AlertBanner) instantiate cleanly");

        // 6. Opaque Top Banner brushes (zero bleed-through in both Solid & Gradient Light/Dark)
        var lightPal = new HubPalette(false);
        var darkPal = new HubPalette(true);
        var accent = HubPalette.FromHex("#F59E0B");
        var solidLight = FloatingHudWindow.BuildTopBannerBackgroundBrush(lightPal, accent, HudBannerStyle.Solid) as System.Windows.Media.SolidColorBrush;
        var solidDark = FloatingHudWindow.BuildTopBannerBackgroundBrush(darkPal, accent, HudBannerStyle.Solid) as System.Windows.Media.SolidColorBrush;
        var gradLight = FloatingHudWindow.BuildTopBannerBackgroundBrush(lightPal, accent, HudBannerStyle.Gradient) as System.Windows.Media.LinearGradientBrush;
        var gradDark = FloatingHudWindow.BuildTopBannerBackgroundBrush(darkPal, accent, HudBannerStyle.Gradient) as System.Windows.Media.LinearGradientBrush;
        var opaqueOk = lightPal.HudSurface.Color.A == 255
            && darkPal.HudSurface.Color.A == 255
            && lightPal.HudExpandedSurface.Color.A == 255
            && darkPal.HudExpandedSurface.Color.A == 255
            && solidLight?.Color.A == 255
            && solidDark?.Color.A == 255
            && gradLight != null && gradLight.GradientStops.All(s => s.Color.A == 255)
            && gradDark != null && gradDark.GradientStops.All(s => s.Color.A == 255);
        Assert(opaqueOk, "Top Banner & Expanded HUD surfaces are 100% opaque (A==255) in Solid and Gradient modes");

        // 7. Global Modern Control Styles loaded cleanly
        var flatStyle = UiChromeHelper.TryFindStyle("FlatButtonStyle");
        var switchStyle = UiChromeHelper.TryFindStyle("ModernSwitchStyle");
        var scrollStyle = UiChromeHelper.TryFindStyle("SlimScrollViewerStyle");
        var cbDarkStyle = UiChromeHelper.TryFindStyle("ModernComboBoxDarkStyle");
        var cbLightStyle = UiChromeHelper.TryFindStyle("ModernComboBoxLightStyle");
        Assert(flatStyle != null && switchStyle != null && scrollStyle != null && cbDarkStyle != null && cbLightStyle != null,
            "Custom WPF styles (FlatButton / ModernSwitch / SlimScrollViewer / ModernComboBox Dark+Light) loaded");

        // 8. ControlCenter Tab 1 zero-flicker & toast isolation
        if (cc != null)
        {
            cc.SelectedTabIndex = 1;
            cc.RefreshUI(ignoreVisibility: true);
            var tabBefore = cc.TabRebuildCount;
            var headerBefore = cc.HeaderRebuildCount;
            var toastBefore = cc.ToastUpdateCount;

            for (var i = 0; i < 5; i++)
                cc.RefreshUI(ignoreVisibility: true);
            vm.RunningInstances[0].MemoryMB += 64;
            cc.RefreshUI(ignoreVisibility: true);
            vm.ShowToast("自检轻提示");

            var tab1Stable = cc.TabRebuildCount == tabBefore
                && cc.HeaderRebuildCount == headerBefore
                && cc.ToastUpdateCount > toastBefore;
            Assert(tab1Stable, $"ControlCenter Tab 1 zero-flicker & Toast isolation (tabRebuildsDelta={cc.TabRebuildCount - tabBefore}, toastUpdatesDelta={cc.ToastUpdateCount - toastBefore})");

            // 9. ControlCenter Tab 0 in-place RAM update without rebuilding visual tree
            cc.SelectedTabIndex = 0;
            cc.RefreshUI(ignoreVisibility: true);
            var tab0Before = cc.TabRebuildCount;
            vm.RunningInstances[0].MemoryMB = 2648;
            cc.RefreshUI(ignoreVisibility: true);
            var ramText = cc.GetDisplayedRamTextForTest(vm.RunningInstances[0].Id);
            Assert(cc.TabRebuildCount == tab0Before && (ramText?.Contains("2648 MB") ?? false),
                $"ControlCenter Tab 0 in-place RAM update without rebuild (tabRebuildsDelta={cc.TabRebuildCount - tab0Before}, text='{ramText}')");
        }

        // 10. FloatingHudWindow zero-flicker signature caching
        if (hud != null)
        {
            vm.Settings.HudMode = HudMode.DynamicIsland;
            vm.Settings.HudBannerStyle = HudBannerStyle.Solid;
            hud.RenderHudIfDirty();
            var hudBefore = hud.HudRenderCount;
            for (var i = 0; i < 5; i++)
                hud.RenderHudIfDirty();
            var hudStableCount = hud.HudRenderCount - hudBefore;

            vm.Settings.HudBannerStyle = HudBannerStyle.Gradient;
            hud.RenderHudIfDirty();
            var hudToggleDelta = hud.HudRenderCount - hudBefore;

            Assert(hudStableCount == 0 && hudToggleDelta == 1,
                $"FloatingHudWindow signature cache zero-flicker (steadyDelta={hudStableCount}, toggleDelta={hudToggleDelta})");
        }

        vm.Settings.HudBannerStyle = prevBannerStyle;
        vm.Settings.HudMode = prevHudMode;
        cc?.ForceClose();
        hud?.Close();
        alert?.Close();

        // 11. AntigravityBindingManager isolated temp .lnk Bind -> Unbind round-trip
        var tempBindDir = Path.Combine(Path.GetTempPath(), $"ahub_bind_test_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(tempBindDir);
            var dummyOfficial = Path.Combine(tempBindDir, "Antigravity.exe");
            var dummyHub = Path.Combine(tempBindDir, "AntigravityHub.exe");
            File.WriteAllBytes(dummyOfficial, [1, 2, 3]);
            File.WriteAllBytes(dummyHub, [4, 5, 6]);
            var tempLnk = Path.Combine(tempBindDir, "Antigravity.lnk");

            var createdLnk = AntigravityBindingManager.TryWriteShortcut(tempLnk, new ShortcutBackupEntry
            {
                TargetPath = dummyOfficial,
                Arguments = "--reuse-window",
                WorkingDirectory = tempBindDir,
                IconLocation = $"{dummyOfficial},0",
                Description = "Antigravity Test Shortcut"
            });

            var extBackups = new Dictionary<string, ShortcutBackupEntry>(StringComparer.OrdinalIgnoreCase);
            var bindMgr = new AntigravityBindingManager();
            var (bindOk, boundCount, _) = bindMgr.BindShortcuts(dummyHub, [tempLnk], dummyOfficial, persistBackupsToSettings: false, extBackups);
            var boundEntry = AntigravityBindingManager.TryReadShortcut(tempLnk);
            var boundStatus = bindMgr.GetBindingStatus([tempLnk], dummyOfficial);

            var (unbindOk, restoredCount, _) = bindMgr.UnbindAndRestoreShortcuts([tempLnk], dummyOfficial, persistBackupsToSettings: false, extBackups);
            var restoredEntry = AntigravityBindingManager.TryReadShortcut(tempLnk);
            var restoredStatus = bindMgr.GetBindingStatus([tempLnk], dummyOfficial);

            var lnkRoundTripOk = createdLnk
                && bindOk && boundCount == 1
                && boundStatus == AntigravityBindingStatus.Bound
                && boundEntry != null
                && string.Equals(boundEntry.TargetPath, dummyHub, StringComparison.OrdinalIgnoreCase)
                && boundEntry.Arguments == "--launch-antigravity --reuse-window"
                && unbindOk && restoredCount == 1
                && restoredStatus == AntigravityBindingStatus.NotBound
                && restoredEntry != null
                && string.Equals(restoredEntry.TargetPath, dummyOfficial, StringComparison.OrdinalIgnoreCase)
                && restoredEntry.Arguments == "--reuse-window";

            Assert(lnkRoundTripOk, "AntigravityBindingManager .lnk Bind & Restore round-trip");
        }
        finally
        {
            try { if (Directory.Exists(tempBindDir)) Directory.Delete(tempBindDir, recursive: true); } catch { }
        }

        // 12. BundledAutoExitEvaluator state machine verification
        var t0 = DateTimeOffset.UtcNow;
        var eval = new BundledAutoExitEvaluator(t0, launchedViaBridge: true, closeGrace: TimeSpan.FromSeconds(8), bridgeStartupGrace: TimeSpan.FromSeconds(30));
        var e1 = !eval.ShouldExitNow(t0 + TimeSpan.FromSeconds(2), HubRunMode.BundledWithAntigravity, 1, false);
        var e2 = !eval.ShouldExitNow(t0 + TimeSpan.FromSeconds(10), HubRunMode.BundledWithAntigravity, 0, true); // Control Center visible blocks exit
        var e3 = !eval.ShouldExitNow(t0 + TimeSpan.FromSeconds(20), HubRunMode.AlwaysResident, 0, false); // Resident blocks exit
        var e4 = !eval.ShouldExitNow(t0 + TimeSpan.FromSeconds(25), HubRunMode.BundledWithAntigravity, 0, false); // First zero-count marks closedSince=t+25
        var e5 = !eval.ShouldExitNow(t0 + TimeSpan.FromSeconds(30), HubRunMode.BundledWithAntigravity, 0, false); // 5s < 8s grace
        var e6 = eval.ShouldExitNow(t0 + TimeSpan.FromSeconds(34), HubRunMode.BundledWithAntigravity, 0, false); // 9s >= 8s grace -> Exit!
        var e7 = !eval.ShouldExitNow(t0 + TimeSpan.FromSeconds(35), HubRunMode.BundledWithAntigravity, 1, false); // Relaunched -> reset
        Assert(e1 && e2 && e3 && e4 && e5 && e6 && e7, "BundledAutoExitEvaluator grace window & visibility state machine");

        // 13. Banner metadata parser for Ultra/Pro/Plus/Team/Free
        var (_, ultraPlan) = OfficialQuotaFetcher.ParseBannerMetadata("\x1B[36mAccount:\x1B[0m dev@example.com \x1B[33m(Google AI Ultra)\x1B[0m");
        var (_, proPlan) = OfficialQuotaFetcher.ParseBannerMetadata("Account: dev@example.com (Google AI Pro)");
        var (_, plusPlan) = OfficialQuotaFetcher.ParseBannerMetadata("Account: dev@example.com (Google AI Plus)");
        var (_, teamPlan) = OfficialQuotaFetcher.ParseBannerMetadata("Account: dev@example.com (Google Workspace Standard)");
        var (_, freePlan) = OfficialQuotaFetcher.ParseBannerMetadata("Account: dev@example.com (Free)");
        var badgeSnap = new OfficialQuotaSnapshot { PlanDisplayName = ultraPlan };
        var proSnap = new OfficialQuotaSnapshot { PlanDisplayName = proPlan };
        var tierParseOk = ultraPlan == "Google AI Ultra" && badgeSnap.ShortTierBadge == "ULTRA"
            && proPlan == "Google AI Pro" && proSnap.ShortTierBadge == "PRO"
            && plusPlan == "Google AI Plus"
            && teamPlan == "Google Workspace Standard"
            && freePlan == "Free";
        Assert(tierParseOk, "OfficialQuotaFetcher ANSI banner metadata parser (ULTRA/PRO/PLUS/TEAM/FREE)");

        // 14. Sandbox launch.cmd SSH_CONNECTION credential isolation upgrade & idempotency
        const string legacyLaunchCmd =
            "@echo off\r\n" +
            "chcp 65001 >nul 2>&1\r\n" +
            "set \"SANDBOX_HOME=%~dp0\"\r\n" +
            "set \"USERPROFILE=%SANDBOX_HOME%\"\r\n" +
            "set \"HOME=%SANDBOX_HOME%\"\r\n" +
            "set \"APPDATA=%SANDBOX_HOME%\\AppData\\Roaming\"\r\n" +
            "set \"LOCALAPPDATA=%SANDBOX_HOME%\\AppData\\Local\"\r\n" +
            "start \"\" \"C:\\Antigravity\\Antigravity.exe\" --user-data-dir=\"%SANDBOX_HOME%\\AppData\\Roaming\\Antigravity\" %*\r\n";
        var upgraded1 = SandboxManager.UpgradeSandboxLauncherContent(legacyLaunchCmd);
        var upgraded2 = SandboxManager.UpgradeSandboxLauncherContent(upgraded1);
        var idxBridge = upgraded1.IndexOf("--launched-from-sandbox", StringComparison.OrdinalIgnoreCase);
        var idxSsh = upgraded1.IndexOf("set \"SSH_CONNECTION=127.0.0.1 1234 127.0.0.1 22\"", StringComparison.Ordinal);
        var idxStart = upgraded1.IndexOf("start \"\" \"C:\\Antigravity", StringComparison.OrdinalIgnoreCase);
        Assert(
            idxBridge >= 0 && idxSsh > idxBridge && idxStart > idxSsh && upgraded1 == upgraded2,
            "SandboxManager UpgradeSandboxLauncherContent injects SSH_CONNECTION isolation idempotently");

        Console.WriteLine($"Self-test finished with {failed} failure(s).");
        return failed == 0 ? 0 : 1;
    }

    private static int RunSandboxSmokeTest()
    {
        Console.WriteLine("=== Antigravity Hub Windows Live Multi-Instance Sandbox Smoke Test ===");
        var tracker = new ProcessTracker();
        var mgr = new SandboxManager();
        var routerMgr = new RouterManager();

        var existing = tracker.DiscoverInstalledInstances();
        var created = mgr.CreateIsolatedInstance("SmokeTest", createShortcuts: true, existing);
        if (!created.Success)
        {
            Console.WriteLine($"[FAIL] CreateIsolatedInstance: {created.ErrorMessage}");
            return 1;
        }
        Console.WriteLine($"[PASS] Created isolated sandbox: {created.FullAppName}");

        var afterCreate = tracker.DiscoverInstalledInstances();
        var smokeInst = afterCreate.FirstOrDefault(i => i.Id == "smoketest");
        if (smokeInst == null || !File.Exists(smokeInst.LauncherPath))
        {
            Console.WriteLine("[FAIL] Sandbox not discovered or launcher missing");
            return 1;
        }
        Console.WriteLine($"[PASS] Discovered sandbox '{smokeInst.AppDisplayName}' -> {smokeInst.LauncherPath}");

        try
        {
            // Launch the isolated sandboxed Antigravity window
            tracker.FocusOrLaunch(smokeInst);
            Thread.Sleep(5000);

            var procs = tracker.ScanRunningProcesses();
            var primaryProc = procs.FirstOrDefault(p => p.SandboxHome == null);
            var smokeProc = procs.FirstOrDefault(p => string.Equals(p.SandboxHome, smokeInst.HomePath, StringComparison.OrdinalIgnoreCase));

            Console.WriteLine($"[INFO] Running main instances: count={procs.Count}, primaryPid={primaryProc?.Pid ?? 0}, smokePid={smokeProc?.Pid ?? 0}");
            if (primaryProc == null || smokeProc == null || primaryProc.Pid == smokeProc.Pid)
            {
                Console.WriteLine("[FAIL] Expected BOTH primary and isolated sandbox Antigravity.exe instances running concurrently");
                return 1;
            }
            Console.WriteLine("[PASS] Concurrent dual-instance isolation verified (distinct PIDs & --user-data-dir)");

            // Check AntigravityRouter.exe --status detects both
            var routerExe = routerMgr.ResolveRouterExePath();
            if (!string.IsNullOrEmpty(routerExe) && File.Exists(routerExe))
            {
                var rPsi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = routerExe,
                    Arguments = "--status",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    StandardOutputEncoding = Encoding.UTF8
                };
                using var rp = System.Diagnostics.Process.Start(rPsi);
                var rOut = rp?.StandardOutput.ReadToEnd() ?? string.Empty;
                rp?.WaitForExit(5000);
                var seesBoth = rOut.Contains("Running instances (2)", StringComparison.OrdinalIgnoreCase)
                            || (rOut.Contains("Primary", StringComparison.OrdinalIgnoreCase) && rOut.Contains("Smoketest", StringComparison.OrdinalIgnoreCase));
                Console.WriteLine(seesBoth ? "[PASS] AntigravityRouter --status detected both instances" : $"[FAIL] Router output:\n{rOut}");
                if (!seesBoth) return 1;
            }

            // Stop ONLY the smokeTest process tree (never touch primary!)
            try
            {
                using var sp = System.Diagnostics.Process.GetProcessById(smokeProc.Pid);
                sp.Kill(entireProcessTree: true);
                sp.WaitForExit(5000);
            }
            catch { }
            Thread.Sleep(1500);

            // Mode 1: Remove launcher only (keep data), verify hidden from DiscoverInstalledInstances
            var mode1Ok = mgr.RemoveSandboxInstance(smokeInst, purgeData: false);
            var afterMode1 = tracker.DiscoverInstalledInstances();
            var hiddenAfterMode1 = afterMode1.All(i => i.Id != "smoketest") && Directory.Exists(smokeInst.HomePath);
            if (!mode1Ok || !hiddenAfterMode1)
            {
                Console.WriteLine("[FAIL] Mode 1 uninstall (keep data) verification failed");
                return 1;
            }
            Console.WriteLine("[PASS] Mode 1 uninstall removed shortcuts/launcher and hid orphan sandbox while keeping data");

            // Mode 2: Purge sandbox directory completely
            var mode2Ok = mgr.RemoveSandboxInstance(smokeInst, purgeData: true);
            if (!mode2Ok || Directory.Exists(smokeInst.HomePath))
            {
                Console.WriteLine("[FAIL] Mode 2 uninstall (purge data) failed");
                return 1;
            }
            Console.WriteLine("[PASS] Mode 2 uninstall completely purged sandbox directory");
            return 0;
        }
        finally
        {
            // Safety cleanup in case any smoketest process or dir remained
            foreach (var p in tracker.ScanRunningProcesses().Where(x => string.Equals(x.SandboxHome, smokeInst.HomePath, StringComparison.OrdinalIgnoreCase)))
            {
                try { System.Diagnostics.Process.GetProcessById(p.Pid).Kill(entireProcessTree: true); } catch { }
            }
            Thread.Sleep(500);
            mgr.RemoveSandboxInstance(smokeInst, purgeData: true);
        }
    }

    private static void RenderDemoAssets(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var vm = new HubViewModel();
        vm.SeedDemoDataForPreviews();

        var cc = new ControlCenterWindow(vm, () => { });
        cc.RenderPreviewToPng(Path.Combine(outDir, "preview-control-center-dark.png"), isDark: true, tabIndex: 0);
        cc.RenderPreviewToPng(Path.Combine(outDir, "preview-control-center-light.png"), isDark: false, tabIndex: 0);
        cc.RenderPreviewToPng(Path.Combine(outDir, "preview-settings-dark.png"), isDark: true, tabIndex: 1);
        cc.RenderPreviewToPng(Path.Combine(outDir, "preview-settings-light.png"), isDark: false, tabIndex: 1);
        cc.RenderPreviewToPng(Path.Combine(outDir, "preview-modules-dark.png"), isDark: true, tabIndex: 2);
        cc.RenderPreviewToPng(Path.Combine(outDir, "preview-modules-light.png"), isDark: false, tabIndex: 2);

        var hud = new FloatingHudWindow(vm, () => { }, () => { }, _ => { });
        hud.RenderPreviewToPng(Path.Combine(outDir, "preview-top-banner-solid-light.png"), isDark: false, HudMode.DynamicIsland, expanded: false, HudBannerStyle.Solid);
        hud.RenderPreviewToPng(Path.Combine(outDir, "preview-top-banner-solid-dark.png"), isDark: true, HudMode.DynamicIsland, expanded: false, HudBannerStyle.Solid);
        hud.RenderPreviewToPng(Path.Combine(outDir, "preview-top-banner-gradient-light.png"), isDark: false, HudMode.DynamicIsland, expanded: false, HudBannerStyle.Gradient);
        hud.RenderPreviewToPng(Path.Combine(outDir, "preview-top-banner-gradient-dark.png"), isDark: true, HudMode.DynamicIsland, expanded: false, HudBannerStyle.Gradient);
        hud.RenderPreviewToPng(Path.Combine(outDir, "preview-top-banner-expanded-dark.png"), isDark: true, HudMode.DynamicIsland, expanded: true, HudBannerStyle.Solid);
        hud.RenderPreviewToPng(Path.Combine(outDir, "preview-side-panel-light.png"), isDark: false, HudMode.SideRail, expanded: false);

        ReportCardExporter.ExportReportCard(vm, Path.Combine(outDir, "preview-report-card.png"), copyToClipboard: false);
        cc.ForceClose();
        hud.Close();
        Console.WriteLine($"Rendered Windows preview assets to: {outDir}");
    }

    private static Icon CreateBrandTrayIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var bgBrush = new LinearGradientBrush(
                new Rectangle(2, 2, 28, 28),
                Color.FromArgb(255, 56, 189, 248),
                Color.FromArgb(255, 245, 158, 11),
                45f);
            using var path = CreateRoundedRect(new Rectangle(2, 2, 28, 28), 7);
            g.FillPath(bgBrush, path);

            using var pen = new Pen(Color.White, 2.2f) { LineJoin = LineJoin.Round };
            // Three stacked horizontal chevrons representing layered Hub monitors
            g.DrawLines(pen, new System.Drawing.Point[] { new(9, 12), new(16, 8), new(23, 12), new(16, 16), new(9, 12) });
            g.DrawLines(pen, new System.Drawing.Point[] { new(9, 17), new(16, 21), new(23, 17) });
            g.DrawLines(pen, new System.Drawing.Point[] { new(9, 22), new(16, 26), new(23, 22) });
        }

        var hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }

    private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
        _showUiListenerCts?.Cancel();
        _showUiListenerCts?.Dispose();
        _showUiEvent?.Dispose();
        _vm?.StopMonitoring();
        if (_controlCenterWindow != null)
        {
            _controlCenterWindow.ForceClose();
        }
        _hudWindow?.Close();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        _trayBitmapIcon?.Dispose();
        if (_ownsSingleInstanceMutex)
        {
            try { _singleInstanceMutex?.ReleaseMutex(); } catch { }
        }
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
