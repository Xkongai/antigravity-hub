import Cocoa
import SwiftUI

final class FloatingHUDPanel: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

/// Standalone freely-draggable Control Center window (replaces glued menu-bar NSPopover!).
/// Can be pulled down anywhere on screen, optionally pinned on top, and never clipped behind the Notch.
final class ControlCenterPanel: NSPanel {
    var onEscapeClose: (() -> Void)?
    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { true }

    override func cancelOperation(_ sender: Any?) {
        onEscapeClose?()
    }
}

@MainActor
final class HubAppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    private var statusItem: NSStatusItem!
    private var controlCenterPanel: ControlCenterPanel!
    private var hudPanel: FloatingHUDPanel!
    private var hudHostingView: NSHostingView<FloatingHUDView>!

    let vm = HubViewModel()
    private var isAdjustingHUDFrame = false
    private var isAdjustingCCFrame = false
    private var appAppearanceObserver: NSKeyValueObservation?
    private var activityToken: NSObjectProtocol?
    private var wakeObserver: NSObjectProtocol?

    private let ccWidth: CGFloat = 456
    private let ccHeight: CGFloat = 788

    func applicationDidFinishLaunching(_ notification: Notification) {
        // Prevent macOS App Nap from deferring our 60s / activity-driven quota timers while still allowing normal Mac sleep
        activityToken = ProcessInfo.processInfo.beginActivity(
            options: [.userInitiatedAllowingIdleSystemSleep],
            reason: "Keep Antigravity Hub live quota monitoring timers responsive"
        )
        wakeObserver = NSWorkspace.shared.notificationCenter.addObserver(
            forName: NSWorkspace.didWakeNotification,
            object: nil,
            queue: .main
        ) { [weak self] _ in
            Task { @MainActor in
                DispatchQueue.main.asyncAfter(deadline: .now() + 3.0) { [weak self] in
                    self?.vm.refreshOfficialQuotas(force: true, refreshMetadata: true)
                }
            }
        }

        NSApp.appearance = nil
        setupMenuBar()
        setupControlCenterWindow()
        setupFloatingHUD()

        vm.settings.onSystemAppearanceChanged = { [weak self] in
            self?.applyAppearanceMode()
        }
        appAppearanceObserver = NSApp.observe(\.effectiveAppearance, options: [.new]) { [weak self] _, _ in
            Task { @MainActor in
                self?.vm.settings.refreshSystemAppearance()
                self?.applyAppearanceMode()
            }
        }
        applyAppearanceMode()

        vm.onHUDLayoutNeedUpdate = { [weak self] in
            self?.updateHUDVisibilityAndPosition()
        }
        vm.onMenuBarNeedUpdate = { [weak self] in
            self?.updateMenuBarLabel()
        }
        vm.startMonitoring()
    }

    // MARK: - Menu Bar

    private func setupMenuBar() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        if let btn = statusItem.button {
            btn.image = NSImage(systemSymbolName: "square.stack.3d.up.fill", accessibilityDescription: "Antigravity Hub")
            btn.imagePosition = .imageLeading
            btn.action = #selector(toggleControlCenter(_:))
            btn.target = self
        }
        updateMenuBarLabel()
    }

    private func updateMenuBarLabel() {
        guard let btn = statusItem.button else { return }
        if vm.settings.showMenuBarText, let active = vm.focusedRunningInstance {
            // Keep label concise so it never overflows behind the MacBook Notch!
            if let g5 = active.officialQuota.gemini5h {
                btn.title = " \(active.tierBadgeText) \(Formatters.quotaPercent(g5.remainingPercent))"
            } else {
                btn.title = " \(active.tierBadgeText)"
            }
        } else {
            btn.title = ""
        }
    }

    // MARK: - Draggable Standalone Control Center Window

    private func setupControlCenterWindow() {
        let rootView = ControlCenterView(
            vm: vm,
            settings: vm.settings,
            onClose: { [weak self] in
                self?.controlCenterPanel.orderOut(nil)
            },
            onQuit: { NSApp.terminate(nil) },
            onHUDChanged: { [weak self] in
                self?.applyAppearanceMode()
                self?.updateHUDVisibilityAndPosition()
                self?.updateMenuBarLabel()
                self?.applyControlCenterPinLevel()
            },
            onResetPositions: { [weak self] in
                self?.resetAllWindowPositions()
            }
        )

        let hosting = NSHostingView(rootView: rootView)
        hosting.frame = NSRect(x: 0, y: 0, width: ccWidth, height: ccHeight)

        controlCenterPanel = ControlCenterPanel(
            contentRect: NSRect(x: 0, y: 0, width: ccWidth, height: ccHeight),
            styleMask: [.borderless, .fullSizeContentView],
            backing: .buffered,
            defer: false
        )
        controlCenterPanel.isFloatingPanel = true
        controlCenterPanel.hidesOnDeactivate = false
        controlCenterPanel.backgroundColor = .clear
        controlCenterPanel.isOpaque = false
        controlCenterPanel.hasShadow = true
        controlCenterPanel.isMovableByWindowBackground = true
        controlCenterPanel.collectionBehavior = [.moveToActiveSpace, .fullScreenAuxiliary]
        controlCenterPanel.contentView = hosting
        controlCenterPanel.delegate = self
        controlCenterPanel.onEscapeClose = { [weak self] in
            self?.controlCenterPanel.orderOut(nil)
        }
        applyAppearanceMode()
        applyControlCenterPinLevel()
    }

    private func applyAppearanceMode() {
        vm.settings.refreshSystemAppearance()
        let isDark = (vm.settings.resolvedColorScheme == .dark)
        let targetAppearance = NSAppearance(named: isDark ? .darkAqua : .aqua)
        controlCenterPanel?.appearance = targetAppearance
        hudPanel?.appearance = targetAppearance
    }

    private func applyControlCenterPinLevel() {
        guard controlCenterPanel != nil else { return }
        controlCenterPanel.level = vm.settings.controlCenterPinned ? .floating : .normal
    }

    @objc func toggleControlCenter(_ sender: AnyObject?) {
        if controlCenterPanel.isVisible {
            controlCenterPanel.orderOut(nil)
        } else {
            showControlCenter()
        }
    }

    private func showControlCenter() {
        applyAppearanceMode()
        vm.refreshLocalState(forceRescanInstances: false, triggerQuotaFetch: false)
        vm.refreshOfficialQuotasIfStale(maxAge: 20.0)
        positionControlCenterSafely()
        applyControlCenterPinLevel()
        NSApp.activate(ignoringOtherApps: true)
        controlCenterPanel.makeKeyAndOrderFront(nil)
    }

    private func positionControlCenterSafely() {
        let screen = screenForCursorOrMain()
        let visible = screen.visibleFrame
        let size = CGSize(width: ccWidth, height: ccHeight)

        let desiredOrigin: CGPoint
        if let saved = vm.settings.customControlCenterOrigin {
            desiredOrigin = saved
        } else {
            // Default: cleanly positioned in upper-center / upper-right well below the menu bar & Notch!
            let x = visible.midX - size.width / 2.0
            let y = visible.maxY - size.height - 28.0
            desiredOrigin = CGPoint(x: x, y: y)
        }

        let clamped = clampOrigin(desiredOrigin, size: size, within: visible, margin: 12)
        isAdjustingCCFrame = true
        controlCenterPanel.setFrame(NSRect(origin: clamped, size: size), display: true, animate: false)
        isAdjustingCCFrame = false
    }

    private func resetAllWindowPositions() {
        vm.settings.resetAllWindowPositions()
        positionControlCenterSafely()
        updateHUDVisibilityAndPosition()
        vm.showToast("已重置工作台与悬浮框位置至屏幕可视区域")
    }

    // MARK: - Floating HUD

    private func setupFloatingHUD() {
        let hudView = FloatingHUDView(
            vm: vm,
            settings: vm.settings,
            onOpenControlCenter: { [weak self] in
                self?.showControlCenter()
            },
            onToggleExpand: { [weak self] in
                guard let self = self else { return }
                self.vm.hudExpanded.toggle()
                if self.vm.hudExpanded {
                    self.vm.refreshOfficialQuotasIfStale(maxAge: 20.0)
                }
                self.updateHUDVisibilityAndPosition()
            },
            onSwitchMode: { [weak self] newMode in
                guard let self = self else { return }
                self.vm.hudExpanded = false
                self.vm.settings.hudMode = newMode
                self.updateHUDVisibilityAndPosition()
            }
        )

        hudHostingView = NSHostingView(rootView: hudView)

        hudPanel = FloatingHUDPanel(
            contentRect: NSRect(x: 300, y: 700, width: 460, height: 48),
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )
        hudPanel.isFloatingPanel = true
        hudPanel.level = .floating
        hudPanel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
        hudPanel.backgroundColor = .clear
        hudPanel.isOpaque = false
        hudPanel.hasShadow = false
        hudPanel.isMovableByWindowBackground = true
        hudPanel.contentView = hudHostingView
        hudPanel.delegate = self

        applyAppearanceMode()
        updateHUDVisibilityAndPosition()
    }

    func windowDidMove(_ notification: Notification) {
        guard let movedWindow = notification.object as? NSWindow else { return }

        if movedWindow === controlCenterPanel {
            guard !isAdjustingCCFrame else { return }
            vm.settings.customControlCenterOrigin = controlCenterPanel.frame.origin
            return
        }

        if movedWindow === hudPanel {
            guard !isAdjustingHUDFrame else { return }
            let frame = hudPanel.frame
            if vm.settings.hudMode == .dynamicIsland {
                vm.settings.islandAnchor = .freeDrag
                vm.settings.customIslandOrigin = frame.origin
                vm.settings.customIslandTopY = Double(frame.maxY)
            } else if vm.settings.hudMode == .sideRail {
                vm.settings.sideRailEdge = .freeDrag
                vm.settings.customSideOrigin = frame.origin
            }
        }
    }

    private func updateHUDVisibilityAndPosition() {
        let mode = vm.settings.hudMode
        if mode == .hidden || vm.runningInstances.isEmpty {
            hudPanel.orderOut(nil)
            return
        }

        let activeWin = vm.activeWindowInfo
        let isFollowMode = (vm.settings.hudVisibilityPolicy == .followAntigravity)
        if isFollowMode {
            // Strictly show only when an Antigravity window (or Hub itself) is active; auto-hide on other apps
            guard activeWin?.isSystemFrontmost == true else {
                hudPanel.orderOut(nil)
                return
            }
        }

        hudHostingView.layoutSubtreeIfNeeded()
        let fitSize = hudHostingView.fittingSize
        let width = max(fitSize.width, mode == .dynamicIsland ? 380 : 244)
        let height = max(fitSize.height, mode == .dynamicIsland ? 44 : 200)
        let size = CGSize(width: width, height: height)

        let primaryScreenHeight = NSScreen.screens.first?.frame.height ?? 900
        let targetScreen = isFollowMode
            ? (screenForWindowBounds(activeWin?.cgBounds, primaryHeight: primaryScreenHeight) ?? screenForCursorOrMain())
            : (NSScreen.main ?? screenForCursorOrMain())
        let visible = targetScreen.visibleFrame

        let desiredOrigin: CGPoint
        if mode == .dynamicIsland {
            if vm.settings.islandAnchor == .freeDrag, let custom = vm.settings.customIslandOrigin {
                let topY = vm.settings.customIslandTopY.map { CGFloat($0) } ?? (custom.y + height)
                desiredOrigin = CGPoint(x: custom.x, y: topY - height)
            } else if isFollowMode, let win = activeWin {
                let winTopCocoaY = primaryScreenHeight - win.cgBounds.minY
                let y = min(winTopCocoaY - height - 10, visible.maxY - height - 10)
                let x = vm.settings.islandAnchor == .topRight
                    ? (win.cgBounds.maxX - width - 16)
                    : (win.cgBounds.midX - width / 2.0)
                desiredOrigin = CGPoint(x: x, y: y)
            } else {
                // Always-on-top fixed screen top layer (below menu bar / Notch, never obscured)
                let x = vm.settings.islandAnchor == .topRight
                    ? (visible.maxX - width - 16)
                    : (visible.midX - width / 2.0)
                desiredOrigin = CGPoint(x: x, y: visible.maxY - height - 8)
            }
        } else {
            if vm.settings.sideRailEdge == .freeDrag, let custom = vm.settings.customSideOrigin {
                desiredOrigin = custom
            } else if isFollowMode, let win = activeWin {
                let winMidCocoaY = primaryScreenHeight - win.cgBounds.midY
                let y = winMidCocoaY - (height / 2.0)
                let x: CGFloat
                if vm.settings.sideRailEdge == .leftEdge {
                    x = max(visible.minX + 8, win.cgBounds.minX - width - 8)
                } else {
                    let desiredRight = win.cgBounds.maxX + 8
                    x = (desiredRight + width <= visible.maxX - 8) ? desiredRight : (win.cgBounds.maxX - width - 12)
                }
                desiredOrigin = CGPoint(x: x, y: y)
            } else {
                let x = vm.settings.sideRailEdge == .leftEdge
                    ? (visible.minX + 12)
                    : (visible.maxX - width - 12)
                desiredOrigin = CGPoint(x: x, y: visible.midY - height / 2)
            }
        }

        let clamped = clampOrigin(desiredOrigin, size: size, within: visible, margin: 8)
        isAdjustingHUDFrame = true
        hudPanel.setFrame(NSRect(origin: clamped, size: size), display: true, animate: false)
        isAdjustingHUDFrame = false
        hudPanel.orderFrontRegardless()
    }

    // MARK: - Screen Clamping Helpers (Never Clip Behind Notch or Off-Screen)

    private func screenForCursorOrMain() -> NSScreen {
        let mouse = NSEvent.mouseLocation
        if let hit = NSScreen.screens.first(where: { $0.frame.contains(mouse) }) {
            return hit
        }
        return NSScreen.main ?? NSScreen.screens[0]
    }

    private func screenForWindowBounds(_ cgBounds: CGRect?, primaryHeight: CGFloat) -> NSScreen? {
        guard let b = cgBounds else { return nil }
        let centerCocoa = CGPoint(x: b.midX, y: primaryHeight - b.midY)
        return NSScreen.screens.first(where: { $0.frame.contains(centerCocoa) })
    }

    private func clampOrigin(_ origin: CGPoint, size: CGSize, within visible: NSRect, margin: CGFloat) -> CGPoint {
        let minX = visible.minX + margin
        let maxX = max(minX, visible.maxX - size.width - margin)
        let minY = visible.minY + margin
        let maxY = max(minY, visible.maxY - size.height - margin)
        return CGPoint(
            x: min(max(origin.x, minX), maxX),
            y: min(max(origin.y, minY), maxY)
        )
    }
}

