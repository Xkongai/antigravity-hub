using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using AntigravityHub.Models;
using AntigravityHub.Services;

namespace AntigravityHub.ViewModels;

public sealed class HubViewModel : INotifyPropertyChanged
{
    private static readonly TimeSpan[] ColdStartRetryDelays =
    [
        TimeSpan.FromSeconds(4),
        TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(20)
    ];

    public SettingsStore Settings { get; } = SettingsStore.Shared;

    private readonly ProcessTracker _processTracker = new();
    private readonly TokenMonitor _tokenMonitor = new();
    private readonly OfficialQuotaFetcher _quotaFetcher = new();
    private readonly HandoverExtractor _handoverExtractor = new();
    private readonly SandboxManager _sandboxManager = new();
    private readonly RouterManager _routerManager = new();
    private readonly AntigravityBindingManager _bindingManager = new();
    private readonly int _hubPid = Environment.ProcessId;

    private readonly Dispatcher _dispatcher;
    private DispatcherTimer? _processTimer;
    private DispatcherTimer? _fastWindowTimer;
    private DispatcherTimer? _officialQuotaTimer;

    private bool _isRefreshingLocal;
    private readonly Dictionary<string, OfficialQuotaSnapshot> _quotaCacheByHome = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _quotaInFlightHomes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _loginRequestedAt = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _lastAutoProbeAt = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _transientRetryCountByHome = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CancellationTokenSource> _transientRetryCts = new(StringComparer.OrdinalIgnoreCase);

    private List<AntigravityInstanceState> _instances = [];
    private ActiveAntigravityWindowInfo? _activeWindowInfo;
    private SmartRouterStatus _routerStatus = SmartRouterStatus.NotInstalled;
    private AntigravityBindingStatus _bindingStatus = AntigravityBindingStatus.NotBound;
    private bool _isFetchingOfficialQuotas;
    private bool _isCreatingInstance;
    private List<RecentConversationSummary> _recentConversations = [];
    private string _selectedHandoverConversationId = string.Empty;
    private string? _lastHandoverFilePath;
    private bool _hudExpanded;
    private string? _toastMessage;
    private CancellationTokenSource? _toastCts;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? OnHudLayoutNeedUpdate;
    public event Action? OnTrayNeedUpdate;
    public event Action? OnOpenControlCenterRequested;
    public event Action? OnControlCenterDataChanged;

