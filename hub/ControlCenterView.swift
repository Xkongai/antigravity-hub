import SwiftUI

struct ControlCenterView: View {
    @ObservedObject var vm: HubViewModel
    @ObservedObject var settings: SettingsStore
    @State private var selectedTab: Int
    @State private var showOfflineDrawer: Bool = false
    @State private var newInstanceName: String = ""
    @State private var newInstanceAddToDock: Bool = true

    var onClose: () -> Void
    var onQuit: () -> Void
    var onHUDChanged: () -> Void
    var onResetPositions: () -> Void

    init(
        vm: HubViewModel,
        settings: SettingsStore,
        initialTab: Int = 0,
        onClose: @escaping () -> Void,
        onQuit: @escaping () -> Void,
        onHUDChanged: @escaping () -> Void,
        onResetPositions: @escaping () -> Void
    ) {
        self.vm = vm
        self.settings = settings
        self._selectedTab = State(initialValue: initialTab)
        self.onClose = onClose
        self.onQuit = onQuit
        self.onHUDChanged = onHUDChanged
        self.onResetPositions = onResetPositions
    }

    private var effectiveColorScheme: ColorScheme {
        settings.resolvedColorScheme
    }

    private var pal: HubPalette {
        HubPalette(colorScheme: effectiveColorScheme)
    }