// MARK: - Headless CLI Verification & Visual Previews

@MainActor
enum HubDiagnostics {
    static func runCLIReport() {
        let tracker = ProcessTracker()
        let monitor = TokenMonitor()
        let fetcher = OfficialQuotaFetcher()
        let instances = tracker.discoverInstalledInstances()
        let procs = tracker.scanRunningProcesses()

        print("=== Antigravity Hub v2.2 Official Quota & Token Diagnostics ===")
        for inst in instances {
            let proc = inst.id == "primary"
                ? procs.first(where: { $0.sandboxHome == nil })
                : procs.first(where: { $0.sandboxHome == inst.homePath })
            let m = monitor.collectMetrics(forHomePath: inst.homePath)
            let isRunning = proc != nil
            let hitStr = m.todayCacheHitPercent.map { String(format: "%.1f%%", $0) } ?? "N/A"
            print("[\(inst.appDisplayName)] running=\(isRunning) PID=\(proc?.pid ?? 0) RAM=\(proc?.memoryMB ?? 0)MB | Today=\(Formatters.compactTokens(m.todayTotalIO)) (out \(Formatters.compactTokens(m.todayOutput)), cache \(hitStr)) | Month=\(Formatters.compactTokens(m.monthTotalIO))")
            if isRunning {
                let q = fetcher.fetchOfficialQuota(forHomePath: inst.homePath, needMetadata: true)
                print("   Official Status: \(q.status)")
                print("   Account: \(q.accountEmail ?? "N/A") | Plan: \(q.planDisplayName ?? "N/A") (\(q.shortTierBadge ?? "-"))")
                if let g5 = q.gemini5h {
                    let p = Formatters.quotaPacing(bucket: g5, windowSeconds: 5 * 3600)
                    print("   Gemini 5h:      \(g5.remainingPercent)% (\(g5.resetText)) -> \(p.summary)")
                }
                if let gw = q.geminiWeekly {
                    let p = Formatters.quotaPacing(bucket: gw, windowSeconds: 7 * 86400)
                    let det = p.detail.map { " [\($0)]" } ?? ""
                    let bud = p.dailyBudgetText.map { " | \($0)" } ?? ""
                    let std = p.baselinePercent.map { " | 标准线 \(Int($0.rounded()))% (\(p.standardDeltaText ?? ""))" } ?? ""
                    print("   Gemini Weekly:  \(gw.remainingPercent)% (\(gw.resetText)) -> \(p.summary)\(det)\(bud)\(std)")
                }
                if let c5 = q.claudeGpt5h {
                    let p = Formatters.quotaPacing(bucket: c5, windowSeconds: 5 * 3600)
                    print("   Claude/GPT 5h:  \(c5.remainingPercent)% (\(c5.resetText)) -> \(p.summary)")
                }
                if let cw = q.claudeGptWeekly {
                    let p = Formatters.quotaPacing(bucket: cw, windowSeconds: 7 * 86400)
                    let det = p.detail.map { " [\($0)]" } ?? ""
                    let bud = p.dailyBudgetText.map { " | \($0)" } ?? ""
                    let std = p.baselinePercent.map { " | 标准线 \(Int($0.rounded()))% (\(p.standardDeltaText ?? ""))" } ?? ""
                    print("   Claude/GPT Wk:  \(cw.remainingPercent)% (\(cw.resetText)) -> \(p.summary)\(det)\(bud)\(std)")
                }
            }
        }

        let extractor = HandoverExtractor()
        let convs = extractor.discoverRecentConversations(for: instances, limit: 5)
        print("=== Zero-Quota Handover Discovery (\(convs.count) conversations) ===")
        for c in convs.prefix(3) {
            print("   \(c.displayLabel) (conv=\(c.conversationId.prefix(8)))")
        }
        if let first = convs.first, let res = extractor.generateZeroQuotaHandover(for: first) {
            print("   ✓ Zero-Quota Handover OK: userTurns=\(res.userTurnsExtracted), editedFiles=\(res.editedFilesCount), promptLen=\(res.pastePrompt.count), file=\(URL(fileURLWithPath: res.handoverFilePath).lastPathComponent)")
            try? FileManager.default.removeItem(atPath: res.handoverFilePath)
        }
    }