    public HubViewModel()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
        var discovered = _processTracker.DiscoverInstalledInstances();
        foreach (var inst in discovered)
        {
            var cached = Settings.GetCachedBadge(inst.HomePath);
            if (cached != null)
            {
                inst.OfficialQuota.PlanDisplayName = cached.PlanDisplayName;
                inst.OfficialQuota.AccountEmail = cached.AccountEmail;
            }
        }
        _instances = discovered;
        _bindingStatus = _bindingManager.GetBindingStatus();
    }

    public List<AntigravityInstanceState> Instances
    {
        get => _instances;
        private set { _instances = value; OnChanged(); }
    }

    public ActiveAntigravityWindowInfo? ActiveWindowInfo
    {
        get => _activeWindowInfo;
        private set { _activeWindowInfo = value; OnChanged(); }
    }

    public SmartRouterStatus RouterStatus
    {
        get => _routerStatus;
        private set { if (_routerStatus != value) { _routerStatus = value; OnChanged(); } }
    }

    public AntigravityBindingStatus BindingStatus
    {
        get => _bindingStatus;
        private set { if (_bindingStatus != value) { _bindingStatus = value; OnChanged(); } }
    }

    public bool IsFetchingOfficialQuotas
    {
        get => _isFetchingOfficialQuotas;
        private set { if (_isFetchingOfficialQuotas != value) { _isFetchingOfficialQuotas = value; OnChanged(); } }
    }

    public bool IsCreatingInstance
    {
        get => _isCreatingInstance;
        private set { if (_isCreatingInstance != value) { _isCreatingInstance = value; OnChanged(); } }
    }

    public List<RecentConversationSummary> RecentConversations
    {
        get => _recentConversations;
        private set { _recentConversations = value; OnChanged(); }
    }

    public string SelectedHandoverConversationId
    {
        get => _selectedHandoverConversationId;
        set { if (_selectedHandoverConversationId != value) { _selectedHandoverConversationId = value; OnChanged(); } }
    }

    public string? LastHandoverFilePath
    {
        get => _lastHandoverFilePath;
        private set { if (_lastHandoverFilePath != value) { _lastHandoverFilePath = value; OnChanged(); } }
    }

    public bool HudExpanded
    {
        get => _hudExpanded;
        set
        {
            if (_hudExpanded != value)
            {
                _hudExpanded = value;
                OnChanged();
                OnHudLayoutNeedUpdate?.Invoke();
            }
        }
    }

    public string? ToastMessage
    {
        get => _toastMessage;
        private set { _toastMessage = value; OnChanged(); }
    }

    public IReadOnlyList<AntigravityInstanceState> RunningInstances =>
        _instances.Where(i => i.IsRunning).ToList();

    public IReadOnlyList<AntigravityInstanceState> OfflineInstances =>
        _instances.Where(i => !i.IsRunning).ToList();

    public AntigravityInstanceState? FocusedRunningInstance =>
        RunningInstances.FirstOrDefault(i => i.IsFrontmostAntigravity) ?? RunningInstances.FirstOrDefault();

    private IReadOnlyList<AntigravityInstanceState> SummaryScope =>
        RunningInstances.Count > 0 ? RunningInstances : _instances;

    public long TotalTodayTokens => SummaryScope.Sum(i => i.Metrics.TodayTotalIO);
    public long TotalTodayOutput => SummaryScope.Sum(i => i.Metrics.TodayOutput);
    public long TotalMonthTokens => SummaryScope.Sum(i => i.Metrics.MonthTotalIO);
    public long TotalMonthOutput => SummaryScope.Sum(i => i.Metrics.MonthOutput);

    public double? TotalTodayCacheHitPercent
    {
        get
        {
            var inp = SummaryScope.Sum(i => i.Metrics.TodayInput);
            var cache = SummaryScope.Sum(i => i.Metrics.TodayCacheRead);
            var denom = inp + cache;
            return denom > 0 ? (double)cache / denom * 100.0 : null;
        }
    }

    public double? TotalMonthCacheHitPercent
    {
        get
        {
            var inp = SummaryScope.Sum(i => i.Metrics.MonthInput);
            var cache = SummaryScope.Sum(i => i.Metrics.MonthCacheRead);
            var denom = inp + cache;
            return denom > 0 ? (double)cache / denom * 100.0 : null;
        }
    }

    public List<DailyTokenPoint> AggregatedDaily7d
    {
        get
        {
            var scope = SummaryScope;
            var template = scope.FirstOrDefault()?.Metrics.Daily7d;
            if (template == null || template.Count != 7) return [];

            var result = new List<DailyTokenPoint>(7);
            for (var idx = 0; idx < 7; idx++)
            {
                var sumTotal = scope.Sum(inst => inst.Metrics.Daily7d.Count == 7 ? inst.Metrics.Daily7d[idx].TotalTokens : 0);
                var sumOut = scope.Sum(inst => inst.Metrics.Daily7d.Count == 7 ? inst.Metrics.Daily7d[idx].OutputTokens : 0);
                result.Add(new DailyTokenPoint(
                    template[idx].Id,
                    template[idx].Label,
                    sumTotal,
                    sumOut,
                    template[idx].IsToday));
            }
            return result;
        }
    }

    public string? RecommendedInstanceId
    {
        get
        {
            var running = RunningInstances;
            if (!Settings.EnableMultiAccountEnhancements || running.Count <= 1) return null;
            var loaded = running.Where(i => i.OfficialQuota.Status == OfficialQuotaStatusKind.Loaded).ToList();
            if (loaded.Count <= 1) return null;
            return loaded.MaxBy(i => i.OfficialQuota.HeadroomScore)?.Id;
        }
    }

    public void StartMonitoring()
    {
        _ = RefreshLocalStateAsync(forceRescanInstances: true, triggerQuotaFetch: true);
        _ = RefreshRecentConversationsAsync();

        _processTimer?.Stop();
        _processTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        _processTimer.Tick += (_, _) => _ = RefreshLocalStateAsync(forceRescanInstances: false, triggerQuotaFetch: false);
        _processTimer.Start();

        _fastWindowTimer?.Stop();
        _fastWindowTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _fastWindowTimer.Tick += (_, _) => RefreshActiveWindowOnly();
        _fastWindowTimer.Start();

        _officialQuotaTimer?.Stop();
        _officialQuotaTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(180) };
        _officialQuotaTimer.Tick += (_, _) => RefreshOfficialQuotas(force: true);
        _officialQuotaTimer.Start();
    }

    public void StopMonitoring()
    {
        _processTimer?.Stop();
        _fastWindowTimer?.Stop();
        _officialQuotaTimer?.Stop();
        foreach (var cts in _transientRetryCts.Values)
        {
            cts.Cancel();
            cts.Dispose();
        }
        _transientRetryCts.Clear();
    }

    public async Task RefreshLocalStateAsync(bool forceRescanInstances = true, bool triggerQuotaFetch = false)
    {
        if (_isRefreshingLocal) return;
        _isRefreshingLocal = true;

        try
        {
            var existingList = forceRescanInstances
                ? _processTracker.DiscoverInstalledInstances()
                : _instances.ToList();

            foreach (var inst in existingList)
            {
                var cached = Settings.GetCachedBadge(inst.HomePath);
                if (cached != null)
                {
                    if (string.IsNullOrEmpty(inst.OfficialQuota.PlanDisplayName))
                        inst.OfficialQuota.PlanDisplayName = cached.PlanDisplayName;
                    if (string.IsNullOrEmpty(inst.OfficialQuota.AccountEmail))
                        inst.OfficialQuota.AccountEmail = cached.AccountEmail;
                }
            }

            var cachedQuotasSnapshot = new Dictionary<string, OfficialQuotaSnapshot>(_quotaCacheByHome, StringComparer.OrdinalIgnoreCase);
            var loginReqSnapshot = new Dictionary<string, DateTimeOffset>(_loginRequestedAt, StringComparer.OrdinalIgnoreCase);
            var lastProbeSnapshot = new Dictionary<string, DateTimeOffset>(_lastAutoProbeAt, StringComparer.OrdinalIgnoreCase);
            var now = DateTimeOffset.UtcNow;

            var (updated, activeWin, routerStatus, newlyStartedHomes) = await Task.Run(() =>
            {
                var runningProcs = _processTracker.ScanRunningProcesses();
                var pidSet = new HashSet<int>();
                var newlyStarted = new List<(string home, string appData)>();

                foreach (var inst in existingList)
                {
                    var wasRunning = inst.IsRunning;
                    var proc = inst.Id == "primary"
                        ? runningProcs.FirstOrDefault(p => p.SandboxHome == null)
                        : runningProcs.FirstOrDefault(p => string.Equals(p.SandboxHome, inst.HomePath, StringComparison.OrdinalIgnoreCase));

                    if (proc != null)
                    {
                        inst.IsRunning = true;
                        inst.Pid = proc.Pid;
                        inst.MemoryMB = proc.MemoryMB;
                        inst.MainWindowHandle = proc.MainWindowHandle;
                        pidSet.Add(proc.Pid);

                        if (!wasRunning || !cachedQuotasSnapshot.ContainsKey(inst.HomePath))
                        {
                            newlyStarted.Add((inst.HomePath, inst.AppDataPath));
                        }
                        else if (cachedQuotasSnapshot.TryGetValue(inst.HomePath, out var prevQ)
                                 && prevQ.Status == OfficialQuotaStatusKind.NeedsLogin)
                        {
                            var lastProbe = lastProbeSnapshot.GetValueOrDefault(inst.HomePath, prevQ.FetchedAt ?? DateTimeOffset.MinValue);
                            var recentlyActivated = loginReqSnapshot.TryGetValue(inst.HomePath, out var reqAt)
                                && (now - reqAt).TotalSeconds < 300
                                && (now - lastProbe).TotalSeconds >= 5.0;
                            var stateTouched = (now - lastProbe).TotalSeconds >= 3.5
                                && LatestCliStateMtime(inst.HomePath, inst.AppDataPath) > (prevQ.FetchedAt ?? DateTimeOffset.MinValue);

                            if (recentlyActivated || stateTouched)
                            {
                                newlyStarted.Add((inst.HomePath, inst.AppDataPath));
                            }
                        }
                    }
                    else
                    {
                        inst.IsRunning = false;
                        inst.Pid = null;
                        inst.MainWindowHandle = IntPtr.Zero;
                        inst.MemoryMB = 0;
                    }

                    inst.Metrics = _tokenMonitor.CollectMetrics(inst.HomePath);

                    if (cachedQuotasSnapshot.TryGetValue(inst.HomePath, out var q))
                    {
                        inst.OfficialQuota = q.Clone();
                    }
                    else if (string.IsNullOrWhiteSpace(inst.OfficialQuota.AccountEmail))
                    {
                        var diskEmail = _quotaFetcher.TryReadEmailFromAppStorage(inst.HomePath, inst.AppDataPath);
                        if (!string.IsNullOrWhiteSpace(diskEmail))
                            inst.OfficialQuota.AccountEmail = diskEmail;
                    }
                }

                var active = _processTracker.DetectActiveAntigravityWindow(pidSet, _hubPid);
                foreach (var inst in existingList)
                {
                    inst.IsFrontmostAntigravity = active != null && inst.Pid == active.Pid;
                }
                var rStatus = _routerManager.GetRouterStatus();

                return (existingList, active, rStatus, newlyStarted);
            });

            Instances = updated;
            ActiveWindowInfo = activeWin;
            RouterStatus = routerStatus;
            NotifyDerivedChanged();
            OnHudLayoutNeedUpdate?.Invoke();
            OnTrayNeedUpdate?.Invoke();
            OnControlCenterDataChanged?.Invoke();

            if (triggerQuotaFetch)
            {
                RefreshOfficialQuotas(force: true);
            }
            else if (newlyStartedHomes.Count > 0)
            {
                var probeNow = DateTimeOffset.UtcNow;
                foreach (var (home, appData) in newlyStartedHomes)
                {
                    _lastAutoProbeAt[home] = probeNow;
                    _transientRetryCountByHome[home] = 0;
                    _ = FetchOfficialQuotaForHomeAsync(home, appData, force: true);
                }
            }
        }
        finally
        {
            _isRefreshingLocal = false;
        }
    }

    public void RefreshOfficialQuotas(bool force)
    {
        if (force)
        {
            _transientRetryCountByHome.Clear();
            foreach (var cts in _transientRetryCts.Values)
            {
                cts.Cancel();
                cts.Dispose();
            }
            _transientRetryCts.Clear();
        }

        foreach (var inst in RunningInstances)
        {
            _ = FetchOfficialQuotaForHomeAsync(inst.HomePath, inst.AppDataPath, force);
        }
    }

    private async Task FetchOfficialQuotaForHomeAsync(string homePath, string appDataPath, bool force)
    {
        if (_quotaInFlightHomes.Contains(homePath)) return;
        if (!force
            && _quotaCacheByHome.TryGetValue(homePath, out var existing)
            && existing.Status == OfficialQuotaStatusKind.Loaded
            && existing.FetchedAt is DateTimeOffset ts
            && (DateTimeOffset.UtcNow - ts).TotalSeconds < 120)
        {
            return;
        }

        _quotaInFlightHomes.Add(homePath);
        IsFetchingOfficialQuotas = true;

        try
        {
            _quotaCacheByHome.TryGetValue(homePath, out var prev);
            var diskCached = Settings.GetCachedBadge(homePath);
            var cachedEmail = prev?.AccountEmail ?? diskCached?.AccountEmail;
            var cachedPlan = prev?.PlanDisplayName ?? diskCached?.PlanDisplayName;
            var diskEmail = _quotaFetcher.TryReadEmailFromAppStorage(homePath, appDataPath);
            var accountSwitched = !string.IsNullOrWhiteSpace(diskEmail)
                                  && !string.IsNullOrWhiteSpace(cachedEmail)
                                  && !string.Equals(diskEmail, cachedEmail, StringComparison.OrdinalIgnoreCase);
            var needMetadata = accountSwitched || string.IsNullOrWhiteSpace(cachedPlan);

            var snap = await Task.Run(() => _quotaFetcher.FetchOfficialQuota(homePath, appDataPath, needMetadata));
            var merged = snap;

            switch (merged.Status)
            {
                case OfficialQuotaStatusKind.Loaded:
                    _transientRetryCountByHome[homePath] = 0;
                    CancelRetryForHome(homePath);

                    var prevEmail = prev?.AccountEmail ?? diskCached?.AccountEmail;
                    var prevPlan = prev?.PlanDisplayName ?? diskCached?.PlanDisplayName;
                    var sameAccount = string.IsNullOrEmpty(merged.AccountEmail)
                                      || string.IsNullOrEmpty(prevEmail)
                                      || string.Equals(merged.AccountEmail, prevEmail, StringComparison.OrdinalIgnoreCase);
                    if (sameAccount)
                    {
                        if (string.IsNullOrEmpty(merged.PlanDisplayName)) merged.PlanDisplayName = prevPlan;
                        if (string.IsNullOrEmpty(merged.AccountEmail)) merged.AccountEmail = prevEmail;
                    }
                    Settings.SaveCachedBadge(homePath, merged.PlanDisplayName, merged.AccountEmail);
                    break;

                case OfficialQuotaStatusKind.Unavailable:
                    var isStillRunning = _instances.Any(i => string.Equals(i.HomePath, homePath, StringComparison.OrdinalIgnoreCase) && i.IsRunning);
                    var attempt = _transientRetryCountByHome.GetValueOrDefault(homePath, 0);

                    // Preserve previous valid quota snapshot on transient background refresh hiccups
                    if (prev != null && prev.Status == OfficialQuotaStatusKind.Loaded)
                    {
                        merged = prev.Clone();
                    }
                    else if (isStillRunning && attempt < ColdStartRetryDelays.Length)
                    {
                        merged = new OfficialQuotaSnapshot
                        {
                            Status = OfficialQuotaStatusKind.Loading,
                            PlanDisplayName = prev?.PlanDisplayName ?? diskCached?.PlanDisplayName,
                            AccountEmail = prev?.AccountEmail ?? diskCached?.AccountEmail
                        };
                    }

                    if (isStillRunning && attempt < ColdStartRetryDelays.Length)
                    {
                        _transientRetryCountByHome[homePath] = attempt + 1;
                        ScheduleColdStartRetry(homePath, appDataPath, ColdStartRetryDelays[attempt]);
                    }
                    break;

                default:
                    _transientRetryCountByHome[homePath] = 0;
                    CancelRetryForHome(homePath);
                    break;
            }

            _quotaCacheByHome[homePath] = merged;
            string? syncedName = null;
            foreach (var inst in _instances.Where(i => string.Equals(i.HomePath, homePath, StringComparison.OrdinalIgnoreCase)))
            {
                inst.OfficialQuota = merged.Clone();
                syncedName = inst.AppDisplayName;
                LowQuotaNotifier.Shared.Evaluate(inst, Settings.EnableLowQuotaAlerts);
            }

            if (merged.Status == OfficialQuotaStatusKind.Loaded && _loginRequestedAt.Remove(homePath))
            {
                ShowToast($"已自动同步 {syncedName ?? "该账号"} 的官方额度");
            }

            OnChanged(nameof(Instances));
            NotifyDerivedChanged();
            OnHudLayoutNeedUpdate?.Invoke();
            OnTrayNeedUpdate?.Invoke();
            OnControlCenterDataChanged?.Invoke();
        }
        finally
        {
            _quotaInFlightHomes.Remove(homePath);
            IsFetchingOfficialQuotas = _quotaInFlightHomes.Count > 0;
        }
    }

    private void ScheduleColdStartRetry(string homePath, string appDataPath, TimeSpan delay)
    {
        CancelRetryForHome(homePath);
        var cts = new CancellationTokenSource();
        _transientRetryCts[homePath] = cts;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delay, cts.Token);
                await _dispatcher.InvokeAsync(() =>
                {
                    if (cts.IsCancellationRequested) return;
                    if (_transientRetryCts.TryGetValue(homePath, out var current) && current == cts)
                    {
                        _transientRetryCts.Remove(homePath);
                        cts.Dispose();
                    }
                    if (_instances.Any(i => string.Equals(i.HomePath, homePath, StringComparison.OrdinalIgnoreCase) && i.IsRunning))
                    {
                        _ = FetchOfficialQuotaForHomeAsync(homePath, appDataPath, force: true);
                    }
                });
            }
            catch (OperationCanceledException)
            {
                // Cancelled cleanly
            }
        });
    }

    private void CancelRetryForHome(string homePath)
    {
        if (_transientRetryCts.Remove(homePath, out var cts))
        {
            cts.Cancel();
            cts.Dispose();
        }
    }

    public void RefreshActiveWindowOnly()
    {
        var pidSet = _instances
            .Where(i => i.Pid.HasValue)
            .Select(i => i.Pid!.Value)
            .ToHashSet();

        var activeWin = _processTracker.DetectActiveAntigravityWindow(pidSet, _hubPid);

        var wasFront = _activeWindowInfo?.IsSystemFrontmost ?? false;
        var nowFront = activeWin?.IsSystemFrontmost ?? false;
        var changedPid = activeWin?.Pid != _activeWindowInfo?.Pid;
        var changedFront = nowFront != wasFront;
        var changedBounds = activeWin?.BoundsPx != _activeWindowInfo?.BoundsPx;

        if (!changedPid && !changedFront && !changedBounds)
            return;

        ActiveWindowInfo = activeWin;
        foreach (var inst in _instances)
        {
            inst.IsFrontmostAntigravity = activeWin != null && inst.Pid == activeWin.Pid;
        }

        OnChanged(nameof(Instances));
        OnChanged(nameof(FocusedRunningInstance));
        OnHudLayoutNeedUpdate?.Invoke();
        if (changedPid)
        {
            OnTrayNeedUpdate?.Invoke();
        }

        if (!wasFront && nowFront && _loginRequestedAt.Count > 0)
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var inst in RunningInstances)
            {
                if (_loginRequestedAt.TryGetValue(inst.HomePath, out var reqAt)
                    && (now - reqAt).TotalSeconds < 300
                    && _quotaCacheByHome.TryGetValue(inst.HomePath, out var cachedQ)
                    && cachedQ.Status == OfficialQuotaStatusKind.NeedsLogin
                    && (now - _lastAutoProbeAt.GetValueOrDefault(inst.HomePath, DateTimeOffset.MinValue)).TotalSeconds >= 4.0)
                {
                    _lastAutoProbeAt[inst.HomePath] = now;
                    _ = FetchOfficialQuotaForHomeAsync(inst.HomePath, inst.AppDataPath, force: true);
                }
            }
        }
    }

    public void FocusOrLaunch(AntigravityInstanceState inst)
    {
        _processTracker.FocusOrLaunch(inst);
        HudExpanded = false;
        _ = Task.Run(async () =>
        {
            await Task.Delay(600);
            await _dispatcher.InvokeAsync(() => _ = RefreshLocalStateAsync(forceRescanInstances: false, triggerQuotaFetch: false));
        });
    }

    public void OpenLoginForInstance(AntigravityInstanceState inst)
    {
        var now = DateTimeOffset.UtcNow;
        _loginRequestedAt[inst.HomePath] = now;
        _lastAutoProbeAt[inst.HomePath] = now;
        _processTracker.FocusOrLaunch(inst);
        ShowToast($"已切至 {inst.AppDisplayName}，登录后将全自动同步官方额度");
    }

    public void RequestOpenControlCenter() => OnOpenControlCenterRequested?.Invoke();

    public void NotifyHudSettingsChanged()
    {
        OnHudLayoutNeedUpdate?.Invoke();
        OnTrayNeedUpdate?.Invoke();
        OnControlCenterDataChanged?.Invoke();
    }

    public void RefreshRouterStatus()
    {
        RouterStatus = _routerManager.GetRouterStatus();
        OnControlCenterDataChanged?.Invoke();
    }

    public void RefreshBindingStatus()
    {
        BindingStatus = _bindingManager.GetBindingStatus();
        OnControlCenterDataChanged?.Invoke();
    }

    public void SetRunMode(HubRunMode mode)
    {
        Settings.RunMode = mode;
        if (mode == HubRunMode.BundledWithAntigravity)
        {
            _bindingManager.EnsureInstalledInCanonicalDir();
            var (ok, _, msg) = _bindingManager.BindShortcuts();
            Settings.LaunchAtLogin = false;
            Settings.HasCompletedFirstRunAutoBind = true;
            BindingStatus = _bindingManager.GetBindingStatus();
            NotifyHudSettingsChanged();
            ShowToast(ok ? "已绑定到 Antigravity！打开即启动，全关自动退出" : msg);
        }
        else
        {
            _bindingManager.UnbindAndRestoreShortcuts();
            BindingStatus = _bindingManager.GetBindingStatus();
            NotifyHudSettingsChanged();
            ShowToast("已切换为独立托盘常驻，并自动恢复官方 Antigravity 快捷方式");
        }
    }

    public void RebindAntigravityShortcuts()
    {
        _bindingManager.EnsureInstalledInCanonicalDir();
        var (ok, _, msg) = _bindingManager.BindShortcuts();
        Settings.HasCompletedFirstRunAutoBind = true;
        BindingStatus = _bindingManager.GetBindingStatus();
        NotifyHudSettingsChanged();
        ShowToast(ok ? msg : msg);
    }

    public void ActivateSmartRouter()
    {
        var (ok, message) = _routerManager.ActivateRouter();
        RefreshRouterStatus();
        ShowToast(message);
    }

    public void RestoreOfficialRouterHandler()
    {
        var (ok, message) = _routerManager.RestoreOfficialHandler();
        RefreshRouterStatus();
        ShowToast(message);
    }

    public async Task<bool> CreateIsolatedInstanceAsync(string customName, bool createShortcuts)
    {
        if (IsCreatingInstance) return false;
        IsCreatingInstance = true;
        OnControlCenterDataChanged?.Invoke();

        try
        {
            var currentInstances = _instances.ToList();
            var res = await Task.Run(() => _sandboxManager.CreateIsolatedInstance(customName, createShortcuts, currentInstances));
            if (res.Success)
            {
                await RefreshLocalStateAsync(forceRescanInstances: true, triggerQuotaFetch: false);
                ShowToast($"已创建 {res.FullAppName}{(createShortcuts ? " 并生成桌面与开始菜单快捷方式" : "")}");
                return true;
            }

            ShowToast(res.ErrorMessage ?? "创建失败");
            return false;
        }
        finally
        {
            IsCreatingInstance = false;
            OnControlCenterDataChanged?.Invoke();
        }
    }

    public async Task RemoveSandboxInstanceAsync(AntigravityInstanceState inst, bool purgeData)
    {
        if (inst.Id == "primary" || inst.IsRunning)
        {
            ShowToast("仅可移除未运行中的隔离沙盒客户端");
            return;
        }

        var ok = await Task.Run(() => _sandboxManager.RemoveSandboxInstance(inst, purgeData));
        if (ok)
        {
            await RefreshLocalStateAsync(forceRescanInstances: true, triggerQuotaFetch: false);
            ShowToast(purgeData ? $"已彻底删除 {inst.AppDisplayName} 及沙盒数据" : $"已移除 {inst.AppDisplayName}（备份数据已保留）");
        }
        else
        {
            ShowToast("移除隔离客户端失败，请确认无占用后重试");
        }
    }

    public async Task RefreshRecentConversationsAsync()
    {
        var instList = _instances.ToList();
        var preferredId = FocusedRunningInstance?.Id;
        var list = await Task.Run(() => _handoverExtractor.DiscoverRecentConversations(instList, limit: 8));
        RecentConversations = list;

        if (string.IsNullOrEmpty(SelectedHandoverConversationId) || !list.Any(c => c.Id == SelectedHandoverConversationId))
        {
            var match = preferredId != null ? list.FirstOrDefault(c => c.InstanceId == preferredId) : null;
            SelectedHandoverConversationId = (match ?? list.FirstOrDefault())?.Id ?? string.Empty;
        }
        OnControlCenterDataChanged?.Invoke();
    }

    public async Task GenerateZeroQuotaHandoverAsync()
    {
        var target = RecentConversations.FirstOrDefault(c => c.Id == SelectedHandoverConversationId)
            ?? (FocusedRunningInstance?.Id is string pref ? RecentConversations.FirstOrDefault(c => c.InstanceId == pref) : null)
            ?? RecentConversations.FirstOrDefault();

        if (target == null)
        {
            await RefreshRecentConversationsAsync();
            ShowToast("未找到可提取的本地对话记录");
            return;
        }

        var res = await Task.Run(() => _handoverExtractor.GenerateZeroQuotaHandover(target));
        if (res == null)
        {
            ShowToast("读取本地对话失败，请重试");
            return;
        }

        LastHandoverFilePath = res.HandoverFilePath;
        try { System.Windows.Clipboard.SetText(res.PastePrompt); } catch { }
        OnControlCenterDataChanged?.Invoke();
        ShowToast("零额度交接包已复制！直接切新窗口 Ctrl+V 粘贴即可");
    }

    public void OpenLastHandoverInExplorer()
    {
        if (string.IsNullOrEmpty(LastHandoverFilePath) || !File.Exists(LastHandoverFilePath)) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{LastHandoverFilePath}\"")
            {
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore explorer launch errors
        }
    }

    public void CopyLegacyHandoverPrompt()
    {
        const string prompt =
            "我马上要切换到另一个 Antigravity 账号接手这个项目。请帮我：\n" +
            "1. 将当前所有代码修改整理保存，并执行一次清晰的 git commit；\n" +
            "2. 在项目根目录生成或更新 HANDOVER.md，记录已完成事项、关键架构决策与下一步待办清单；\n" +
            "3. 直接给我写一段简短的交接提示词，方便我复制到下一个 Agent 窗口无缝续跑。";
        try { System.Windows.Clipboard.SetText(prompt); } catch { }
        ShowToast("已复制旧窗总结口令（适用于旧号仍有余量时）");
    }

    public void ExportMonthlyReportCard()
    {
        var savedPath = ReportCardExporter.ExportReportCard(this, customOutputPath: null, copyToClipboard: true);
        if (!string.IsNullOrEmpty(savedPath))
        {
            ShowToast("本月 AI 算力战报已存至桌面并复制，可直接粘贴分享！");
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{savedPath}\"")
                {
                    UseShellExecute = true
                });
            }
            catch
            {
                // Ignore
            }
        }
        else
        {
            ShowToast("生成算力战报失败，请稍后重试");
        }
    }

    public int CountSkills(string homePath) => _sandboxManager.CountSkills(homePath);
    public int CountMcpServers(string homePath) => _sandboxManager.CountMcpServers(homePath);

    public void SyncSkillsFromPrimaryToSandboxes()
    {
        var (_, _, message) = _sandboxManager.SyncSkillsFromPrimaryToSandboxes(_instances);
        OnControlCenterDataChanged?.Invoke();
        ShowToast(message);
    }

    public void SyncMcpConfigFromPrimaryToSandboxes()
    {
        var (_, _, message) = _sandboxManager.SyncMcpConfigFromPrimaryToSandboxes(_instances);
        OnControlCenterDataChanged?.Invoke();
        ShowToast(message);
    }

    public void SendTestLowQuotaAlert()
    {
        LowQuotaNotifier.Shared.SendTestAlert();
        ShowToast("已弹出右上角测试预警横幅");
    }

    public void SeedDemoDataForPreviews()
    {
        var demoDays = new List<DailyTokenPoint>
        {
            new("d1", "六", 6_420_000, 480_000, false),
            new("d2", "日", 11_800_000, 890_000, false),
            new("d3", "一", 34_600_000, 2_410_000, false),
            new("d4", "二", 29_100_000, 2_080_000, false),
            new("d5", "三", 31_400_000, 2_250_000, false),
            new("d6", "四", 18_700_000, 1_320_000, false),
            new("d7", "今", 14_800_000, 1_060_000, true)
        };

        var m1 = new TokenMetrics
        {
            TodayInput = 13_740_000,
            TodayOutput = 1_060_000,
            TodayCacheRead = 116_500_000,
            TodayTurns = 412,
            MonthInput = 172_400_000,
            MonthOutput = 13_200_000,
            MonthCacheRead = 1_490_000_000,
            MonthTurns = 8_640,
            AllTimeInput = 201_200_000,
            AllTimeOutput = 15_600_000,
            AllTimeTurns = 10_280,
            Daily7d = demoDays,
            TodayModelShare = new ModelFamilyShare { GeminiTokens = 11_544_000, ClaudeTokens = 3_256_000 },
            MonthModelShare = new ModelFamilyShare { GeminiTokens = 133_632_000, ClaudeTokens = 51_968_000 }
        };

        var q1 = new OfficialQuotaSnapshot
        {
            Status = OfficialQuotaStatusKind.Loaded,
            AccountEmail = "dev***@example.com",
            PlanDisplayName = "Google AI Ultra",
            Gemini5h = new QuotaBucket(93.4, "3h 48m后重置"),
            GeminiWeekly = new QuotaBucket(91.2, "5d 18h后重置"),
            ClaudeGpt5h = new QuotaBucket(100.0, "随时可用"),
            ClaudeGptWeekly = new QuotaBucket(78.5, "3d 14h后重置"),
            FetchedAt = DateTimeOffset.UtcNow
        };

        var primaryInst = new AntigravityInstanceState
        {
            Id = "primary",
            AppDisplayName = "Antigravity",
            HomePath = @"C:\Demo\primary",
            AppDataPath = @"C:\Demo\primary\AppData",
            LauncherPath = string.Empty,
            FallbackAccentHex = "#F59E0B",
            IsRunning = true,
            Pid = 1001,
            MemoryMB = 2480,
            IsFrontmostAntigravity = true,
            Metrics = m1,
            OfficialQuota = q1
        };

        var pro2Inst = new AntigravityInstanceState
        {
            Id = "pro2",
            AppDisplayName = "Antigravity Pro 2",
            HomePath = @"C:\Demo\pro2",
            AppDataPath = @"C:\Demo\pro2\AppData",
            LauncherPath = string.Empty,
            FallbackAccentHex = "#38BDF8",
            Metrics = new TokenMetrics { MonthInput = 8_200_000, MonthOutput = 640_000 }
        };

        Instances = [primaryInst, pro2Inst];
        RouterStatus = SmartRouterStatus.Active;
        var demoConv = new RecentConversationSummary(
            "primary:demo0001", "primary", "Antigravity", @"C:\Demo\primary",
            "demo0001", @"C:\Demo", @"C:\Demo\transcript.jsonl", DateTimeOffset.UtcNow,
            "重构 OAuth 回调路由并补全单测…");
        RecentConversations = [demoConv];
        SelectedHandoverConversationId = demoConv.Id;
        NotifyDerivedChanged();
    }

    public void ShowToast(string msg)
    {
        _toastCts?.Cancel();
        _toastCts?.Dispose();
        _toastCts = new CancellationTokenSource();
        var token = _toastCts.Token;
        ToastMessage = msg;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(2600, token);
                await _dispatcher.InvokeAsync(() =>
                {
                    if (!token.IsCancellationRequested && ToastMessage == msg)
                        ToastMessage = null;
                });
            }
            catch (OperationCanceledException)
            {
                // Replaced by newer toast
            }
        });
    }

    private static DateTimeOffset LatestCliStateMtime(string homePath, string appDataPath)
    {
        var candidates = new[]
        {
            Path.Combine(homePath, ".gemini", "antigravity", "antigravity_state.pbtxt"),
            Path.Combine(homePath, ".gemini", "antigravity-cli", "settings.json"),
            Path.Combine(homePath, ".gemini", "antigravity-cli", "jetski_state.pbtxt"),
            Path.Combine(homePath, ".gemini", "antigravity-cli", "history.jsonl"),
            Path.Combine(homePath, ".gemini", "config", "config.json"),
            Path.Combine(appDataPath, "app_storage.json")
        };

        var newest = DateTimeOffset.MinValue;
        foreach (var p in candidates)
        {
            try
            {
                if (!File.Exists(p)) continue;
                var mtime = new DateTimeOffset(File.GetLastWriteTimeUtc(p), TimeSpan.Zero);
                if (mtime > newest) newest = mtime;
            }
            catch
            {
                // Ignore
            }
        }
        return newest;
    }

    private void NotifyDerivedChanged()
    {
        OnChanged(nameof(RunningInstances));
        OnChanged(nameof(OfflineInstances));
        OnChanged(nameof(FocusedRunningInstance));
        OnChanged(nameof(TotalTodayTokens));
        OnChanged(nameof(TotalTodayOutput));
        OnChanged(nameof(TotalMonthTokens));
        OnChanged(nameof(TotalMonthOutput));
        OnChanged(nameof(TotalTodayCacheHitPercent));
        OnChanged(nameof(TotalMonthCacheHitPercent));
        OnChanged(nameof(AggregatedDaily7d));
        OnChanged(nameof(RecommendedInstanceId));
    }

    private void OnChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public static class HubDiagnostics
{
    public static void RunCliReport()
    {
        var tracker = new ProcessTracker();
        var monitor = new TokenMonitor();
        var fetcher = new OfficialQuotaFetcher();

        var instances = tracker.DiscoverInstalledInstances();
        var procs = tracker.ScanRunningProcesses();

        Console.WriteLine("=== Antigravity Hub Windows v1.5 Official Quota & Token Diagnostics ===");
        foreach (var inst in instances)
        {
            var proc = inst.Id == "primary"
                ? procs.FirstOrDefault(p => p.SandboxHome == null)
                : procs.FirstOrDefault(p => string.Equals(p.SandboxHome, inst.HomePath, StringComparison.OrdinalIgnoreCase));

            var m = monitor.CollectMetrics(inst.HomePath);
            var isRunning = proc != null;
            var hitStr = m.TodayCacheHitPercent is double hit ? $"{hit:F1}%" : "N/A";
            Console.WriteLine(
                $"[{inst.AppDisplayName}] running={isRunning} PID={proc?.Pid ?? 0} RAM={proc?.MemoryMB ?? 0}MB | " +
                $"Today={Formatters.CompactTokens(m.TodayTotalIO)} (out {Formatters.CompactTokens(m.TodayOutput)}, cache {hitStr}) | " +
                $"Month={Formatters.CompactTokens(m.MonthTotalIO)}");

            if (isRunning)
            {
                var q = fetcher.FetchOfficialQuota(inst.HomePath, inst.AppDataPath, needMetadata: true);
                Console.WriteLine($"   Official Status: {q.Status}" +
                    (string.IsNullOrEmpty(q.StatusMessage) ? "" : $" ({q.StatusMessage})"));
                var maskedEmail = !string.IsNullOrEmpty(q.AccountEmail) ? Formatters.MaskEmail(q.AccountEmail) : "N/A";
                Console.WriteLine($"   Account: {maskedEmail} | Plan: {q.PlanDisplayName ?? "N/A"} ({q.ShortTierBadge ?? "-"})");

                if (q.Gemini5h != null)
                {
                    var p = Formatters.QuotaPacing(q.Gemini5h, 5 * 3600);
                    Console.WriteLine($"   Gemini 5h:      {q.Gemini5h.RemainingPercent:F1}% ({q.Gemini5h.ResetText}) -> {p.Summary}");
                }
                if (q.GeminiWeekly != null)
                {
                    var p = Formatters.QuotaPacing(q.GeminiWeekly, 7 * 86400);
                    Console.WriteLine($"   Gemini Weekly:  {q.GeminiWeekly.RemainingPercent:F1}% ({q.GeminiWeekly.ResetText}) -> {p.Summary}");
                }
                if (q.ClaudeGpt5h != null)
                {
                    var p = Formatters.QuotaPacing(q.ClaudeGpt5h, 5 * 3600);
                    Console.WriteLine($"   Claude/GPT 5h:  {q.ClaudeGpt5h.RemainingPercent:F1}% ({q.ClaudeGpt5h.ResetText}) -> {p.Summary}");
                }
                if (q.ClaudeGptWeekly != null)
                {
                    var p = Formatters.QuotaPacing(q.ClaudeGptWeekly, 7 * 86400);
                    Console.WriteLine($"   Claude/GPT Wk:  {q.ClaudeGptWeekly.RemainingPercent:F1}% ({q.ClaudeGptWeekly.ResetText}) -> {p.Summary}");
                }
            }
        }

        var extractor = new HandoverExtractor();
        var convs = extractor.DiscoverRecentConversations(instances, limit: 5);
        Console.WriteLine($"=== Zero-Quota Handover Discovery ({convs.Count} conversations) ===");
        foreach (var c in convs.Take(3))
        {
            var shortId = c.ConversationId[..Math.Min(8, c.ConversationId.Length)];
            Console.WriteLine($"   {c.DisplayLabel} (conv={shortId})");
        }
        if (convs.FirstOrDefault() is { } first && extractor.GenerateZeroQuotaHandover(first) is { } res)
        {
            Console.WriteLine($"   ✓ Zero-Quota Handover OK: userTurns={res.UserTurnsExtracted}, editedFiles={res.EditedFilesCount}, promptLen={res.PastePrompt.Length}, file={Path.GetFileName(res.HandoverFilePath)}");
            try { File.Delete(res.HandoverFilePath); } catch { }
        }
    }
}
