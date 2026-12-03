import Cocoa
import SwiftUI
import Combine

@MainActor
final class HubViewModel: ObservableObject {
    @Published var instances: [AntigravityInstanceState] = []
    @Published var activeWindowInfo: ActiveAntigravityWindowInfo? = nil
    @Published var routerStatus: SmartRouterStatus = .notInstalled
    @Published var isFetchingOfficialQuotas: Bool = false
    @Published var isCreatingInstance: Bool = false
    @Published var recentConversations: [RecentConversationSummary] = []
    @Published var selectedHandoverConversationId: String = ""
    @Published var lastHandoverFilePath: String? = nil
    @Published var toastMessage: String? = nil
    @Published var hudExpanded: Bool = false

    var routerInstalled: Bool { routerStatus == .active }

    let settings = SettingsStore.shared
    private let processTracker = ProcessTracker()
    private let tokenMonitor = TokenMonitor()
    private let quotaFetcher = OfficialQuotaFetcher()
    private let handoverExtractor = HandoverExtractor()

    private var processTimer: Timer?
    private var fastWindowTimer: Timer?
    private var officialQuotaTimer: Timer?
    private var isRefreshingLocal = false
    private var quotaCacheByHome: [String: OfficialQuotaSnapshot] = [:]
    private var quotaInFlightHomes: Set<String> = []
    private var metadataInFlightHomes: Set<String> = []
    private var onboardingRequestedAt: [String: Date] = [:]
    private var lastAutoProbeAt: [String: Date] = [:]
    private var lastAuthMetadataProbeAt: [String: Date] = [:]
    private var lastMetadataFetchedAt: [String: Date] = [:]
    private var lastAuthStateMtimeByHome: [String: Date] = [:]
    private var lastObservedActivityByHome: [String: (turns: Int, totalIO: Int)] = [:]
    private var firstUnrefreshedActivityAt: [String: Date] = [:]
    private var activityRefreshTasks: [String: DispatchWorkItem] = [:]
    private var transientRetryCountByHome: [String: Int] = [:]
    private var transientRetryTasks: [String: DispatchWorkItem] = [:]

    var onHUDLayoutNeedUpdate: (() -> Void)?
    var onMenuBarNeedUpdate: (() -> Void)?

    init() {
        var discovered = processTracker.discoverInstalledInstances()
        for i in discovered.indices {
            if let cached = settings.cachedBadge(forHome: discovered[i].homePath) {
                discovered[i].officialQuota.planDisplayName = cached.planDisplayName
                discovered[i].officialQuota.accountEmail = cached.accountEmail
            }
        }
        self.instances = discovered
    }

    func startMonitoring() {
        if settings.enableLowQuotaAlerts {
            LowQuotaNotifier.shared.requestPermissionIfNeeded()
        }
        refreshLocalState(forceRescanInstances: true, triggerQuotaFetch: true)
        refreshRecentConversations()

        // Process + local token scan every 2.5 seconds
        processTimer?.invalidate()
        processTimer = Timer.scheduledTimer(withTimeInterval: 2.5, repeats: true) { [weak self] _ in
            Task { @MainActor in
                self?.refreshLocalState(forceRescanInstances: false, triggerQuotaFetch: false)
            }
        }

        // Fast active window geometry sync every 0.35 seconds
        fastWindowTimer?.invalidate()
        fastWindowTimer = Timer.scheduledTimer(withTimeInterval: 0.35, repeats: true) { [weak self] _ in
            Task { @MainActor in
                self?.refreshActiveWindowOnly()
            }
        }

        // Official agy /usage quota baseline refresh every 60 seconds (idle safety net;
        // active chats trigger much faster ~5s post-turn activity-driven refreshes automatically)
        officialQuotaTimer?.invalidate()
        officialQuotaTimer = Timer.scheduledTimer(withTimeInterval: 60.0, repeats: true) { [weak self] _ in
            Task { @MainActor in
                self?.refreshOfficialQuotas(force: true, refreshMetadata: false)
            }
        }
        officialQuotaTimer?.tolerance = 5.0
    }