    static func renderVisualPreviews(toDirectory outDir: String, sanitizedDemo: Bool = false) {
        let fm = FileManager.default
        try? fm.createDirectory(atPath: outDir, withIntermediateDirectories: true)

        let vm = HubViewModel()
        if sanitizedDemo {
            let demoDays: [DailyTokenPoint] = [
                DailyTokenPoint(id: "d1", label: "六", totalTokens: 6_420_000, outputTokens: 480_000, isToday: false),
                DailyTokenPoint(id: "d2", label: "日", totalTokens: 11_800_000, outputTokens: 890_000, isToday: false),
                DailyTokenPoint(id: "d3", label: "一", totalTokens: 34_600_000, outputTokens: 2_410_000, isToday: false),
                DailyTokenPoint(id: "d4", label: "二", totalTokens: 29_100_000, outputTokens: 2_080_000, isToday: false),
                DailyTokenPoint(id: "d5", label: "三", totalTokens: 31_400_000, outputTokens: 2_250_000, isToday: false),
                DailyTokenPoint(id: "d6", label: "四", totalTokens: 18_700_000, outputTokens: 1_320_000, isToday: false),
                DailyTokenPoint(id: "d7", label: "今", totalTokens: 14_800_000, outputTokens: 1_060_000, isToday: true)
            ]
            var m1 = TokenMetrics()
            m1.todayInput = 13_740_000; m1.todayOutput = 1_060_000; m1.todayCacheRead = 116_500_000; m1.todayTurns = 412
            m1.monthInput = 172_400_000; m1.monthOutput = 13_200_000; m1.monthCacheRead = 1_490_000_000; m1.monthTurns = 8_640
            m1.allTimeInput = 201_200_000; m1.allTimeOutput = 15_600_000; m1.allTimeTurns = 10_280
            m1.daily7d = demoDays
            m1.todayModelShare = ModelFamilyShare(geminiTokens: 11_544_000, claudeTokens: 3_256_000, gptTokens: 0, otherTokens: 0)
            m1.monthModelShare = ModelFamilyShare(geminiTokens: 133_632_000, claudeTokens: 51_968_000, gptTokens: 0, otherTokens: 0)

            var q1 = OfficialQuotaSnapshot(
                status: .loaded,
                accountEmail: "dev***@example.com",
                planDisplayName: "Google AI Ultra",
                gemini5h: QuotaBucket(remainingPercent: 93.4, resetText: "3h 48m后重置"),
                geminiWeekly: QuotaBucket(remainingPercent: 91.2, resetText: "5d 18h后重置"),
                claudeGpt5h: QuotaBucket(remainingPercent: 86.4, resetText: "3h 12m后重置"),
                claudeGptWeekly: QuotaBucket(remainingPercent: 78.5, resetText: "3d 14h后重置"),
                fetchedAt: Date()
            )
            q1.status = .loaded

            var primaryInst = AntigravityInstanceState(
                id: "primary", appDisplayName: "Antigravity", homePath: "/tmp/demo-primary",
                appBundlePath: "/Applications/Antigravity.app", fallbackAccentHex: "#F59E0B"
            )
            primaryInst.isRunning = true; primaryInst.pid = 1001; primaryInst.memoryMB = 2480
            primaryInst.isFrontmostAntigravity = true; primaryInst.metrics = m1; primaryInst.officialQuota = q1

            var pro2Inst = AntigravityInstanceState(
                id: "pro2", appDisplayName: "Antigravity Pro 2", homePath: "/tmp/demo-pro2",
                appBundlePath: "/Applications/Antigravity Pro 2.app", fallbackAccentHex: "#38BDF8"
            )
            pro2Inst.metrics.monthInput = 8_200_000; pro2Inst.metrics.monthOutput = 640_000

            var workInst = AntigravityInstanceState(
                id: "work", appDisplayName: "Antigravity Work", homePath: "/tmp/demo-work",
                appBundlePath: "/Applications/Antigravity Work.app", fallbackAccentHex: "#A855F7"
            )
            workInst.metrics.monthInput = 4_100_000; workInst.metrics.monthOutput = 320_000

            vm.instances = [primaryInst, pro2Inst, workInst]
            vm.routerStatus = .active
            let demoConv = RecentConversationSummary(
                id: "primary:demo-conv-1",
                instanceId: "primary",
                instanceName: "Antigravity",
                homePath: "/tmp/demo-primary",
                conversationId: "demo0001",
                brainDirPath: "/tmp",
                transcriptPath: "/tmp/transcript.jsonl",
                lastModified: Date(),
                previewTitle: "重构 OAuth 回调路由并补全单测…"
            )
            vm.recentConversations = [demoConv]
            vm.selectedHandoverConversationId = demoConv.id
        } else {
            let tracker = ProcessTracker()
            let monitor = TokenMonitor()
            let fetcher = OfficialQuotaFetcher()
            let procs = tracker.scanRunningProcesses()
            var list = tracker.discoverInstalledInstances()
            for i in list.indices {
                let proc = list[i].id == "primary"
                    ? procs.first(where: { $0.sandboxHome == nil })
                    : procs.first(where: { $0.sandboxHome == list[i].homePath })
                list[i].isRunning = proc != nil
                list[i].pid = proc?.pid
                list[i].memoryMB = proc?.memoryMB ?? 0
                list[i].isFrontmostAntigravity = (proc != nil && i == 0)
                list[i].metrics = monitor.collectMetrics(forHomePath: list[i].homePath)
                if list[i].isRunning {
                    list[i].officialQuota = fetcher.fetchOfficialQuota(forHomePath: list[i].homePath)
                }
            }
            vm.instances = list
            vm.routerStatus = .active
            let convs = HandoverExtractor().discoverRecentConversations(for: list, limit: 5)
            vm.recentConversations = convs
            if let first = convs.first {
                vm.selectedHandoverConversationId = first.id
            }
        }

        // Mask email in preview screenshots for privacy
        let prevMask = vm.settings.maskEmailForPrivacy
        let prevAppearance = vm.settings.appearanceMode
        vm.settings.maskEmailForPrivacy = true

        func renderCC(mode: AppAppearanceMode, tab: Int, fileName: String) {
            vm.settings.appearanceMode = mode
            let ccView = ControlCenterView(
                vm: vm,
                settings: vm.settings,
                initialTab: tab,
                onClose: {},
                onQuit: {},
                onHUDChanged: {},
                onResetPositions: {}
            )
            let hosting = NSHostingView(rootView: ccView)
            let size = NSSize(width: 456, height: 788)
            hosting.frame = NSRect(origin: .zero, size: size)
            let offWindow = NSWindow(contentRect: NSRect(origin: .zero, size: size), styleMask: [.borderless], backing: .buffered, defer: false)
            offWindow.appearance = (mode == .light) ? NSAppearance(named: .aqua) : NSAppearance(named: .darkAqua)
            offWindow.contentView = hosting
            hosting.layoutSubtreeIfNeeded()
            if let bitmap = hosting.bitmapImageRepForCachingDisplay(in: hosting.bounds) {
                hosting.cacheDisplay(in: hosting.bounds, to: bitmap)
                if let png = bitmap.representation(using: .png, properties: [:]) {
                    let path = (outDir as NSString).appendingPathComponent(fileName)
                    try? png.write(to: URL(fileURLWithPath: path))
                    print("Rendered: \(path) (\(bitmap.pixelsWide)x\(bitmap.pixelsHigh))")
                }
            }
        }

        renderCC(mode: .dark, tab: 0, fileName: "preview-control-center-dark.png")
        renderCC(mode: .light, tab: 0, fileName: "preview-control-center-light.png")
        renderCC(mode: .light, tab: 1, fileName: "preview-settings-light.png")
        renderCC(mode: .light, tab: 2, fileName: "preview-modules-light.png")

        func savePNG<V: View>(_ view: V, fileName: String) {
            let renderer = ImageRenderer(content: view)
            renderer.scale = 2.0
            if let cgImage = renderer.cgImage {
                let rep = NSBitmapImageRep(cgImage: cgImage)
                if let png = rep.representation(using: .png, properties: [:]) {
                    let path = (outDir as NSString).appendingPathComponent(fileName)
                    try? png.write(to: URL(fileURLWithPath: path))
                    print("Rendered: \(path) (\(cgImage.width)x\(cgImage.height))")
                }
            }
        }

        let savedMode = vm.settings.hudMode
        vm.settings.appearanceMode = .light
        vm.settings.hudMode = .dynamicIsland
        vm.hudExpanded = false
        savePNG(
            FloatingHUDView(vm: vm, settings: vm.settings, onOpenControlCenter: {}, onToggleExpand: {}, onSwitchMode: { _ in })
                .environment(\.colorScheme, .light)
                .padding(16).background(Color(hex: "#E2E8F0")),
            fileName: "preview-top-banner-light.png"
        )

        vm.settings.appearanceMode = .dark
        vm.hudExpanded = true
        savePNG(
            FloatingHUDView(vm: vm, settings: vm.settings, onOpenControlCenter: {}, onToggleExpand: {}, onSwitchMode: { _ in })
                .environment(\.colorScheme, .dark)
                .padding(16).background(Color(hex: "#181C26")),
            fileName: "preview-top-banner-expanded-dark.png"
        )
        vm.hudExpanded = false

        vm.settings.appearanceMode = .light
        vm.settings.hudMode = .sideRail
        savePNG(
            FloatingHUDView(vm: vm, settings: vm.settings, onOpenControlCenter: {}, onToggleExpand: {}, onSwitchMode: { _ in })
                .environment(\.colorScheme, .light)
                .padding(16).background(Color(hex: "#E2E8F0")),
            fileName: "preview-side-panel-light.png"
        )

        let reportPath = (outDir as NSString).appendingPathComponent("preview-report-card.png")
        if let saved = ReportCardExporter.exportReportCard(from: vm, customOutputPath: reportPath, copyToClipboard: false) {
            print("Rendered: \(saved)")
        }

        vm.settings.hudMode = savedMode
        vm.settings.appearanceMode = prevAppearance
        vm.settings.maskEmailForPrivacy = prevMask
    }
}

@main
struct AntigravityHubMain {
    @MainActor
    static func main() {
        let args = CommandLine.arguments
        if args.contains("--cli-report") {
            HubDiagnostics.runCLIReport()
            exit(0)
        }
        if let idx = args.firstIndex(of: "--render-demo-assets"), idx + 1 < args.count {
            let app = NSApplication.shared
            app.setActivationPolicy(.prohibited)
            HubDiagnostics.renderVisualPreviews(toDirectory: args[idx + 1], sanitizedDemo: true)
            exit(0)
        }
        if let idx = args.firstIndex(of: "--render-previews"), idx + 1 < args.count {
            let app = NSApplication.shared
            app.setActivationPolicy(.prohibited)
            HubDiagnostics.renderVisualPreviews(toDirectory: args[idx + 1], sanitizedDemo: false)
            exit(0)
        }

        let app = NSApplication.shared
        let delegate = HubAppDelegate()
        app.delegate = delegate
        app.setActivationPolicy(.accessory)
        app.run()
    }
}