    var body: some View {
        ZStack(alignment: .bottom) {
            VStack(spacing: 0) {
                headerBar
                tabSelector
                Divider().opacity(pal.dividerOpacity)

                Group {
                    switch selectedTab {
                    case 0: monitorTab
                    case 1: settingsTab
                    default: modulesTab
                    }
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)

                Divider().opacity(pal.dividerOpacity)
                footerBar
            }
            .frame(width: 456, height: 788)
            .background(
                LinearGradient(
                    colors: pal.windowGradient,
                    startPoint: .topLeading,
                    endPoint: .bottomTrailing
                )
            )
            .overlay(
                RoundedRectangle(cornerRadius: 14)
                    .stroke(pal.border, lineWidth: 1)
            )
            .clipShape(RoundedRectangle(cornerRadius: 14))
            .preferredColorScheme(effectiveColorScheme)
            .environment(\.colorScheme, effectiveColorScheme)

            if let toast = vm.toastMessage {
                Text(toast)
                    .font(.system(size: 11, weight: .medium))
                    .foregroundColor(.white)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 7)
                    .background(Color(hex: "#16A34A").opacity(0.95))
                    .clipShape(Capsule())
                    .shadow(color: .black.opacity(0.28), radius: 8, y: 4)
                    .padding(.bottom, 50)
                    .transition(.move(edge: .bottom).combined(with: .opacity))
            }
        }
        .animation(.easeInOut(duration: 0.2), value: vm.toastMessage)
    }

    // MARK: - Draggable Header (Can drag anywhere on screen + Pin + Close)

    private var headerBar: some View {
        VStack(spacing: 5) {
            Capsule()
                .fill(pal.textFaint.opacity(0.75))
                .frame(width: 36, height: 3.5)
                .padding(.top, 7)

            HStack(spacing: 9) {
                ZStack {
                    RoundedRectangle(cornerRadius: 8)
                        .fill(
                            LinearGradient(
                                colors: [Color(hex: "#38BDF8"), Color(hex: "#6366F1"), Color(hex: "#F59E0B")],
                                startPoint: .topLeading,
                                endPoint: .bottomTrailing
                            )
                        )
                        .frame(width: 28, height: 28)
                    Image(systemName: "square.stack.3d.up.fill")
                        .font(.system(size: 13, weight: .bold))
                        .foregroundColor(.white)
                }

                VStack(alignment: .leading, spacing: 1) {
                    Text("Antigravity Hub 工作台")
                        .font(.system(size: 13.5, weight: .bold))
                        .foregroundColor(pal.textPrimary)
                    Text("按住顶部可自由拖动 · 官方实时额度与 Token 监控")
                        .font(.system(size: 9.5))
                        .foregroundColor(pal.textMuted)
                }

                Spacer()

                Button {
                    settings.controlCenterPinned.toggle()
                    onHUDChanged()
                    vm.showToast(settings.controlCenterPinned ? "工作台已置顶显示" : "已取消工作台置顶")
                } label: {
                    Image(systemName: settings.controlCenterPinned ? "pin.fill" : "pin")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(settings.controlCenterPinned ? pal.amberAccent : pal.textMuted)
                        .frame(width: 26, height: 26)
                        .background(settings.controlCenterPinned ? pal.amberAccent.opacity(0.16) : pal.controlSurface)
                        .clipShape(RoundedRectangle(cornerRadius: 6))
                }
                .buttonStyle(.plain)
                .help(settings.controlCenterPinned ? "取消窗口置顶" : "置顶工作台（切换窗口不遮挡）")

                Button {
                    onClose()
                } label: {
                    Image(systemName: "xmark")
                        .font(.system(size: 10.5, weight: .bold))
                        .foregroundColor(pal.textSecondary)
                        .frame(width: 26, height: 26)
                        .background(pal.controlSurface)
                        .clipShape(RoundedRectangle(cornerRadius: 6))
                }
                .buttonStyle(.plain)
                .help("隐藏工作台（Esc）")
            }
            .padding(.horizontal, 16)
            .padding(.bottom, 8)
        }
    }

    private var tabSelector: some View {
        HStack(spacing: 6) {
            tabPill(title: "实时监控", icon: "chart.bar.doc.horizontal", index: 0)
            tabPill(title: "外观与位置", icon: "macwindow.on.rectangle", index: 1)
            tabPill(title: "按需扩展", icon: "puzzlepiece.extension", index: 2)
        }
        .padding(.horizontal, 16)
        .padding(.bottom, 10)
    }

    private func tabPill(title: String, icon: String, index: Int) -> some View {
        let active = selectedTab == index
        return Button {
            selectedTab = index
        } label: {
            HStack(spacing: 5) {
                Image(systemName: icon)
                    .font(.system(size: 10, weight: .semibold))
                Text(title)
                    .font(.system(size: 11, weight: active ? .bold : .medium))
            }
            .foregroundColor(active ? pal.indigoTabText : pal.textMuted)
            .frame(maxWidth: .infinity)
            .padding(.vertical, 6)
            .background(active ? pal.indigoTabFill : pal.subtleCardSurface)
            .overlay(
                RoundedRectangle(cornerRadius: 7)
                    .stroke(active ? pal.indigoTabStroke : pal.subtleBorder, lineWidth: 1)
            )
            .clipShape(RoundedRectangle(cornerRadius: 7))
        }
        .buttonStyle(.plain)
    }

    // MARK: - Tab 0: Active Account & Token Monitor

    private var monitorTab: some View {
        ScrollView(.vertical, showsIndicators: false) {
            VStack(spacing: 11) {
                // 1. Today (Calendar Day) & Month (Calendar Month) Token Overview
                HStack(spacing: 8) {
                    tokenSummaryTile(
                        title: "今日 Token",
                        scopeLabel: "(自然日)",
                        value: Formatters.compactTokens(vm.totalTodayTokens),
                        subDetail: summarySubDetail(output: vm.totalTodayOutput, cacheHit: vm.totalTodayCacheHitPercent),
                        icon: "sun.max.fill",
                        accent: pal.skyAccent
                    )
                    tokenSummaryTile(
                        title: "本月 Token",
                        scopeLabel: "(自然月)",
                        value: Formatters.compactTokens(vm.totalMonthTokens),
                        subDetail: summarySubDetail(output: vm.totalMonthOutput, cacheHit: vm.totalMonthCacheHitPercent),
                        icon: "calendar",
                        accent: pal.amberAccent
                    )
                }

                // 2. Last 7 Calendar Days Mini Bar Sparkline
                if !vm.aggregatedDaily7d.isEmpty {
                    sevenDaySparklineCard(points: vm.aggregatedDaily7d)
                }

                // 3. Currently Running Instances
                if vm.runningInstances.isEmpty {
                    emptyRunningState
                } else {
                    ForEach(vm.runningInstances) { inst in
                        runningInstanceCard(inst)
                    }
                }

                // 4. Collapsible Offline Sandboxes Drawer
                if !vm.offlineInstances.isEmpty {
                    offlineDrawer
                }
            }
            .padding(.horizontal, 16)
            .padding(.vertical, 11)
        }
    }

    private func summarySubDetail(output: Int, cacheHit: Double?) -> String {
        let outStr = "输出 \(Formatters.compactTokens(output))"
        if let hit = cacheHit {
            return "\(outStr) · 缓存 \(Int(hit.rounded()))%"
        }
        return outStr
    }

    private func tokenSummaryTile(
        title: String,
        scopeLabel: String,
        value: String,
        subDetail: String,
        icon: String,
        accent: Color
    ) -> some View {
        HStack(spacing: 9) {
            Image(systemName: icon)
                .font(.system(size: 13.5))
                .foregroundColor(accent)
                .frame(width: 28, height: 28)
                .background(accent.opacity(pal.isDark ? 0.14 : 0.12))
                .clipShape(RoundedRectangle(cornerRadius: 7))

            VStack(alignment: .leading, spacing: 1) {
                Text(title)
                    .font(.system(size: 10.5, weight: .semibold))
                    .foregroundColor(pal.textPrimary.opacity(0.9))
                Text(scopeLabel)
                    .font(.system(size: 8.5))
                    .foregroundColor(pal.textMuted)
                Text(value)
                    .font(.system(size: 16, weight: .bold).monospacedDigit())
                    .foregroundColor(pal.textPrimary)
                    .padding(.top, 1)
                Text(subDetail)
                    .font(.system(size: 9).monospacedDigit())
                    .foregroundColor(pal.textMuted)
                    .lineLimit(1)
            }
            Spacer(minLength: 0)
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 9)
        .background(pal.cardSurface)
        .overlay(
            RoundedRectangle(cornerRadius: 10)
                .stroke(pal.subtleBorder, lineWidth: 1)
        )
        .clipShape(RoundedRectangle(cornerRadius: 10))
        .shadow(color: .black.opacity(pal.isDark ? 0 : 0.04), radius: 4, y: 1)
    }

    private func sevenDaySparklineCard(points: [DailyTokenPoint]) -> some View {
        let maxVal = max(1, points.map { $0.totalTokens }.max() ?? 1)
        let weekTotal = points.reduce(0) { $0 + $1.totalTokens }

        return VStack(alignment: .leading, spacing: 7) {
            HStack {
                HStack(spacing: 4) {
                    Image(systemName: "chart.bar.fill")
                        .font(.system(size: 9.5))
                        .foregroundColor(pal.skyAccent)
                    Text("近 7 天 Token 趋势")
                        .font(.system(size: 10.5, weight: .semibold))
                        .foregroundColor(pal.textPrimary.opacity(0.9))
                    Text("(按自然日)")
                        .font(.system(size: 9))
                        .foregroundColor(pal.textMuted)
                }
                Spacer()
                Text("7日 \(Formatters.compactTokens(weekTotal))")
                    .font(.system(size: 9.5, weight: .medium).monospacedDigit())
                    .foregroundColor(pal.textMuted)
                Button {
                    vm.exportMonthlyReportCard()
                } label: {
                    HStack(spacing: 3) {
                        Image(systemName: "sparkles.rectangle.stack.fill")
                            .font(.system(size: 8.5))
                        Text("本月战报")
                            .font(.system(size: 9, weight: .bold))
                    }
                    .foregroundColor(pal.isDark ? .black : .white)
                    .padding(.horizontal, 7)
                    .padding(.vertical, 3)
                    .background(
                        LinearGradient(
                            colors: [Color(hex: "#F59E0B"), Color(hex: "#D97706")],
                            startPoint: .leading,
                            endPoint: .trailing
                        )
                    )
                    .clipShape(Capsule())
                }
                .buttonStyle(.plain)
                .help("一键生成高清「本月 AI 算力战报」分享图（自动保存桌面并复制到剪贴板）")
            }

            HStack(alignment: .bottom, spacing: 8) {
                ForEach(points) { pt in
                    let ratio = CGFloat(pt.totalTokens) / CGFloat(maxVal)
                    let barHeight = pt.totalTokens > 0 ? max(5, ratio * 34) : 3
                    let pastTop = pal.isDark ? Color.white.opacity(pt.totalTokens > 0 ? 0.34 : 0.09) : Color(hex: "#94A3B8").opacity(pt.totalTokens > 0 ? 0.65 : 0.22)
                    let pastBot = pal.isDark ? Color.white.opacity(pt.totalTokens > 0 ? 0.16 : 0.05) : Color(hex: "#CBD5E1").opacity(pt.totalTokens > 0 ? 0.65 : 0.2)

                    VStack(spacing: 3) {
                        Text(pt.totalTokens > 0 ? Formatters.compactTokens(pt.totalTokens) : "-")
                            .font(.system(size: 8).monospacedDigit())
                            .foregroundColor(pt.isToday ? pal.skyAccent : pal.textMuted)
                            .lineLimit(1)
                            .minimumScaleFactor(0.75)

                        RoundedRectangle(cornerRadius: 3)
                            .fill(
                                pt.isToday
                                    ? LinearGradient(colors: [pal.skyAccent, Color(hex: "#6366F1")], startPoint: .top, endPoint: .bottom)
                                    : LinearGradient(colors: [pastTop, pastBot], startPoint: .top, endPoint: .bottom)
                            )
                            .frame(height: barHeight)

                        Text(pt.label)
                            .font(.system(size: 8.5, weight: pt.isToday ? .bold : .regular))
                            .foregroundColor(pt.isToday ? pal.textPrimary : pal.textMuted)
                    }
                    .frame(maxWidth: .infinity)
                    .help("\(pt.id)：总 Token \(Formatters.compactTokens(pt.totalTokens))（输出 \(Formatters.compactTokens(pt.outputTokens))）")
                }
            }
            .frame(height: 62, alignment: .bottom)
        }
        .padding(.horizontal, 11)
        .padding(.vertical, 9)
        .background(pal.cardSurface)
        .overlay(
            RoundedRectangle(cornerRadius: 10)
                .stroke(pal.subtleBorder, lineWidth: 1)
        )
        .clipShape(RoundedRectangle(cornerRadius: 10))
        .shadow(color: .black.opacity(pal.isDark ? 0 : 0.04), radius: 4, y: 1)
    }

    private var emptyRunningState: some View {
        VStack(spacing: 8) {
            Image(systemName: "moon.zzz.fill")
                .font(.system(size: 24))
                .foregroundColor(pal.textFaint)
            Text("当前没有运行中的 Antigravity 客户端")
                .font(.system(size: 12.5, weight: .semibold))
                .foregroundColor(pal.textPrimary)
            Text("启动任意一个 Antigravity 窗口后，这里会自动识别并展示官方实时额度")
                .font(.system(size: 10.5))
                .foregroundColor(pal.textMuted)
                .multilineTextAlignment(.center)
        }
        .frame(maxWidth: .infinity)
        .padding(.vertical, 24)
        .padding(.horizontal, 16)
        .background(pal.cardSurface)
        .overlay(RoundedRectangle(cornerRadius: 12).stroke(pal.subtleBorder, lineWidth: 1))
        .clipShape(RoundedRectangle(cornerRadius: 12))
    }

    private func runningInstanceCard(_ inst: AntigravityInstanceState) -> some View {
        let q = inst.officialQuota
        let isMultiRunning = vm.runningInstances.count > 1
        let showMultiExtras = settings.enableMultiAccountEnhancements && isMultiRunning
        let isRecommended = (vm.recommendedInstanceId == inst.id)

        return VStack(alignment: .leading, spacing: 10) {
            HStack(alignment: .top, spacing: 8) {
                VStack(alignment: .leading, spacing: 3) {
                    HStack(spacing: 6) {
                        Circle()
                            .fill(pal.greenStatus)
                            .frame(width: 7.5, height: 7.5)

                        Text(inst.appDisplayName)
                            .font(.system(size: 13.5, weight: .bold))
                            .foregroundColor(pal.textPrimary)

                        if let plan = q.planDisplayName {
                            Text(plan)
                                .font(.system(size: 9.5, weight: .bold))
                                .foregroundColor(.black)
                                .padding(.horizontal, 7)
                                .padding(.vertical, 2)
                                .background(inst.accentColor)
                                .clipShape(Capsule())
                        } else if q.status == .loading {
                            Text("识别中")
                                .font(.system(size: 9, weight: .semibold))
                                .foregroundColor(pal.textSecondary)
                                .padding(.horizontal, 6)
                                .padding(.vertical, 2)
                                .background(pal.controlSurface)
                                .clipShape(Capsule())
                        }

                        if showMultiExtras && isRecommended {
                            Text("推荐主力")
                                .font(.system(size: 8.5, weight: .bold))
                                .foregroundColor(pal.greenStatus)
                                .padding(.horizontal, 5.5)
                                .padding(.vertical, 1.5)
                                .background(pal.greenStatus.opacity(0.15))
                                .clipShape(Capsule())
                        }
                    }

                    HStack(spacing: 6) {
                        if let email = inst.displayEmail(masked: settings.maskEmailForPrivacy) {
                            Text(email)
                                .font(.system(size: 10.5).monospaced())
                                .foregroundColor(pal.textSecondary)
                        } else if q.status == .loading {
                            Text("正在通过官方 CLI 同步账号与会员等级...")
                                .font(.system(size: 10))
                                .foregroundColor(pal.textMuted)
                        }

                        if showMultiExtras {
                            Text(inst.metrics.activityBadgeText)
                                .font(.system(size: 9, weight: .semibold))
                                .foregroundColor(inst.metrics.isRecentlyGenerating ? pal.skyAccent : pal.textMuted)
                        }
                    }
                }

                Spacer()

                VStack(alignment: .trailing, spacing: 4) {
                    if isMultiRunning {
                        Button {
                            vm.focusOrLaunch(inst)
                        } label: {
                            HStack(spacing: 3) {
                                Image(systemName: "arrow.up.forward.app")
                                    .font(.system(size: 9))
                                Text("切窗口")
                                    .font(.system(size: 10, weight: .semibold))
                            }
                            .foregroundColor(.black)
                            .padding(.horizontal, 8)
                            .padding(.vertical, 3.5)
                            .background(inst.accentColor)
                            .clipShape(RoundedRectangle(cornerRadius: 6))
                        }
                        .buttonStyle(.plain)
                    } else {
                        HStack(spacing: 4) {
                            Circle().fill(pal.greenStatus).frame(width: 5.5, height: 5.5)
                            Text("运行中")
                                .font(.system(size: 10, weight: .semibold))
                                .foregroundColor(pal.greenStatus)
                        }
                        .padding(.horizontal, 7)
                        .padding(.vertical, 3)
                        .background(pal.greenStatus.opacity(0.12))
                        .clipShape(Capsule())
                    }

                    HStack(spacing: 4) {
                        Text("\(inst.memoryMB) MB ·")
                            .font(.system(size: 9).monospacedDigit())
                            .foregroundColor(pal.textMuted)
                        if vm.isFetchingOfficialQuotas && inst.isRunning {
                            Text("同步中...")
                                .font(.system(size: 9, weight: .semibold))
                                .foregroundColor(pal.skyAccent)
                        } else {
                            Text(Formatters.relativeMinutes(q.fetchedAt))
                                .font(.system(size: 9).monospacedDigit())
                                .foregroundColor(pal.textMuted)
                        }
                    }
                }
            }

            Divider().opacity(pal.dividerOpacity)

            switch q.status {
            case .loaded:
                VStack(spacing: 7.5) {
                    if let g5 = q.gemini5h {
                        officialQuotaRow(title: "Gemini 5-hour", bucket: g5, windowSeconds: 5 * 3600)
                    }
                    if let gw = q.geminiWeekly {
                        officialQuotaRow(title: "Gemini Weekly", bucket: gw, windowSeconds: 7 * 86400)
                    }
                    if let c5 = q.claudeGpt5h {
                        officialQuotaRow(title: "Claude/GPT 5-hour", bucket: c5, windowSeconds: 5 * 3600)
                    }
                    if let cw = q.claudeGptWeekly {
                        officialQuotaRow(title: "Claude/GPT Weekly", bucket: cw, windowSeconds: 7 * 86400)
                    }
                }
            case .loading:
                HStack(spacing: 8) {
                    ProgressView().controlSize(.small)
                    Text("正在同步官方 5-hour 与 Weekly 剩余额度...")
                        .font(.system(size: 11))
                        .foregroundColor(pal.textSecondary)
                }
                .padding(.vertical, 8)
            case .needsCLIOnboarding:
                HStack(spacing: 8) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("该客户端尚未登录 Google 账号")
                            .font(.system(size: 10.5, weight: .semibold))
                            .foregroundColor(pal.amberAccent)
                        Text("在客户端内登录 Google 账号后，Hub 将全自动同步官方额度（免任何终端操作）")
                            .font(.system(size: 9.5))
                            .foregroundColor(pal.textMuted)
                    }
                    Spacer()
                    Button("打开登录") {
                        vm.openCLIOnboarding(inst)
                    }
                    .font(.system(size: 10, weight: .semibold))
                    .padding(.horizontal, 9)
                    .padding(.vertical, 5)
                    .background(Color(hex: "#F59E0B"))
                    .foregroundColor(.black)
                    .clipShape(RoundedRectangle(cornerRadius: 6))
                    .buttonStyle(.plain)
                }
                .padding(8)
                .background(Color(hex: "#F59E0B").opacity(0.12))
                .clipShape(RoundedRectangle(cornerRadius: 8))
            case .cliNotFound:
                Text("未检测到官方 agy CLI，请在终端执行 agy install 启用官方额度同步")
                    .font(.system(size: 10.5))
                    .foregroundColor(Color(hex: "#E11D48"))
            case .unavailable(let reason):
                HStack(spacing: 8) {
                    Text("官方额度暂不可用：\(reason)")
                        .font(.system(size: 10.5))
                        .foregroundColor(pal.textMuted)
                    Spacer()
                    Button("重试") {
                        vm.refreshOfficialQuotas(force: true)
                    }
                    .font(.system(size: 9.5, weight: .semibold))
                    .padding(.horizontal, 8)
                    .padding(.vertical, 3.5)
                    .background(pal.controlSurface)
                    .foregroundColor(pal.textPrimary)
                    .clipShape(RoundedRectangle(cornerRadius: 5))
                    .buttonStyle(.plain)
                }
            }

            let share = inst.metrics.todayModelShare.hasData ? inst.metrics.todayModelShare : inst.metrics.monthModelShare
            let shareLabel = inst.metrics.todayModelShare.hasData ? "今日模型" : "本月模型"
            if share.hasData || inst.metrics.todayCacheHitPercent != nil || inst.metrics.monthCacheHitPercent != nil {
                modelAndCacheStrip(
                    shareLabel: shareLabel,
                    share: share,
                    cacheHit: inst.metrics.todayCacheHitPercent ?? inst.metrics.monthCacheHitPercent
                )
            }

            Divider().opacity(pal.dividerOpacity)

            HStack(spacing: 7) {
                tokenStatPill(
                    title: "今日 Token",
                    scope: "(自然日)",
                    primary: Formatters.compactTokens(inst.metrics.todayTotalIO),
                    secondary: "输出 \(Formatters.compactTokens(inst.metrics.todayOutput))",
                    color: pal.skyAccent
                )
                tokenStatPill(
                    title: "本月 Token",
                    scope: "(自然月)",
                    primary: Formatters.compactTokens(inst.metrics.monthTotalIO),
                    secondary: "输出 \(Formatters.compactTokens(inst.metrics.monthOutput))",
                    color: pal.amberAccent
                )
                tokenStatPill(
                    title: "累计 Token",
                    scope: "(历史总计)",
                    primary: Formatters.compactTokens(inst.metrics.allTimeTotalIO),
                    secondary: "\(inst.metrics.allTimeTurns) 轮对话",
                    color: pal.purpleAccent
                )
            }
        }
        .padding(13)
        .background(pal.cardSurface)
        .overlay(
            RoundedRectangle(cornerRadius: 12)
                .stroke(
                    inst.isFrontmostAntigravity ? inst.accentColor.opacity(pal.isDark ? 0.7 : 0.85) : pal.border,
                    lineWidth: inst.isFrontmostAntigravity ? 1.4 : 1
                )
        )
        .clipShape(RoundedRectangle(cornerRadius: 12))
        .shadow(color: .black.opacity(pal.isDark ? 0 : 0.05), radius: 6, y: 2)
    }

    private func officialQuotaRow(title: String, bucket: QuotaBucket, windowSeconds: Double) -> some View {
        let barColor = pal.quotaColor(remainingPct: bucket.remainingPercent)
        let frac = max(0, min(1, bucket.remainingPercent / 100.0))
        let pacing = Formatters.quotaPacing(bucket: bucket, windowSeconds: windowSeconds)
        let isWeekly = windowSeconds >= 86400

        return VStack(alignment: .leading, spacing: 3.5) {
            HStack(spacing: 5) {
                Text("\(title) 剩余 \(Formatters.quotaPercentPrecise(bucket.remainingPercent))")
                    .font(.system(size: 11.5, weight: .semibold).monospacedDigit())
                    .foregroundColor(pal.textPrimary)
                    .lineLimit(1)
                    .fixedSize(horizontal: true, vertical: false)
                Spacer(minLength: 4)
                if isWeekly, let baseline = pacing.baselinePercent {
                    Text("标准线 \(Int(baseline.rounded()))%")
                        .font(.system(size: 9, weight: .semibold).monospacedDigit())
                        .foregroundColor(pal.isDark ? Color.white.opacity(0.75) : pal.textSecondary)
                        .padding(.horizontal, 4.5)
                        .padding(.vertical, 1)
                        .background(pal.controlSurface)
                        .clipShape(RoundedRectangle(cornerRadius: 4))
                        .fixedSize()
                }
                Text(pacing.resetScheduleText ?? bucket.resetText)
                    .font(.system(size: isWeekly ? 9.3 : 10).monospacedDigit())
                    .foregroundColor(pal.textMuted)
                    .lineLimit(1)
                    .minimumScaleFactor(0.84)
            }

            GeometryReader { geo in
                ZStack(alignment: .leading) {
                    Capsule()
                        .fill(pal.barTrack)
                        .frame(height: isWeekly ? 7 : 6)

                    Capsule()
                        .fill(barColor)
                        .frame(width: max(frac > 0 ? 6 : 0, geo.size.width * CGFloat(frac)), height: isWeekly ? 7 : 6)

                    // 7-day equal-division daily guide notches on Weekly bar (14.3% per day)
                    if isWeekly {
                        ForEach(1..<7, id: \.self) { dayIdx in
                            let x = geo.size.width * CGFloat(Double(dayIdx) / 7.0)
                            Rectangle()
                                .fill(pal.isDark ? Color.black.opacity(0.32) : Color.white.opacity(0.55))
                                .frame(width: 1, height: 7)
                                .offset(x: x - 0.5)
                        }
                    }

                    // Precision remaining-time standard line marker on Weekly bar
                    if let baseline = pacing.baselinePercent, baseline > 1.5, baseline < 98.5 {
                        let tickX = max(3, min(geo.size.width - 3, geo.size.width * CGFloat(baseline / 100.0)))
                        ZStack(alignment: .top) {
                            RoundedRectangle(cornerRadius: 1)
                                .fill(pal.isDark ? Color.white.opacity(0.92) : Color(hex: "#0F172A").opacity(0.85))
                                .frame(width: 2.2, height: 12)
                                .shadow(color: pal.isDark ? Color.white.opacity(0.4) : Color.black.opacity(0.18), radius: 2)
                            Circle()
                                .fill(pal.isDark ? Color.white : Color(hex: "#0F172A"))
                                .frame(width: 4.5, height: 4.5)
                                .offset(y: -1.5)
                        }
                        .offset(x: tickX - 2.25)
                    }
                }
                .frame(height: isWeekly ? 13 : 6, alignment: .leading)
            }
            .frame(height: isWeekly ? 13 : 6)
            .help(pacing.baselinePercent != nil ? "7 段细刻度为每日 14.3% 均摊格；亮色竖针为当前剩余时间对应的 7 天平均标准线——进度条在标准线右侧代表余量宽裕，在左侧代表消耗超速" : "")

            HStack(spacing: 6) {
                Text(pacing.summary)
                    .font(.system(size: 9.5, weight: .medium))
                    .foregroundColor(pal.pacingColor(for: pacing.colorHex))
                    .lineLimit(1)
                    .minimumScaleFactor(0.84)
                    .help(pacing.runwayTooltip ?? "")
                if let detail = pacing.detail {
                    Spacer(minLength: 4)
                    Text(detail)
                        .font(.system(size: 9, weight: .semibold).monospacedDigit())
                        .foregroundColor(pal.textMuted)
                        .padding(.horizontal, 5)
                        .padding(.vertical, 1.5)
                        .background(pal.controlSurface)
                        .clipShape(RoundedRectangle(cornerRadius: 4))
                        .fixedSize()
                }
            }

            if isWeekly, let dailyText = pacing.dailyBudgetText {
                HStack(spacing: 6) {
                    Image(systemName: "calendar.badge.clock")
                        .font(.system(size: 8.5, weight: .semibold))
                        .foregroundColor(pal.textMuted)
                    Text(dailyText)
                        .font(.system(size: 9, weight: .medium).monospacedDigit())
                        .foregroundColor(pal.textSecondary)
                        .lineLimit(1)
                        .minimumScaleFactor(0.86)
                    Spacer(minLength: 4)
                    if let deltaText = pacing.standardDeltaText, let deltaHex = pacing.standardDeltaHex {
                        Text(deltaText)
                            .font(.system(size: 8.8, weight: .bold).monospacedDigit())
                            .foregroundColor(pal.pacingColor(for: deltaHex))
                            .fixedSize()
                    }
                }
                .padding(.horizontal, 7)
                .padding(.vertical, 3.5)
                .background(pal.innerSurface)
                .clipShape(RoundedRectangle(cornerRadius: 5))
            }
        }
    }

    private func modelAndCacheStrip(shareLabel: String, share: ModelFamilyShare, cacheHit: Double?) -> some View {
        VStack(alignment: .leading, spacing: 5) {
            HStack(spacing: 6) {
                if share.hasData {
                    let gPct = Int((share.geminiRatio * 100).rounded())
                    let cPct = Int((share.claudeRatio * 100).rounded())
                    let oPct = max(0, 100 - gPct - cPct)
                    HStack(spacing: 4) {
                        Text("\(shareLabel)：")
                            .foregroundColor(pal.textMuted)
                        if gPct > 0 {
                            Text("Gemini \(gPct)%")
                                .foregroundColor(pal.skyAccent)
                        }
                        if cPct > 0 {
                            Text("Claude \(cPct)%")
                                .foregroundColor(pal.purpleAccent)
                        }
                        if oPct > 0 && gPct + cPct < 100 {
                            Text("其他 \(oPct)%")
                                .foregroundColor(pal.textMuted)
                        }
                    }
                    .font(.system(size: 9.5, weight: .medium).monospacedDigit())
                }
                Spacer()
                if let hit = cacheHit {
                    Text("缓存命中 \(String(format: "%.1f%%", hit))")
                        .font(.system(size: 9.5, weight: .semibold).monospacedDigit())
                        .foregroundColor(pal.emeraldAccent)
                }
            }

            if share.hasData {
                GeometryReader { geo in
                    HStack(spacing: 1) {
                        if share.geminiRatio > 0 {
                            Capsule().fill(pal.skyAccent).frame(width: max(3, geo.size.width * CGFloat(share.geminiRatio)))
                        }
                        if share.claudeRatio > 0 {
                            Capsule().fill(pal.purpleAccent).frame(width: max(3, geo.size.width * CGFloat(share.claudeRatio)))
                        }
                        if share.geminiRatio + share.claudeRatio < 0.995 {
                            Capsule().fill(pal.textFaint.opacity(0.45))
                        }
                    }
                }
                .frame(height: 3.5)
            }
        }
        .padding(.horizontal, 9)
        .padding(.vertical, 6.5)
        .background(pal.innerSurface)
        .clipShape(RoundedRectangle(cornerRadius: 7))
    }

    private func tokenStatPill(title: String, scope: String, primary: String, secondary: String, color: Color) -> some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(title)
                .font(.system(size: 9.5, weight: .semibold))
                .foregroundColor(pal.textSecondary)
            Text(scope)
                .font(.system(size: 8.5))
                .foregroundColor(pal.textMuted)
            Text(primary)
                .font(.system(size: 13, weight: .bold).monospacedDigit())
                .foregroundColor(color)
                .padding(.top, 1)
            Text(secondary)
                .font(.system(size: 8.5).monospacedDigit())
                .foregroundColor(pal.textMuted)
                .lineLimit(1)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(.horizontal, 8)
        .padding(.vertical, 6.5)
        .background(pal.innerSurface)
        .clipShape(RoundedRectangle(cornerRadius: 7))
    }

    private var offlineDrawer: some View {
        VStack(alignment: .leading, spacing: 8) {
            Button {
                showOfflineDrawer.toggle()
            } label: {
                HStack {
                    Image(systemName: showOfflineDrawer ? "chevron.down" : "chevron.right")
                        .font(.system(size: 9.5, weight: .bold))
                    Text("未启动的隔离客户端 (\(vm.offlineInstances.count)) · 需要多开时点击启动")
                        .font(.system(size: 10.5, weight: .medium))
                    Spacer()
                }
                .foregroundColor(pal.textMuted)
            }
            .buttonStyle(.plain)

            if showOfflineDrawer {
                ForEach(vm.offlineInstances) { inst in
                    HStack {
                        Circle().fill(pal.textFaint).frame(width: 6.5, height: 6.5)
                        Text(inst.appDisplayName)
                            .font(.system(size: 11.5, weight: .medium))
                            .foregroundColor(pal.textPrimary)
                        Text("本月 \(Formatters.compactTokens(inst.metrics.monthTotalIO))")
                            .font(.system(size: 10).monospacedDigit())
                            .foregroundColor(pal.textMuted)
                        Spacer()
                        Button {
                            vm.focusOrLaunch(inst)
                        } label: {
                            Label("启动", systemImage: "play.fill")
                                .font(.system(size: 10, weight: .semibold))
                                .padding(.horizontal, 9)
                                .padding(.vertical, 4)
                                .background(pal.controlSurface)
                                .foregroundColor(pal.textPrimary)
                                .clipShape(RoundedRectangle(cornerRadius: 6))
                        }
                        .buttonStyle(.plain)

                        if inst.id != "primary" {
                            Button {
                                vm.confirmAndRemoveSandboxInstance(inst)
                            } label: {
                                Image(systemName: "trash")
                                    .font(.system(size: 9.5))
                                    .foregroundColor(pal.textMuted)
                                    .frame(width: 24, height: 24)
                                    .background(pal.controlSurface)
                                    .clipShape(RoundedRectangle(cornerRadius: 6))
                            }
                            .buttonStyle(.plain)
                            .help("安全移除启动图标（默认保留沙盒数据）")
                        }
                    }
                    .padding(.horizontal, 10)
                    .padding(.vertical, 7)
                    .background(pal.innerSurface)
                    .clipShape(RoundedRectangle(cornerRadius: 8))
                }
            }
        }
        .padding(11)
        .background(pal.subtleCardSurface)
        .overlay(
            RoundedRectangle(cornerRadius: 10)
                .stroke(pal.subtleBorder, lineWidth: 1)
        )
        .clipShape(RoundedRectangle(cornerRadius: 10))
    }

    // MARK: - Tab 1: Appearance, Theme & Window Placement

    private var settingsTab: some View {
        ScrollView(.vertical, showsIndicators: false) {
            VStack(alignment: .leading, spacing: 11) {
                // 1. Light / Dark / System Theme Switcher
                sectionCard(title: "界面配色主题（工作台与悬浮窗同步切换）") {
                    HStack(spacing: 8) {
                        ForEach(AppAppearanceMode.allCases) { mode in
                            let selected = settings.appearanceMode == mode
                            Button {
                                settings.appearanceMode = mode
                                onHUDChanged()
                            } label: {
                                VStack(spacing: 5) {
                                    Image(systemName: mode.iconName)
                                        .font(.system(size: 15))
                                    Text(mode.titleCN)
                                        .font(.system(size: 10.5, weight: .semibold))
                                }
                                .foregroundColor(selected ? pal.indigoTabText : pal.textMuted)
                                .frame(maxWidth: .infinity)
                                .padding(.vertical, 9)
                                .background(selected ? pal.indigoTabFill : pal.innerSurface)
                                .overlay(
                                    RoundedRectangle(cornerRadius: 8)
                                        .stroke(selected ? pal.indigoTabStroke : pal.subtleBorder, lineWidth: 1)
                                )
                                .clipShape(RoundedRectangle(cornerRadius: 8))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                }

                // 2. Floating HUD Style & Position
                sectionCard(title: "悬浮展示框样式（支持直接按住自由拖动）") {
                    HStack(spacing: 8) {
                        ForEach(HUDMode.allCases) { mode in
                            let selected = settings.hudMode == mode
                            Button {
                                settings.hudMode = mode
                                onHUDChanged()
                            } label: {
                                VStack(spacing: 5) {
                                    Image(systemName: mode.iconName)
                                        .font(.system(size: 15))
                                    Text(mode.titleCN)
                                        .font(.system(size: 10.5, weight: .semibold))
                                }
                                .foregroundColor(selected ? pal.indigoTabText : pal.textMuted)
                                .frame(maxWidth: .infinity)
                                .padding(.vertical, 9)
                                .background(selected ? pal.indigoTabFill : pal.innerSurface)
                                .overlay(
                                    RoundedRectangle(cornerRadius: 8)
                                        .stroke(selected ? pal.indigoTabStroke : pal.subtleBorder, lineWidth: 1)
                                )
                                .clipShape(RoundedRectangle(cornerRadius: 8))
                            }
                            .buttonStyle(.plain)
                        }
                    }

                    if settings.hudMode == .dynamicIsland {
                        HStack {
                            Text("横幅吸附位置")
                                .font(.system(size: 11))
                                .foregroundColor(pal.textSecondary)
                            Spacer()
                            Picker("", selection: $settings.islandAnchor) {
                                ForEach(IslandAnchor.allCases) { a in
                                    Text(a.titleCN).tag(a)
                                }
                            }
                            .labelsHidden()
                            .frame(width: 145)
                            .onChange(of: settings.islandAnchor) { onHUDChanged() }
                        }
                        .padding(.top, 2)
                    } else if settings.hudMode == .sideRail {
                        HStack {
                            Text("侧边面板吸附位置")
                                .font(.system(size: 11))
                                .foregroundColor(pal.textSecondary)
                            Spacer()
                            Picker("", selection: $settings.sideRailEdge) {
                                ForEach(SideRailEdge.allCases) { e in
                                    Text(e.titleCN).tag(e)
                                }
                            }
                            .labelsHidden()
                            .frame(width: 145)
                            .onChange(of: settings.sideRailEdge) { onHUDChanged() }
                        }
                        .padding(.top, 2)
                    }

                    Toggle(isOn: $settings.showMenuBarText) {
                        Text("在 macOS 顶部菜单栏显示精简额度（随切窗自动变）")
                            .font(.system(size: 11))
                            .foregroundColor(pal.textPrimary)
                    }
                    .toggleStyle(.switch)
                    .controlSize(.small)
                    .onChange(of: settings.showMenuBarText) { onHUDChanged() }

                    HStack {
                        Text("如果悬浮框或工作台被拖偏，可一键复位")
                            .font(.system(size: 10))
                            .foregroundColor(pal.textMuted)
                        Spacer()
                        Button("重置全部位置") {
                            onResetPositions()
                        }
                        .font(.system(size: 10, weight: .semibold))
                        .padding(.horizontal, 9)
                        .padding(.vertical, 4.5)
                        .background(pal.controlSurface)
                        .foregroundColor(pal.textPrimary)
                        .clipShape(RoundedRectangle(cornerRadius: 6))
                        .buttonStyle(.plain)
                    }
                }

                // 3. Follow Antigravity vs Always on Top
                sectionCard(title: "悬浮框显示策略（窗口跟随 vs 全局顶层常驻）") {
                    VStack(spacing: 7) {
                        ForEach(HUDVisibilityPolicy.allCases) { policy in
                            let selected = (settings.hudVisibilityPolicy == policy)
                            Button {
                                settings.hudVisibilityPolicy = policy
                                onHUDChanged()
                            } label: {
                                HStack(spacing: 10) {
                                    Image(systemName: policy.iconName)
                                        .font(.system(size: 14, weight: .semibold))
                                        .foregroundColor(selected ? pal.skyAccent : pal.textMuted)
                                        .frame(width: 24)
                                    VStack(alignment: .leading, spacing: 2) {
                                        Text(policy.titleCN)
                                            .font(.system(size: 11, weight: .bold))
                                            .foregroundColor(selected ? pal.textPrimary : pal.textSecondary)
                                        Text(policy.subtitleCN)
                                            .font(.system(size: 9.5))
                                            .foregroundColor(pal.textMuted)
                                    }
                                    Spacer()
                                    Image(systemName: selected ? "checkmark.circle.fill" : "circle")
                                        .font(.system(size: 14))
                                        .foregroundColor(selected ? pal.greenStatus : pal.textFaint)
                                }
                                .padding(.horizontal, 10)
                                .padding(.vertical, 8)
                                .background(selected ? pal.skyAccent.opacity(pal.isDark ? 0.14 : 0.10) : pal.innerSurface)
                                .overlay(
                                    RoundedRectangle(cornerRadius: 8)
                                        .stroke(selected ? pal.skyAccent.opacity(0.65) : pal.subtleBorder, lineWidth: 1)
                                )
                                .clipShape(RoundedRectangle(cornerRadius: 8))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                }

                // 4. Launch at Login, Low-Quota Alerts & Privacy
                sectionCard(title: "系统行为、低额度预警与隐私") {
                    Toggle(isOn: $settings.launchAtLogin) {
                        Text("开机自动启动 Antigravity Hub（登录 macOS 自动常驻）")
                            .font(.system(size: 11))
                            .foregroundColor(pal.textPrimary)
                    }
                    .toggleStyle(.switch)
                    .controlSize(.small)

                    HStack {
                        Toggle(isOn: $settings.enableLowQuotaAlerts) {
                            Text("低额度系统通知预警（5h 或周额度 ≤ 15% / 5% 提醒）")
                                .font(.system(size: 11))
                                .foregroundColor(pal.textPrimary)
                        }
                        .toggleStyle(.switch)
                        .controlSize(.small)
                        Spacer(minLength: 4)
                        Button("测试通知") {
                            LowQuotaNotifier.shared.sendTestAlert()
                            vm.showToast("已弹出右上角测试预警横幅")
                        }
                        .font(.system(size: 9.5, weight: .semibold))
                        .padding(.horizontal, 8)
                        .padding(.vertical, 3.5)
                        .background(pal.controlSurface)
                        .foregroundColor(pal.textPrimary)
                        .clipShape(RoundedRectangle(cornerRadius: 5))
                        .buttonStyle(.plain)
                    }

                    Toggle(isOn: $settings.maskEmailForPrivacy) {
                        Text("隐私模式：自动打码账号邮箱（录屏 / 截图推荐）")
                            .font(.system(size: 11))
                            .foregroundColor(pal.textPrimary)
                    }
                    .toggleStyle(.switch)
                    .controlSize(.small)
                    .onChange(of: settings.maskEmailForPrivacy) { onHUDChanged() }

                    Text("• 官方额度与会员等级：官方 agy CLI (/usage) 实时同步\n• 今日 Token (自然日)：本地 00:00 至今总 Token；本月 Token (自然月)：当月 1 日至今汇总")
                        .font(.system(size: 9.5))
                        .foregroundColor(pal.textMuted)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            .padding(.horizontal, 16)
            .padding(.vertical, 11)
        }
    }

    // MARK: - Tab 2: Opt-In Multi-Account Creator & Extensions

    private var modulesTab: some View {
        ScrollView(.vertical, showsIndicators: false) {
            VStack(alignment: .leading, spacing: 11) {
                Text("单账号用户保持默认即可；需要多开账号或进阶协作时，在这里一键按需启用。")
                    .font(.system(size: 10.5))
                    .foregroundColor(pal.textMuted)

                // 1. Visual One-Click Multi-Instance Sandbox Creator (No CLI needed!)
                sectionCard(title: "➕ 新增隔离多开客户端（全自动隔离 · 可直接添加至程序坞）") {
                    VStack(alignment: .leading, spacing: 8) {
                        HStack(spacing: 7) {
                            TextField("输入名称，如 Work、Pro 3、副号", text: $newInstanceName)
                                .textFieldStyle(.plain)
                                .font(.system(size: 11.5))
                                .foregroundColor(pal.textPrimary)
                                .padding(.horizontal, 9)
                                .padding(.vertical, 6.5)
                                .background(pal.innerSurface)
                                .overlay(
                                    RoundedRectangle(cornerRadius: 7)
                                        .stroke(pal.border, lineWidth: 1)
                                )
                                .clipShape(RoundedRectangle(cornerRadius: 7))

                            Button {
                                let nameToCreate = newInstanceName
                                vm.createIsolatedInstance(customName: nameToCreate, addToDock: newInstanceAddToDock) { ok in
                                    if ok { newInstanceName = "" }
                                }
                            } label: {
                                HStack(spacing: 4) {
                                    if vm.isCreatingInstance {
                                        ProgressView().controlSize(.mini)
                                    } else {
                                        Image(systemName: "plus.app.fill")
                                            .font(.system(size: 10.5))
                                    }
                                    Text(vm.isCreatingInstance ? "创建中..." : "一键创建")
                                        .font(.system(size: 10.5, weight: .bold))
                                }
                                .foregroundColor(.white)
                                .padding(.horizontal, 11)
                                .padding(.vertical, 6.5)
                                .background(Color(hex: "#6366F1"))
                                .clipShape(RoundedRectangle(cornerRadius: 7))
                            }
                            .buttonStyle(.plain)
                            .disabled(vm.isCreatingInstance)
                        }

                        Toggle(isOn: $newInstanceAddToDock) {
                            Text("创建后自动添加到 macOS 底部程序坞 (Dock)")
                                .font(.system(size: 10.5))
                                .foregroundColor(pal.textSecondary)
                        }
                        .toggleStyle(.switch)
                        .controlSize(.small)

                        Text("自动生成独立沙盒目录、256 位随机独立钥匙串与专属启动 App，绝不与主号串号。")
                            .font(.system(size: 9.5))
                            .foregroundColor(pal.textMuted)
                    }
                }

                // 2. Multi-Account Live Collaboration Toggle
                sectionCard(title: "⚡ 多开协作增强（默认关闭 · 按需开启）") {
                    Toggle(isOn: $settings.enableMultiAccountEnhancements) {
                        VStack(alignment: .leading, spacing: 2) {
                            Text("显示多窗口后台活跃状态与「推荐主力」切号标签")
                                .font(.system(size: 11, weight: .semibold))
                                .foregroundColor(pal.textPrimary)
                            Text("同时运行 2 个及以上客户端时生效，一眼看清后台窗口是否写完代码")
                                .font(.system(size: 9.5))
                                .foregroundColor(pal.textMuted)
                        }
                    }
                    .toggleStyle(.switch)
                    .controlSize(.small)
                    .onChange(of: settings.enableMultiAccountEnhancements) { onHUDChanged() }
                }

                // 3. Smart OAuth URL Router
                sectionCard(title: "🧭 智能 OAuth 回调路由") {
                    HStack(spacing: 8) {
                        VStack(alignment: .leading, spacing: 2) {
                            switch vm.routerStatus {
                            case .active:
                                Text("状态：已启用 · 正在接管 antigravity://")
                                    .font(.system(size: 11, weight: .semibold))
                                    .foregroundColor(pal.greenStatus)
                                Text("多开授权完成后自动精准跳回发起登录的对应窗口")
                                    .font(.system(size: 9.5))
                                    .foregroundColor(pal.textMuted)
                            case .installedInactive:
                                Text("状态：已安装，但被官方更新重置了默认回调")
                                    .font(.system(size: 11, weight: .semibold))
                                    .foregroundColor(pal.amberAccent)
                                Text("点击右侧按钮一键重新接管 antigravity:// 协议")
                                    .font(.system(size: 9.5))
                                    .foregroundColor(pal.textMuted)
                            case .notInstalled:
                                Text("状态：未安装 Antigravity Router.app")
                                    .font(.system(size: 11, weight: .semibold))
                                    .foregroundColor(pal.amberAccent)
                                Text("运行项目内 scripts/install-router.sh 即可安装")
                                    .font(.system(size: 9.5))
                                    .foregroundColor(pal.textMuted)
                            }
                        }
                        Spacer()
                        switch vm.routerStatus {
                        case .active:
                            Button("暂停路由") {
                                vm.restoreOfficialRouterHandler()
                            }
                            .font(.system(size: 10, weight: .medium))
                            .padding(.horizontal, 8)
                            .padding(.vertical, 4.5)
                            .background(pal.controlSurface)
                            .foregroundColor(pal.textSecondary)
                            .clipShape(RoundedRectangle(cornerRadius: 6))
                            .buttonStyle(.plain)
                        case .installedInactive:
                            Button("一键激活") {
                                vm.activateSmartRouter()
                            }
                            .font(.system(size: 10.5, weight: .semibold))
                            .padding(.horizontal, 10)
                            .padding(.vertical, 5)
                            .background(pal.greenStatus)
                            .foregroundColor(.white)
                            .clipShape(RoundedRectangle(cornerRadius: 6))
                            .buttonStyle(.plain)
                        case .notInstalled:
                            Image(systemName: "exclamationmark.triangle")
                                .foregroundColor(pal.amberAccent)
                        }
                    }
                }

                // 4. Zero-Quota Direct Lossless Handover Relay
                sectionCard(title: "📋 零额度无损交接助手（旧号额度归零也能救急！）") {
                    VStack(alignment: .leading, spacing: 8) {
                        Text("直接从本地对话日志秒级提取需求脉络、最新进展与改过的文件——旧号彻底说不了话也不用再发消息，复制后直接切新窗口 Cmd+V 粘贴续跑！")
                            .font(.system(size: 9.5))
                            .foregroundColor(pal.textMuted)
                            .fixedSize(horizontal: false, vertical: true)

                        if !vm.recentConversations.isEmpty {
                            HStack(spacing: 6) {
                                Text("来源对话")
                                    .font(.system(size: 10, weight: .medium))
                                    .foregroundColor(pal.textSecondary)
                                Picker("", selection: $vm.selectedHandoverConversationId) {
                                    ForEach(vm.recentConversations) { c in
                                        Text(c.displayLabel).tag(c.id)
                                    }
                                }
                                .labelsHidden()
                                .frame(maxWidth: .infinity)

                                Button {
                                    vm.refreshRecentConversations()
                                } label: {
                                    Image(systemName: "arrow.clockwise")
                                        .font(.system(size: 10, weight: .semibold))
                                        .foregroundColor(pal.textSecondary)
                                        .frame(width: 24, height: 24)
                                        .background(pal.controlSurface)
                                        .clipShape(RoundedRectangle(cornerRadius: 6))
                                }
                                .buttonStyle(.plain)
                                .help("刷新最近对话列表")
                            }
                        }

                        HStack(spacing: 7) {
                            Button {
                                vm.generateZeroQuotaHandover()
                            } label: {
                                HStack(spacing: 4) {
                                    Image(systemName: "bolt.fill")
                                        .font(.system(size: 10))
                                    Text("零额度直出交接包（粘贴给新号）")
                                        .font(.system(size: 10.5, weight: .bold))
                                }
                                .foregroundColor(.white)
                                .padding(.horizontal, 11)
                                .padding(.vertical, 6)
                                .background(
                                    LinearGradient(
                                        colors: [Color(hex: "#6366F1"), Color(hex: "#3B82F6")],
                                        startPoint: .leading,
                                        endPoint: .trailing
                                    )
                                )
                                .clipShape(RoundedRectangle(cornerRadius: 7))
                            }
                            .buttonStyle(.plain)

                            Spacer()

                            if vm.lastHandoverFilePath != nil {
                                Button("查看快照") {
                                    vm.openLastHandoverInFinder()
                                }
                                .font(.system(size: 9.5, weight: .medium))
                                .padding(.horizontal, 8)
                                .padding(.vertical, 5)
                                .background(pal.controlSurface)
                                .foregroundColor(pal.textSecondary)
                                .clipShape(RoundedRectangle(cornerRadius: 6))
                                .buttonStyle(.plain)
                            } else {
                                Button("旧窗总结口令") {
                                    vm.copyHandoverPrompt()
                                }
                                .font(.system(size: 9.5, weight: .medium))
                                .padding(.horizontal, 8)
                                .padding(.vertical, 5)
                                .background(pal.controlSurface)
                                .foregroundColor(pal.textSecondary)
                                .clipShape(RoundedRectangle(cornerRadius: 6))
                                .buttonStyle(.plain)
                                .help("当旧账号还有余额时，可复制口令让旧 Agent 自己先整理提交")
                            }
                        }
                    }
                    .onAppear {
                        vm.refreshRecentConversations()
                    }
                }

                // 5. Cross-Sandbox Safe Skills & MCP Sync
                sectionCard(title: "🔄 Skills 与 MCP 跨沙盒安全同步（手动按需）") {
                    VStack(alignment: .leading, spacing: 8) {
                        HStack(spacing: 14) {
                            ForEach(vm.instances) { inst in
                                VStack(alignment: .leading, spacing: 1) {
                                    Text(inst.appDisplayName)
                                        .font(.system(size: 9.5, weight: .bold))
                                        .foregroundColor(inst.accentColor)
                                        .lineLimit(1)
                                    Text("\(vm.countSkills(inHome: inst.homePath)) Skills · \(vm.countMCPServers(inHome: inst.homePath)) MCP")
                                        .font(.system(size: 10).monospacedDigit())
                                        .foregroundColor(pal.textPrimary)
                                }
                            }
                        }

                        HStack(spacing: 7) {
                            Text("绝不触碰登录凭据，同步 MCP 前自动备份旧配置")
                                .font(.system(size: 9))
                                .foregroundColor(pal.textMuted)
                                .lineLimit(2)
                            Spacer(minLength: 4)
                            Button("同步 Skills") {
                                vm.syncSkillsFromPrimaryToSandboxes()
                            }
                            .font(.system(size: 10, weight: .semibold))
                            .padding(.horizontal, 9)
                            .padding(.vertical, 5)
                            .background(pal.greenStatus)
                            .foregroundColor(.white)
                            .clipShape(RoundedRectangle(cornerRadius: 6))
                            .buttonStyle(.plain)

                            Button("同步 MCP") {
                                vm.syncMCPConfigFromPrimaryToSandboxes()
                            }
                            .font(.system(size: 10, weight: .semibold))
                            .padding(.horizontal, 9)
                            .padding(.vertical, 5)
                            .background(pal.skyAccent)
                            .foregroundColor(.white)
                            .clipShape(RoundedRectangle(cornerRadius: 6))
                            .buttonStyle(.plain)
                        }
                    }
                }
            }
            .padding(.horizontal, 16)
            .padding(.vertical, 11)
        }
    }

    private func sectionCard<Content: View>(title: String, @ViewBuilder content: () -> Content) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(title)
                .font(.system(size: 11.5, weight: .bold))
                .foregroundColor(pal.textPrimary)
            content()
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(12)
        .background(pal.cardSurface)
        .overlay(
            RoundedRectangle(cornerRadius: 10)
                .stroke(pal.subtleBorder, lineWidth: 1)
        )
        .clipShape(RoundedRectangle(cornerRadius: 10))
        .shadow(color: .black.opacity(pal.isDark ? 0 : 0.04), radius: 4, y: 1)
    }

    // MARK: - Footer with Auto-Adaptive Brand Logo (Dark Pearl vs Light Ink)

    private static let cachedDarkBrandLogo: NSImage? = {
        guard let url = Bundle.main.url(forResource: "brand-logo-dark", withExtension: "png") else { return nil }
        return NSImage(contentsOf: url)
    }()

    private static let cachedLightBrandLogo: NSImage? = {
        guard let url = Bundle.main.url(forResource: "brand-logo-light", withExtension: "png") else { return nil }
        return NSImage(contentsOf: url)
    }()

    private var footerBar: some View {
        let logoImg = pal.isDark ? Self.cachedDarkBrandLogo : Self.cachedLightBrandLogo

        return HStack(spacing: 8) {
            HStack(spacing: 3) {
                ForEach(HUDMode.allCases) { mode in
                    Button {
                        settings.hudMode = mode
                        onHUDChanged()
                    } label: {
                        Image(systemName: mode.iconName)
                            .font(.system(size: 10.5))
                            .foregroundColor(settings.hudMode == mode ? pal.indigoTabText : pal.textMuted)
                            .padding(.horizontal, 7)
                            .padding(.vertical, 4)
                            .background(settings.hudMode == mode ? pal.indigoTabFill : Color.clear)
                            .clipShape(RoundedRectangle(cornerRadius: 5))
                    }
                    .buttonStyle(.plain)
                    .help(mode.titleCN)
                }
            }
            .padding(2)
            .background(pal.controlSurface)
            .clipShape(RoundedRectangle(cornerRadius: 7))

            Spacer(minLength: 4)

            if let logo = logoImg {
                HStack(spacing: 4) {
                    Text("by")
                        .font(.system(size: 9, weight: .medium))
                        .foregroundColor(pal.textFaint)
                    Image(nsImage: logo)
                        .resizable()
                        .interpolation(.high)
                        .aspectRatio(contentMode: .fit)
                        .frame(height: 15)
                        .opacity(pal.isDark ? 0.92 : 0.88)
                }
                .help("出品：小孔的AI奇异点（抖音同名）")
            } else {
                Text("小孔的AI奇异点")
                    .font(.system(size: 9.5, weight: .semibold))
                    .foregroundColor(pal.textMuted)
            }

            Spacer(minLength: 4)

            Button {
                vm.refreshLocalState(forceRescanInstances: true, triggerQuotaFetch: true)
                vm.showToast("正在同步官方额度...")
            } label: {
                HStack(spacing: 4) {
                    if vm.isFetchingOfficialQuotas {
                        ProgressView().controlSize(.mini)
                    } else {
                        Image(systemName: "arrow.clockwise")
                            .font(.system(size: 10.5, weight: .semibold))
                    }
                    Text("刷新额度")
                        .font(.system(size: 10.5, weight: .medium))
                }
                .foregroundColor(pal.textPrimary)
                .padding(.horizontal, 9)
                .padding(.vertical, 5)
                .background(pal.controlSurface)
                .clipShape(RoundedRectangle(cornerRadius: 6))
            }
            .buttonStyle(.plain)

            Button {
                onQuit()
            } label: {
                Text("退出")
                    .font(.system(size: 11, weight: .medium))
                    .foregroundColor(pal.textSecondary)
                    .padding(.horizontal, 10)
                    .padding(.vertical, 5)
                    .background(pal.controlSurface)
                    .clipShape(RoundedRectangle(cornerRadius: 6))
            }
            .buttonStyle(.plain)
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 9)
    }
}