    func refreshLocalState(forceRescanInstances: Bool = true, triggerQuotaFetch: Bool = false) {
        guard !isRefreshingLocal else { return }
        isRefreshingLocal = true

        let tracker = self.processTracker
        let monitor = self.tokenMonitor
        var existingList = forceRescanInstances ? tracker.discoverInstalledInstances() : self.instances
        for i in existingList.indices {
            let home = existingList[i].homePath
            if existingList[i].officialQuota.planDisplayName == nil,
               let cached = settings.cachedBadge(forHome: home) {
                existingList[i].officialQuota.planDisplayName = cached.planDisplayName
                existingList[i].officialQuota.accountEmail = cached.accountEmail
            }
        }
        let cachedQuotas = self.quotaCacheByHome
        let onboardingRequested = self.onboardingRequestedAt
        let lastProbes = self.lastAutoProbeAt
        let lastAuthProbes = self.lastAuthMetadataProbeAt
        let prevAuthMtimes = self.lastAuthStateMtimeByHome
        let prevActivities = self.lastObservedActivityByHome
        let now = Date()

        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            let (updated, activeWin, rStatus, newlyStartedHomes, accountSwitchedHomes, activityChangedHomes, latestAuthMtimes, latestActivities) = autoreleasepool {
                () -> ([AntigravityInstanceState], ActiveAntigravityWindowInfo?, SmartRouterStatus, [String], [String], [String], [String: Date], [String: (turns: Int, totalIO: Int)]) in
                let runningProcs = tracker.scanRunningProcesses()
                let rStatus: SmartRouterStatus = {
                    let routerAppExists = FileManager.default.fileExists(atPath: "/Applications/Antigravity Router.app")
                    guard routerAppExists else { return .notInstalled }
                    guard let url = URL(string: "antigravity://"),
                          let handler = NSWorkspace.shared.urlForApplication(toOpen: url) else {
                        return .installedInactive
                    }
                    return handler.path.contains("Antigravity Router.app") ? .active : .installedInactive
                }()

                var updated = existingList
                var pidSet = Set<pid_t>()
                var newlyStarted: [String] = []
                var accountSwitched: [String] = []
                var activityChanged: [String] = []
                var latestAuthMtimes: [String: Date] = [:]
                var latestActivities: [String: (turns: Int, totalIO: Int)] = [:]

                for i in updated.indices {
                    let wasRunning = updated[i].isRunning
                    let home = updated[i].homePath
                    let matchedProc: DiscoveredProcessInfo?
                    if updated[i].id == "primary" {
                        matchedProc = runningProcs.first(where: { $0.sandboxHome == nil })
                    } else {
                        matchedProc = runningProcs.first(where: { $0.sandboxHome == home })
                    }

                    updated[i].metrics = monitor.collectMetrics(forHomePath: home)

                    if let proc = matchedProc {
                        updated[i].isRunning = true
                        updated[i].pid = proc.pid
                        updated[i].memoryMB = proc.memoryMB
                        pidSet.insert(proc.pid)

                        let authMtime = Self.latestAuthStateMtime(forHome: home)
                        latestAuthMtimes[home] = authMtime

                        let curAct = (turns: updated[i].metrics.allTimeTurns, totalIO: updated[i].metrics.allTimeTotalIO)
                        latestActivities[home] = curAct
                        if let prevAct = prevActivities[home],
                           (curAct.totalIO > prevAct.totalIO || curAct.turns > prevAct.turns) {
                            activityChanged.append(home)
                        }

                        if !wasRunning || cachedQuotas[home] == nil {
                            newlyStarted.append(home)
                        } else if let prevAuth = prevAuthMtimes[home],
                                  authMtime > prevAuth,
                                  now.timeIntervalSince(lastAuthProbes[home] ?? .distantPast) >= 30.0 {
                            // Debounced auth/keychain watcher for in-window Google account switches
                            accountSwitched.append(home)
                        } else if let prevQ = cachedQuotas[home], prevQ.status == .needsCLIOnboarding {
                            let lastProbe = lastProbes[home] ?? prevQ.fetchedAt ?? .distantPast
                            let recentlyActivated: Bool = {
                                guard let reqAt = onboardingRequested[home] else { return false }
                                return now.timeIntervalSince(reqAt) < 300 && now.timeIntervalSince(lastProbe) >= 5.0
                            }()
                            let stateFileTouched: Bool = {
                                guard now.timeIntervalSince(lastProbe) >= 3.5 else { return false }
                                let latest = Self.latestCLIStateMtime(forHome: home)
                                return latest > (prevQ.fetchedAt ?? .distantPast)
                            }()
                            if recentlyActivated || stateFileTouched {
                                newlyStarted.append(home)
                            }
                        }
                    } else {
                        updated[i].isRunning = false
                        updated[i].pid = nil
                        updated[i].memoryMB = 0
                    }

                    if let q = cachedQuotas[home] {
                        updated[i].officialQuota = q
                    }
                }

                let activeWin = tracker.detectActiveAntigravityWindow(knownPIDs: pidSet)
                for i in updated.indices {
                    updated[i].isFrontmostAntigravity = (activeWin != nil && updated[i].pid == activeWin?.pid)
                }
                return (updated, activeWin, rStatus, newlyStarted, accountSwitched, activityChanged, latestAuthMtimes, latestActivities)
            }

            DispatchQueue.main.async {
                guard let self = self else { return }
                self.instances = updated
                self.activeWindowInfo = activeWin
                self.routerStatus = rStatus
                self.isRefreshingLocal = false
                for (h, mt) in latestAuthMtimes {
                    self.lastAuthStateMtimeByHome[h] = mt
                }
                for (h, act) in latestActivities {
                    self.lastObservedActivityByHome[h] = act
                }
                self.onHUDLayoutNeedUpdate?()
                self.onMenuBarNeedUpdate?()

                if triggerQuotaFetch {
                    self.refreshOfficialQuotas(force: true, refreshMetadata: true)
                } else {
                    let probeNow = Date()
                    let switchedSet = Set(accountSwitchedHomes)
                    let newlySet = Set(newlyStartedHomes)
                    for h in accountSwitchedHomes {
                        self.lastAutoProbeAt[h] = probeNow
                        self.lastAuthMetadataProbeAt[h] = probeNow
                        self.transientRetryCountByHome[h] = 0
                        self.fetchOfficialQuotaForHome(h, force: true, forceMetadataRefresh: true)
                    }
                    for h in newlyStartedHomes where !switchedSet.contains(h) {
                        self.lastAutoProbeAt[h] = probeNow
                        self.transientRetryCountByHome[h] = 0
                        self.fetchOfficialQuotaForHome(h, force: true, forceMetadataRefresh: true)
                    }
                    for h in activityChangedHomes where !switchedSet.contains(h) && !newlySet.contains(h) {
                        self.scheduleActivityDrivenQuotaRefresh(forHome: h)
                    }
                }
            }
        }
    }

    /// Watches Keychain + Antigravity state mtime to detect in-window Google account switches within seconds.
    nonisolated private static func latestAuthStateMtime(forHome homePath: String) -> Date {
        let fm = FileManager.default
        let candidates = [
            "Library/Keychains/login.keychain-db",
            ".gemini/antigravity/antigravity_state.pbtxt"
        ]
        var newest = Date.distantPast
        for rel in candidates {
            let p = (homePath as NSString).appendingPathComponent(rel)
            if let attrs = try? fm.attributesOfItem(atPath: p),
               let mtime = attrs[.modificationDate] as? Date,
               mtime > newest {
                newest = mtime
            }
        }
        return newest
    }

    nonisolated private static func latestCLIStateMtime(forHome homePath: String) -> Date {
        let fm = FileManager.default
        let candidates = [
            ".gemini/antigravity/antigravity_state.pbtxt",
            "Library/Keychains/login.keychain-db",
            ".gemini/antigravity-cli/settings.json",
            ".gemini/antigravity-cli/jetski_state.pbtxt",
            ".gemini/antigravity-cli/history.jsonl",
            ".gemini/config/config.json"
        ]
        var newest = Date.distantPast
        for rel in candidates {
            let p = (homePath as NSString).appendingPathComponent(rel)
            if let attrs = try? fm.attributesOfItem(atPath: p),
               let mtime = attrs[.modificationDate] as? Date,
               mtime > newest {
                newest = mtime
            }
        }
        return newest
    }

    func refreshOfficialQuotas(force: Bool, refreshMetadata: Bool = true) {
        if force {
            transientRetryCountByHome.removeAll()
            for (_, item) in transientRetryTasks { item.cancel() }
            transientRetryTasks.removeAll()
        }
        let activeHomes = runningInstances.map { $0.homePath }
        guard !activeHomes.isEmpty else { return }
        for home in activeHomes {
            fetchOfficialQuotaForHome(home, force: force, forceMetadataRefresh: refreshMetadata)
        }
    }

    /// Triggered when opening Control Center or expanding Top Banner dropdown:
    /// immediately fetches fresh official quotas if current snapshot is older than `maxAge` seconds.
    func refreshOfficialQuotasIfStale(maxAge: TimeInterval = 20.0) {
        let now = Date()
        for inst in runningInstances {
            let home = inst.homePath
            guard !quotaInFlightHomes.contains(home) else { continue }
            let lastAt = quotaCacheByHome[home]?.fetchedAt ?? .distantPast
            if now.timeIntervalSince(lastAt) >= maxAge {
                fetchOfficialQuotaForHome(home, force: true, forceMetadataRefresh: false)
            }
        }
    }

    /// Activity-driven smart quota refresh:
    /// - Coalesces rapid multi-tool turns with a 4.5s post-turn debounce (respecting 22s min cooldown)
    /// - During continuous multi-minute Agent loops, guarantees a live refresh at least every ~28s.
    private func scheduleActivityDrivenQuotaRefresh(forHome homePath: String) {
        let now = Date()
        if firstUnrefreshedActivityAt[homePath] == nil {
            firstUnrefreshedActivityAt[homePath] = now
        }
        let sinceLastFetch = now.timeIntervalSince(quotaCacheByHome[homePath]?.fetchedAt ?? .distantPast)
        let sinceFirstActivity = now.timeIntervalSince(firstUnrefreshedActivityAt[homePath] ?? now)

        if sinceFirstActivity >= 28.0 && sinceLastFetch >= 20.0 {
            activityRefreshTasks.removeValue(forKey: homePath)?.cancel()
            fetchOfficialQuotaForHome(homePath, force: true, forceMetadataRefresh: false)
            return
        }

        activityRefreshTasks.removeValue(forKey: homePath)?.cancel()
        let delay = max(4.5, 22.0 - sinceLastFetch)
        let work = DispatchWorkItem { [weak self] in
            guard let self = self else { return }
            self.activityRefreshTasks.removeValue(forKey: homePath)
            if self.instances.contains(where: { $0.homePath == homePath && $0.isRunning }) {
                self.fetchOfficialQuotaForHome(homePath, force: true, forceMetadataRefresh: false)
            }
        }
        activityRefreshTasks[homePath] = work
        DispatchQueue.main.asyncAfter(deadline: .now() + delay, execute: work)
    }

    private func fetchOfficialQuotaForHome(_ homePath: String, force: Bool, forceMetadataRefresh: Bool = false) {
        if quotaInFlightHomes.contains(homePath) { return }
        if !force, let existing = quotaCacheByHome[homePath],
           existing.status == .loaded,
           let ts = existing.fetchedAt,
           Date().timeIntervalSince(ts) < 25 {
            return
        }

        activityRefreshTasks.removeValue(forKey: homePath)?.cancel()
        firstUnrefreshedActivityAt.removeValue(forKey: homePath)

        quotaInFlightHomes.insert(homePath)
        isFetchingOfficialQuotas = true
        let fetcher = self.quotaFetcher
        let diskCachedBefore = self.settings.cachedBadge(forHome: homePath)
        let prevCachedBefore = self.quotaCacheByHome[homePath]
        let lastMetaAt = self.lastMetadataFetchedAt[homePath]
        let metaExpired = (lastMetaAt == nil) || (Date().timeIntervalSince(lastMetaAt!) >= 600)
        let missingBadge = (prevCachedBefore?.planDisplayName ?? diskCachedBefore?.planDisplayName) == nil
            || (prevCachedBefore?.accountEmail ?? diskCachedBefore?.accountEmail) == nil
        let initialNeedMetadata = forceMetadataRefresh || metaExpired || missingBadge

        DispatchQueue.global(qos: .utility).async { [weak self] in
            // ALWAYS fetch JSON quotas first (needMetadata: false) so fresh 5h/weekly numbers update UI immediately (~5-7s)
            // without ever waiting on the secondary account-banner metadata check!
            let snap = fetcher.fetchOfficialQuota(forHomePath: homePath, needMetadata: false, timeoutSeconds: 22.0)
            DispatchQueue.main.async {
                guard let self = self else { return }
                self.quotaInFlightHomes.remove(homePath)
                self.isFetchingOfficialQuotas = !self.quotaInFlightHomes.isEmpty

                let prev = self.quotaCacheByHome[homePath]
                var mergedSnap = snap
                var shouldEnrichMetadataAsync = false

                switch mergedSnap.status {
                case .loaded:
                    self.transientRetryCountByHome[homePath] = 0
                    self.transientRetryTasks.removeValue(forKey: homePath)?.cancel()

                    let diskCached = self.settings.cachedBadge(forHome: homePath)
                    let prevEmail = prev?.accountEmail ?? diskCached?.accountEmail
                    let prevPlan = prev?.planDisplayName ?? diskCached?.planDisplayName

                    if mergedSnap.planDisplayName == nil { mergedSnap.planDisplayName = prevPlan }
                    if mergedSnap.accountEmail == nil { mergedSnap.accountEmail = prevEmail }

                    let quotaJumped: Bool = {
                        guard let prevLoaded = prev, prevLoaded.status == .loaded else { return false }
                        return Self.quotasSuggestAccountSwitch(prev: prevLoaded, next: mergedSnap)
                    }()
                    shouldEnrichMetadataAsync = initialNeedMetadata || quotaJumped

                    self.settings.saveCachedBadge(
                        forHome: homePath,
                        planDisplayName: mergedSnap.planDisplayName,
                        accountEmail: mergedSnap.accountEmail
                    )

                case .unavailable:
                    // Auto-retry transient cold-start CLI connection smoothly (4s -> 10s -> 20s)
                    let isStillRunning = self.instances.contains(where: { $0.homePath == homePath && $0.isRunning })
                    let attempt = self.transientRetryCountByHome[homePath] ?? 0
                    let retryDelays: [TimeInterval] = [4.0, 10.0, 20.0]

                    // Keep previously loaded numbers on transient background refresh hiccups so HUD never blanks out
                    if let existing = prev, existing.status == .loaded {
                        mergedSnap = existing
                    } else if isStillRunning && attempt < retryDelays.count {
                        var loadingSnap = OfficialQuotaSnapshot(status: .loading)
                        let diskCached = self.settings.cachedBadge(forHome: homePath)
                        loadingSnap.planDisplayName = prev?.planDisplayName ?? diskCached?.planDisplayName
                        loadingSnap.accountEmail = prev?.accountEmail ?? diskCached?.accountEmail
                        mergedSnap = loadingSnap
                    }

                    if isStillRunning && attempt < retryDelays.count {
                        self.transientRetryCountByHome[homePath] = attempt + 1
                        self.transientRetryTasks.removeValue(forKey: homePath)?.cancel()
                        let delay = retryDelays[attempt]
                        let work = DispatchWorkItem { [weak self] in
                            guard let self = self else { return }
                            self.transientRetryTasks.removeValue(forKey: homePath)
                            if self.instances.contains(where: { $0.homePath == homePath && $0.isRunning }) {
                                self.fetchOfficialQuotaForHome(homePath, force: true, forceMetadataRefresh: forceMetadataRefresh)
                            }
                        }
                        self.transientRetryTasks[homePath] = work
                        DispatchQueue.main.asyncAfter(deadline: .now() + delay, execute: work)
                    }

                case .needsCLIOnboarding, .cliNotFound, .loading:
                    self.transientRetryCountByHome[homePath] = 0
                    self.transientRetryTasks.removeValue(forKey: homePath)?.cancel()
                }

                self.quotaCacheByHome[homePath] = mergedSnap
                var syncedName: String? = nil
                for i in self.instances.indices where self.instances[i].homePath == homePath {
                    self.instances[i].officialQuota = mergedSnap
                    syncedName = self.instances[i].appDisplayName
                    LowQuotaNotifier.shared.evaluate(instance: self.instances[i], enabled: self.settings.enableLowQuotaAlerts)
                }
                if mergedSnap.status == .loaded, self.onboardingRequestedAt.removeValue(forKey: homePath) != nil {
                    self.showToast("已自动同步 \(syncedName ?? "该账号") 的官方额度")
                }
                self.onHUDLayoutNeedUpdate?()
                self.onMenuBarNeedUpdate?()

                // Non-blocking background metadata refresh (email & Pro/Ultra badge) AFTER fresh quotas are already displayed
                if shouldEnrichMetadataAsync {
                    self.fetchAccountMetadataForHome(homePath)
                }
            }
        }
    }

    private func fetchAccountMetadataForHome(_ homePath: String) {
        guard !metadataInFlightHomes.contains(homePath) else { return }
        metadataInFlightHomes.insert(homePath)
        let fetcher = self.quotaFetcher

        DispatchQueue.global(qos: .utility).async { [weak self] in
            let meta = fetcher.fetchAccountMetadata(forHomePath: homePath, timeoutSeconds: 12.5)
            DispatchQueue.main.async {
                guard let self = self else { return }
                self.metadataInFlightHomes.remove(homePath)
                guard meta.email != nil || meta.plan != nil else { return }

                self.lastMetadataFetchedAt[homePath] = Date()
                let diskCached = self.settings.cachedBadge(forHome: homePath)
                let prevEmail = self.quotaCacheByHome[homePath]?.accountEmail ?? diskCached?.accountEmail
                let switchedAccount = (meta.email != nil && prevEmail != nil && meta.email != prevEmail)

                var updatedSnap = self.quotaCacheByHome[homePath] ?? OfficialQuotaSnapshot()
                if let e = meta.email { updatedSnap.accountEmail = e }
                if let p = meta.plan {
                    updatedSnap.planDisplayName = p
                } else if switchedAccount {
                    updatedSnap.planDisplayName = nil
                }

                self.quotaCacheByHome[homePath] = updatedSnap
                self.settings.saveCachedBadge(
                    forHome: homePath,
                    planDisplayName: updatedSnap.planDisplayName,
                    accountEmail: updatedSnap.accountEmail
                )
                for i in self.instances.indices where self.instances[i].homePath == homePath {
                    self.instances[i].officialQuota.accountEmail = updatedSnap.accountEmail
                    self.instances[i].officialQuota.planDisplayName = updatedSnap.planDisplayName
                }
                self.onHUDLayoutNeedUpdate?()
                self.onMenuBarNeedUpdate?()

                if switchedAccount {
                    let tierLabel = updatedSnap.planDisplayName ?? updatedSnap.shortTierBadge ?? "新账号"
                    self.showToast("检测到账号切换：已更新为 \(tierLabel)")
                }
            }
        }
    }

    nonisolated private static func quotasSuggestAccountSwitch(prev: OfficialQuotaSnapshot, next: OfficialQuotaSnapshot) -> Bool {
        let pairs: [(QuotaBucket?, QuotaBucket?, Bool)] = [
            (prev.gemini5h, next.gemini5h, false),
            (prev.geminiWeekly, next.geminiWeekly, true),
            (prev.claudeGpt5h, next.claudeGpt5h, false),
            (prev.claudeGptWeekly, next.claudeGptWeekly, true)
        ]
        for (pMaybe, nMaybe, isWeekly) in pairs {
            guard let p = pMaybe, let n = nMaybe else { continue }
            if n.remainingPercent - p.remainingPercent > 15.0 {
                return true
            }
            if isWeekly, let pr = p.resetDate, let nr = n.resetDate, abs(nr.timeIntervalSince(pr)) > 3600 {
                return true
            }
        }
        return false
    }

    func refreshActiveWindowOnly() {
        let pidSet = Set(instances.compactMap { $0.pid })
        let activeWin = processTracker.detectActiveAntigravityWindow(knownPIDs: pidSet)

        let wasFront = activeWindowInfo?.isSystemFrontmost ?? false
        let nowFront = activeWin?.isSystemFrontmost ?? false
        let changedPID = activeWin?.pid != activeWindowInfo?.pid
        let changedFront = activeWin?.isSystemFrontmost != activeWindowInfo?.isSystemFrontmost
        let changedBounds = activeWin?.cgBounds != activeWindowInfo?.cgBounds

        if changedPID || changedFront || changedBounds {
            self.activeWindowInfo = activeWin
            for i in instances.indices {
                instances[i].isFrontmostAntigravity = (activeWin != nil && instances[i].pid == activeWin?.pid)
            }
            onHUDLayoutNeedUpdate?()
            if changedPID {
                onMenuBarNeedUpdate?()
            }
            if !wasFront && nowFront && !onboardingRequestedAt.isEmpty {
                let now = Date()
                for (home, reqAt) in onboardingRequestedAt where now.timeIntervalSince(reqAt) < 300 {
                    if quotaCacheByHome[home]?.status == .needsCLIOnboarding,
                       now.timeIntervalSince(lastAutoProbeAt[home] ?? .distantPast) >= 4.0 {
                        lastAutoProbeAt[home] = now
                        fetchOfficialQuotaForHome(home, force: true)
                    }
                }
            }
        }
    }

    // MARK: - Derived Collections & Real Analytics

    var runningInstances: [AntigravityInstanceState] {
        instances.filter { $0.isRunning }
    }

    var offlineInstances: [AntigravityInstanceState] {
        instances.filter { !$0.isRunning }
    }

    var focusedRunningInstance: AntigravityInstanceState? {
        if let front = runningInstances.first(where: { $0.isFrontmostAntigravity }) {
            return front
        }
        return runningInstances.first
    }

    /// Scope for summary tiles: active running instances (or all installed if none running)
    private var summaryScope: [AntigravityInstanceState] {
        runningInstances.isEmpty ? instances : runningInstances
    }

    var totalTodayTokens: Int {
        summaryScope.reduce(0) { $0 + $1.metrics.todayTotalIO }
    }

    var totalTodayOutput: Int {
        summaryScope.reduce(0) { $0 + $1.metrics.todayOutput }
    }

    var totalMonthTokens: Int {
        summaryScope.reduce(0) { $0 + $1.metrics.monthTotalIO }
    }

    var totalMonthOutput: Int {
        summaryScope.reduce(0) { $0 + $1.metrics.monthOutput }
    }

    var totalTodayCacheHitPercent: Double? {
        let inp = summaryScope.reduce(0) { $0 + $1.metrics.todayInput }
        let cache = summaryScope.reduce(0) { $0 + $1.metrics.todayCacheRead }
        let denom = inp + cache
        guard denom > 0 else { return nil }
        return Double(cache) / Double(denom) * 100.0
    }

    var totalMonthCacheHitPercent: Double? {
        let inp = summaryScope.reduce(0) { $0 + $1.metrics.monthInput }
        let cache = summaryScope.reduce(0) { $0 + $1.metrics.monthCacheRead }
        let denom = inp + cache
        guard denom > 0 else { return nil }
        return Double(cache) / Double(denom) * 100.0
    }

    var aggregatedDaily7d: [DailyTokenPoint] {
        let scope = summaryScope
        guard let template = scope.first?.metrics.daily7d, template.count == 7 else {
            return []
        }
        return (0..<7).map { idx in
            let sumTotal = scope.reduce(0) { $0 + ($1.metrics.daily7d.count == 7 ? $1.metrics.daily7d[idx].totalTokens : 0) }
            let sumOut = scope.reduce(0) { $0 + ($1.metrics.daily7d.count == 7 ? $1.metrics.daily7d[idx].outputTokens : 0) }
            return DailyTokenPoint(
                id: template[idx].id,
                label: template[idx].label,
                totalTokens: sumTotal,
                outputTokens: sumOut,
                isToday: template[idx].isToday
            )
        }
    }

    /// Only populated when user enables opt-in multi-account enhancements AND >= 2 windows are running
    var recommendedInstanceId: String? {
        guard settings.enableMultiAccountEnhancements, runningInstances.count > 1 else { return nil }
        let loaded = runningInstances.filter { $0.officialQuota.status == .loaded }
        guard loaded.count > 1 else { return nil }
        return loaded.max(by: { $0.officialQuota.headroomScore < $1.officialQuota.headroomScore })?.id
    }

    // MARK: - Actions

    func focusOrLaunch(_ inst: AntigravityInstanceState) {
        processTracker.focusOrLaunch(instance: inst)
        hudExpanded = false
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.6) { [weak self] in
            self?.refreshLocalState(forceRescanInstances: false, triggerQuotaFetch: false)
        }
    }

    func openCLIOnboarding(_ inst: AntigravityInstanceState) {
        let now = Date()
        onboardingRequestedAt[inst.homePath] = now
        lastAutoProbeAt[inst.homePath] = now
        // Focus/launch the Antigravity app directly so user signs into Google in the familiar GUI —
        // zero English Terminal wizard required!
        processTracker.focusOrLaunch(instance: inst)
        showToast("已切至 \(inst.appDisplayName)，登录后将全自动同步官方额度")
    }

    func activateSmartRouter() {
        let routerURL = URL(fileURLWithPath: "/Applications/Antigravity Router.app")
        guard FileManager.default.fileExists(atPath: routerURL.path) else {
            showToast("未找到 Antigravity Router.app，请先运行安装脚本")
            return
        }
        NSWorkspace.shared.setDefaultApplication(at: routerURL, toOpenURLsWithScheme: "antigravity") { [weak self] error in
            DispatchQueue.main.async {
                guard let self = self else { return }
                if let error = error {
                    self.showToast("激活路由失败：\(error.localizedDescription)")
                } else {
                    self.routerStatus = .active
                    self.showToast("已重新激活智能 OAuth 回调路由")
                }
            }
        }
    }

    func restoreOfficialRouterHandler() {
        let officialURL = URL(fileURLWithPath: "/Applications/Antigravity.app")
        guard FileManager.default.fileExists(atPath: officialURL.path) else { return }
        NSWorkspace.shared.setDefaultApplication(at: officialURL, toOpenURLsWithScheme: "antigravity") { [weak self] error in
            DispatchQueue.main.async {
                guard let self = self else { return }
                if error == nil {
                    self.routerStatus = .installedInactive
                    self.showToast("已暂时切回官方默认回调")
                }
            }
        }
    }

    func createIsolatedInstance(customName rawName: String, addToDock: Bool, completion: @escaping (Bool) -> Void) {
        let cleaned = rawName
            .trimmingCharacters(in: .whitespacesAndNewlines)
            .replacingOccurrences(of: "/", with: "")
            .replacingOccurrences(of: ":", with: "")
        guard !cleaned.isEmpty else {
            showToast("请输入新客户端名称，例如 Work 或 Pro 3")
            completion(false)
            return
        }
        guard !isCreatingInstance else {
            completion(false)
            return
        }

        let fullAppName = cleaned.lowercased().hasPrefix("antigravity") ? cleaned : "Antigravity \(cleaned)"
        let appTargetPath = "/Applications/\(fullAppName).app"
        if FileManager.default.fileExists(atPath: appTargetPath) {
            showToast("\(fullAppName) 已存在，请换一个名称")
            completion(false)
            return
        }

        // Derive clean lowercase ASCII slug for ~/.antigravity-<slug>-home
        let suffixRaw = cleaned.lowercased().hasPrefix("antigravity")
            ? String(cleaned.dropFirst("antigravity".count)).trimmingCharacters(in: .whitespaces)
            : cleaned
        let asciiParts = suffixRaw.lowercased().unicodeScalars.map { sc -> String in
            if (sc >= "a" && sc <= "z") || (sc >= "0" && sc <= "9") { return String(sc) }
            if sc == " " || sc == "-" || sc == "_" { return "-" }
            return ""
        }.joined()
        var baseSlug = asciiParts
            .replacingOccurrences(of: #"-+"#, with: "-", options: .regularExpression)
            .trimmingCharacters(in: CharacterSet(charactersIn: "-"))
        if baseSlug.isEmpty {
            baseSlug = "account"
        }

        let existingIds = Set(instances.map { $0.id })
        var slug = baseSlug
        var counter = 2
        while existingIds.contains(slug) || FileManager.default.fileExists(atPath: "\(NSHomeDirectory())/.antigravity-\(slug)-home") {
            slug = "\(baseSlug)\(counter)"
            counter += 1
        }

        guard let scriptURL = Bundle.main.url(forResource: "install-instance", withExtension: "sh") else {
            showToast("未找到内置多开安装脚本，请重新安装 Antigravity Hub")
            completion(false)
            return
        }

        isCreatingInstance = true
        let scriptPath = scriptURL.path

        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            let task = Process()
            task.executableURL = URL(fileURLWithPath: "/usr/bin/env")
            var args = ["bash", scriptPath, "--id", slug, "--name", fullAppName]
            if !addToDock {
                args.append("--no-dock")
            }
            task.arguments = args
            let errPipe = Pipe()
            task.standardOutput = FileHandle.nullDevice
            task.standardError = errPipe

            var ok = false
            var errMsg = ""
            do {
                try task.run()
                let errData = errPipe.fileHandleForReading.readDataToEndOfFile()
                task.waitUntilExit()
                ok = (task.terminationStatus == 0)
                if !ok {
                    errMsg = String(data: errData, encoding: .utf8)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? "创建失败"
                }
            } catch {
                errMsg = error.localizedDescription
            }

            DispatchQueue.main.async {
                guard let self = self else { return }
                self.isCreatingInstance = false
                if ok {
                    self.refreshLocalState(forceRescanInstances: true, triggerQuotaFetch: false)
                    self.showToast("已创建 \(fullAppName)\(addToDock ? " 并添加到程序坞" : "")")
                    completion(true)
                } else {
                    self.showToast("创建失败：\(errMsg.prefix(48))")
                    completion(false)
                }
            }
        }
    }

    func refreshRecentConversations() {
        let instList = self.instances
        let preferredInstId = self.focusedRunningInstance?.id
        let extractor = self.handoverExtractor
        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            let list = extractor.discoverRecentConversations(for: instList, limit: 8)
            DispatchQueue.main.async {
                guard let self = self else { return }
                self.recentConversations = list
                if self.selectedHandoverConversationId.isEmpty || !list.contains(where: { $0.id == self.selectedHandoverConversationId }) {
                    if let pref = preferredInstId, let match = list.first(where: { $0.instanceId == pref }) {
                        self.selectedHandoverConversationId = match.id
                    } else if let first = list.first {
                        self.selectedHandoverConversationId = first.id
                    }
                }
            }
        }
    }

    func generateZeroQuotaHandover() {
        let target: RecentConversationSummary? = {
            if let exact = recentConversations.first(where: { $0.id == selectedHandoverConversationId }) {
                return exact
            }
            if let pref = focusedRunningInstance?.id,
               let match = recentConversations.first(where: { $0.instanceId == pref }) {
                return match
            }
            return recentConversations.first
        }()

        guard let conv = target else {
            refreshRecentConversations()
            showToast("未找到可提取的本地对话记录")
            return
        }

        let extractor = self.handoverExtractor
        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            let res = extractor.generateZeroQuotaHandover(for: conv)
            DispatchQueue.main.async {
                guard let self = self else { return }
                guard let res = res else {
                    self.showToast("读取本地对话失败，请重试")
                    return
                }
                self.lastHandoverFilePath = res.handoverFilePath
                NSPasteboard.general.clearContents()
                NSPasteboard.general.setString(res.pastePrompt, forType: .string)
                self.showToast("零额度交接包已复制！直接切新窗口 Cmd+V 粘贴即可")
            }
        }
    }

    func openLastHandoverInFinder() {
        guard let path = lastHandoverFilePath else { return }
        NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: path)])
    }

    func copyHandoverPrompt() {
        let prompt = """
        我马上要切换到另一个 Antigravity 账号接手这个项目。请帮我：
        1. 将当前所有代码修改整理保存，并执行一次清晰的 git commit；
        2. 在项目根目录生成或更新 HANDOVER.md，记录已完成事项、关键架构决策与下一步待办清单；
        3. 直接给我写一段简短的交接提示词，方便我复制到下一个 Agent 窗口无缝续跑。
        """
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(prompt, forType: .string)
        showToast("已复制旧窗总结指令（适用于旧号仍有余量时）")
    }

    func countSkills(inHome homePath: String) -> Int {
        let skillsDir = (homePath as NSString).appendingPathComponent(".gemini/config/skills")
        guard let items = try? FileManager.default.contentsOfDirectory(atPath: skillsDir) else { return 0 }
        return items.filter { !$0.hasPrefix(".") }.count
    }

    func countMCPServers(inHome homePath: String) -> Int {
        let mcpFile = (homePath as NSString).appendingPathComponent(".gemini/config/mcp_config.json")
        guard let data = try? Data(contentsOf: URL(fileURLWithPath: mcpFile)),
              let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let servers = obj["mcpServers"] as? [String: Any] else {
            return 0
        }
        return servers.count
    }

    func exportMonthlyReportCard() {
        if let savedPath = ReportCardExporter.exportReportCard(from: self, customOutputPath: nil, copyToClipboard: true) {
            showToast("本月 AI 算力战报已存至桌面并复制，可直接粘贴分享！")
            NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: savedPath)])
        } else {
            showToast("生成算力战报失败，请稍后重试")
        }
    }

    func syncMCPConfigFromPrimaryToSandboxes() {
        let fm = FileManager.default
        let primaryMCP = (NSHomeDirectory() as NSString).appendingPathComponent(".gemini/config/mcp_config.json")
        guard let data = try? Data(contentsOf: URL(fileURLWithPath: primaryMCP)), !data.isEmpty else {
            showToast("主实例未找到有效的 mcp_config.json")
            return
        }

        var syncedTargets = 0
        for inst in instances where inst.id != "primary" {
            let configDir = (inst.homePath as NSString).appendingPathComponent(".gemini/config")
            let targetMCP = (configDir as NSString).appendingPathComponent("mcp_config.json")
            try? fm.createDirectory(atPath: configDir, withIntermediateDirectories: true)

            if let existing = try? Data(contentsOf: URL(fileURLWithPath: targetMCP)), !existing.isEmpty {
                let backupPath = targetMCP + ".bak"
                try? fm.removeItem(atPath: backupPath)
                try? fm.copyItem(atPath: targetMCP, toPath: backupPath)
            }
            try? fm.removeItem(atPath: targetMCP)
            do {
                try data.write(to: URL(fileURLWithPath: targetMCP), options: .atomic)
                syncedTargets += 1
            } catch {
                continue
            }
        }
        showToast("已安全同步 MCP 配置至 \(syncedTargets) 个隔离沙盒（原配置已自动备份）")
    }

    func confirmAndRemoveSandboxInstance(_ inst: AntigravityInstanceState) {
        guard inst.id != "primary", !inst.isRunning else {
            showToast("仅可移除未运行中的隔离沙盒客户端")
            return
        }
        let alert = NSAlert()
        alert.messageText = "移除隔离客户端：\(inst.appDisplayName)"
        alert.informativeText = "请选择移除方式：\n• 仅移除启动器：删除桌面/应用程序图标与程序坞固定，保留 ~/.antigravity-\(inst.id)-home 备份数据（Hub 将立即不再显示）。\n• 彻底删除：同时删除启动器与沙盒目录内的全部历史数据。"
        alert.alertStyle = .warning
        alert.addButton(withTitle: "仅移除启动器（保留数据）")
        alert.addButton(withTitle: "彻底删除（含沙盒数据）")
        alert.addButton(withTitle: "取消")
        let choice = alert.runModal()
        guard choice == .alertFirstButtonReturn || choice == .alertSecondButtonReturn else { return }
        let shouldPurge = (choice == .alertSecondButtonReturn)

        guard let scriptURL = Bundle.main.url(forResource: "uninstall-instance", withExtension: "sh") else {
            showToast("未找到卸载脚本")
            return
        }
        let scriptPath = scriptURL.path
        let slug = inst.id
        let appName = inst.appDisplayName
        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/bin/env")
            var args = ["bash", scriptPath, "--id", slug, "--name", appName]
            if shouldPurge { args.append("--purge") }
            p.arguments = args
            p.standardOutput = FileHandle.nullDevice
            p.standardError = FileHandle.nullDevice
            try? p.run()
            p.waitUntilExit()
            DispatchQueue.main.async {
                self?.refreshLocalState(forceRescanInstances: true, triggerQuotaFetch: false)
                self?.showToast(shouldPurge ? "已彻底删除 \(appName) 及沙盒数据" : "已移除 \(appName)（备份数据已保留）")
            }
        }
    }

    func syncSkillsFromPrimaryToSandboxes() {
        let fm = FileManager.default
        let primarySkills = (NSHomeDirectory() as NSString).appendingPathComponent(".gemini/config/skills")
        guard fm.fileExists(atPath: primarySkills) else {
            showToast("主实例未找到 skills 目录")
            return
        }

        var syncedTargets = 0
        for inst in instances where inst.id != "primary" {
            let configDir = (inst.homePath as NSString).appendingPathComponent(".gemini/config")
            let targetSkills = (configDir as NSString).appendingPathComponent("skills")
            try? fm.createDirectory(atPath: targetSkills, withIntermediateDirectories: true)

            if let items = try? fm.contentsOfDirectory(atPath: primarySkills) {
                for item in items where !item.hasPrefix(".") {
                    let src = (primarySkills as NSString).appendingPathComponent(item)
                    let dst = (targetSkills as NSString).appendingPathComponent(item)
                    if !fm.fileExists(atPath: dst) {
                        try? fm.createSymbolicLink(atPath: dst, withDestinationPath: src)
                    }
                }
                syncedTargets += 1
            }
        }
        showToast("已安全同步 Skills 至 \(syncedTargets) 个隔离沙盒")
    }

    func showToast(_ msg: String) {
        toastMessage = msg
        DispatchQueue.main.asyncAfter(deadline: .now() + 2.6) { [weak self] in
            if self?.toastMessage == msg {
                self?.toastMessage = nil
            }
        }
    }
}
